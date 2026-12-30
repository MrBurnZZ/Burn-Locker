// Tools.cs
//
// The "Tools" feature set: password generator, passphrase generator,
// username generator and password-strength estimator. A line-for-line port
// of core/tools.js — same options, same character sets, same scoring
// rules — so every platform behaves identically. windows/vectors/
// tools-vectors.json (generated from the JS) is checked by ToolsTests.cs.
//
// Pure functions: nothing here is stored or sent anywhere. Randomness comes
// from RandomNumberGenerator.GetInt32, which is cryptographically secure and
// unbiased (it rejects out-of-range values rather than taking a modulo).

using System.Security.Cryptography;
using System.Text;

namespace BurnLocker.Core;

public sealed class PasswordOptions
{
    public int Length { get; set; } = 20;
    public bool Uppercase { get; set; } = true;
    public bool Lowercase { get; set; } = true;
    public bool Numbers { get; set; } = true;
    public bool Symbols { get; set; } = true;
    /// <summary>Most special characters to use (at least one while Symbols is on). Can't apply when symbols are the only type.</summary>
    public int MaxSymbols { get; set; } = 4;
    /// <summary>Drops I, l, 1, O and 0 — easy to misread when typed from a screen.</summary>
    public bool AvoidAmbiguous { get; set; } = true;
}

public sealed class PassphraseOptions
{
    public int Words { get; set; } = 5;
    public bool Capitalize { get; set; } = true;
    public bool IncludeNumber { get; set; }
    /// <summary>"-", ".", "_", " ", "" (none), or "random" (a different symbol for each gap).</summary>
    public string Separator { get; set; } = "-";
}

public sealed record PassphraseResult(string Text, double Bits);

public enum UsernameStyle
{
    /// <summary>adjective + noun (+ digits), e.g. QuietFalcon42</summary>
    Words,
    /// <summary>letters and digits, e.g. k7x2mq9d</summary>
    Random,
    /// <summary>noun + digits — the "tag" part of you+TAG@example.com</summary>
    Alias,
}

public sealed class UsernameOptions
{
    public UsernameStyle Style { get; set; } = UsernameStyle.Words;
    /// <summary>"", "-", "_" or "."</summary>
    public string Separator { get; set; } = "";
    public bool Capitalize { get; set; }
    public int Digits { get; set; } = 2;
    /// <summary>Only used by the Random style.</summary>
    public int Length { get; set; } = 10;
}

public sealed class StrengthResult
{
    public double Bits { get; init; }
    /// <summary>0 (very weak) to 4 (very strong).</summary>
    public int Score { get; init; }
    public string Label { get; init; } = "";
    public IReadOnlyList<string> Tips { get; init; } = Array.Empty<string>();
}

public static class Tools
{
    public const int PasswordMinLength = 6;
    public const int PasswordMaxLength = 64;
    public const int PassphraseMinWords = 3;
    public const int PassphraseMaxWords = 12;
    public const string RandomSeparators = "-_.,:;!?+=*#";
    public const int UsernameMinRandomLength = 6;
    public const int UsernameMaxRandomLength = 24;
    public const int UsernameMaxDigits = 6;

    public static readonly string[] StrengthLabels = { "Very weak", "Weak", "Fair", "Strong", "Very strong" };

    // ------------------------------------------------------------ random

    /// <summary>Uniform random integer in [0, n).</summary>
    public static int RandomInt(int n)
    {
        if (n <= 0) throw new ArgumentOutOfRangeException(nameof(n), "RandomInt needs a positive integer.");
        return RandomNumberGenerator.GetInt32(n);
    }

    private static T Pick<T>(IReadOnlyList<T> list) => list[RandomInt(list.Count)];

    private static void Shuffle<T>(IList<T> items)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = RandomInt(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    // ---------------------------------------------------------- password

    private const string Lower = "abcdefghijklmnopqrstuvwxyz";
    private const string Upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string Digits = "0123456789";
    private const string Symbols = "!@#$%^&*()-_=+[]{}";
    private const string Ambiguous = "Il1O0";

    /// <summary>
    /// Random password. Every enabled character type is guaranteed to appear at
    /// least once; the rest is drawn uniformly from all enabled types, then the
    /// whole thing is shuffled.
    /// </summary>
    public static string GeneratePassword(PasswordOptions? options = null)
    {
        var o = options ?? new PasswordOptions();
        string Strip(string set) => o.AvoidAmbiguous ? new string(set.Where(c => !Ambiguous.Contains(c)).ToArray()) : set;

        var sets = new List<string>();
        if (o.Lowercase) sets.Add(Strip(Lower));
        if (o.Uppercase) sets.Add(Strip(Upper));
        if (o.Numbers) sets.Add(Strip(Digits));
        if (o.Symbols) sets.Add(Symbols);
        if (sets.Count == 0) throw new ArgumentException("At least one character type must be enabled.");

        int len = Math.Min(PasswordMaxLength, Math.Max(sets.Count, o.Length));
        string all = string.Concat(sets);
        string plain = string.Concat(sets.Where(s => s != Symbols));
        int symbolsLeft = plain.Length > 0 ? Math.Max(1, o.MaxSymbols) - 1 : int.MaxValue;
        var chars = new List<char>(len);
        foreach (string set in sets) chars.Add(set[RandomInt(set.Length)]);
        while (chars.Count < len)
        {
            string from = symbolsLeft > 0 ? all : plain;
            char c = from[RandomInt(from.Length)];
            if (Symbols.Contains(c)) symbolsLeft--;
            chars.Add(c);
        }
        Shuffle(chars);
        return new string(chars.ToArray());
    }

    // -------------------------------------------------------- passphrase

    /// <summary>
    /// Random passphrase from the EFF large wordlist. <c>Bits</c> is the exact
    /// entropy of the choices made (capitalization is deterministic, so it adds nothing).
    /// </summary>
    public static PassphraseResult GeneratePassphrase(PassphraseOptions? options = null)
    {
        var o = options ?? new PassphraseOptions();
        int count = Math.Min(PassphraseMaxWords, Math.Max(PassphraseMinWords, o.Words));
        var parts = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            string w = Pick(Wordlists.EffWords);
            if (o.Capitalize) w = char.ToUpperInvariant(w[0]) + w.Substring(1);
            parts.Add(w);
        }
        if (o.IncludeNumber)
        {
            int i = RandomInt(count);
            parts[i] += RandomInt(10).ToString();
        }

        var text = new StringBuilder(parts[0]);
        for (int i = 1; i < count; i++)
        {
            string sep = o.Separator == "random" ? RandomSeparators[RandomInt(RandomSeparators.Length)].ToString() : o.Separator;
            text.Append(sep).Append(parts[i]);
        }

        double bits = count * Math.Log2(Wordlists.EffWords.Length);
        if (o.IncludeNumber) bits += Math.Log2(count) + Math.Log2(10);
        if (o.Separator == "random") bits += (count - 1) * Math.Log2(RandomSeparators.Length);
        return new PassphraseResult(text.ToString(), bits);
    }

    // ---------------------------------------------------------- username

    private static string CapitalizeWord(string w) => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w.Substring(1);

    private static string RandomDigits(int n)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < n; i++) sb.Append(RandomInt(10));
        return sb.ToString();
    }

    public static string GenerateUsername(UsernameOptions? options = null)
    {
        var o = options ?? new UsernameOptions();
        int nDigits = Math.Min(UsernameMaxDigits, Math.Max(0, o.Digits));

        if (o.Style == UsernameStyle.Random)
        {
            int len = Math.Min(UsernameMaxRandomLength, Math.Max(UsernameMinRandomLength, o.Length));
            const string alnum = "abcdefghijklmnopqrstuvwxyz0123456789";
            var sb = new StringBuilder();
            sb.Append(Lower[RandomInt(26)]); // start with a letter: many sites require it
            for (int i = 1; i < len; i++) sb.Append(alnum[RandomInt(alnum.Length)]);
            string s = sb.ToString();
            return o.Capitalize ? CapitalizeWord(s) : s;
        }

        if (o.Style == UsernameStyle.Alias)
        {
            string noun = Pick(Wordlists.Nouns);
            if (o.Capitalize) noun = CapitalizeWord(noun);
            return nDigits > 0 ? noun + o.Separator + RandomDigits(nDigits) : noun;
        }

        string adj = Pick(Wordlists.Adjectives);
        string n2 = Pick(Wordlists.Nouns);
        if (o.Capitalize)
        {
            adj = CapitalizeWord(adj);
            n2 = CapitalizeWord(n2);
        }
        return adj + o.Separator + n2 + (nDigits > 0 ? o.Separator + RandomDigits(nDigits) : "");
    }

    // ---------------------------------------------------------- strength

    private static readonly HashSet<string> WordSet = new(Wordlists.EffWords);
    private static readonly double WordBits = Math.Log2(Wordlists.EffWords.Length);
    private static readonly int MaxWordLen = Wordlists.EffWords.Max(w => w.Length);
    private static readonly HashSet<string> CommonSet = new(Wordlists.CommonPasswords);
    private static readonly double CommonBits = Math.Log2(Wordlists.CommonPasswords.Length);
    private static readonly double TrailingBits = Math.Log2(43); // a trailing digit or symbol
    private static readonly string[] KeyRows = { "qwertyuiop", "asdfghjkl", "zxcvbnm" };
    private static readonly string[] KeyRowsBoth = KeyRows
        .Concat(KeyRows.Select(r => new string(r.Reverse().ToArray())))
        .ToArray();
    private static readonly Dictionary<char, char> Leet = new()
    {
        ['@'] = 'a', ['0'] = 'o', ['1'] = 'l', ['3'] = 'e', ['4'] = 'a',
        ['5'] = 's', ['7'] = 't', ['$'] = 's', ['!'] = 'i',
    };

    // All character tests work on UTF-16 code units and ASCII only, matching
    // core/tools.js (JavaScript strings are UTF-16 too).
    private static bool IsLowerCode(int c) => c >= 97 && c <= 122;
    private static bool IsUpperCode(int c) => c >= 65 && c <= 90;
    private static bool IsDigitCode(int c) => c >= 48 && c <= 57;
    private static bool IsAlnumCode(int c) => IsLowerCode(c) || IsUpperCode(c) || IsDigitCode(c);

    private static string AsciiLower(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s) sb.Append(IsUpperCode(ch) ? (char)(ch + 32) : ch);
        return sb.ToString();
    }

    private static string LeetNormalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s) sb.Append(Leet.TryGetValue(ch, out char mapped) ? mapped : ch);
        return sb.ToString();
    }

    // Bits to guess s if it is a very common password, a simple l33t version of
    // one, or one of those followed by trailing digits/symbols; +Infinity if not.
    private static double CommonMatchBits(string s)
    {
        if (CommonSet.Contains(s) || CommonSet.Contains(LeetNormalize(s))) return CommonBits;
        int end = s.Length;
        while (end > 0 && !IsLowerCode(s[end - 1])) end--;
        if (end >= 3 && end < s.Length)
        {
            string stem = s.Substring(0, end);
            if (CommonSet.Contains(stem) || CommonSet.Contains(LeetNormalize(stem)))
            {
                return CommonBits + (s.Length - end) * TrailingBits;
            }
        }
        return double.PositiveInfinity;
    }

    /// <summary>
    /// Estimates how hard a password is to guess (see core/tools.js estimateStrength
    /// for the method). An estimate, not a guarantee; never leaves the device.
    /// </summary>
    public static StrengthResult EstimateStrength(string? password)
    {
        string pw = password ?? "";
        int n = pw.Length;
        if (n == 0)
        {
            return new StrengthResult { Bits = 0, Score = 0, Label = StrengthLabels[0], Tips = new[] { "Enter a password." } };
        }

        string lower = AsciiLower(pw);

        bool hasLower = false, hasUpper = false, hasDigit = false, hasSymbol = false, hasOther = false;
        foreach (char ch in pw)
        {
            int c = ch;
            if (IsLowerCode(c)) hasLower = true;
            else if (IsUpperCode(c)) hasUpper = true;
            else if (IsDigitCode(c)) hasDigit = true;
            else if (c >= 32 && c <= 126) hasSymbol = true;
            else hasOther = true;
        }
        int pool = 0;
        if (hasLower) pool += 26;
        if (hasUpper) pool += 26;
        if (hasDigit) pool += 10;
        if (hasSymbol) pool += 33;
        if (hasOther) pool += 64;
        int classCount = new[] { hasLower, hasUpper, hasDigit, hasSymbol, hasOther }.Count(b => b);
        double poolBits = Math.Log2(pool);

        double bits = 0;
        bool flagRepeat = false, flagSeq = false, flagKeys = false, flagCommon = false;
        int dictWords = 0;
        int i = 0;
        while (i < n)
        {
            // 1. the same character repeated: aaaa
            int r = 1;
            while (i + r < n && pw[i + r] == pw[i]) r++;
            if (r >= 3)
            {
                bits += poolBits + Math.Log2(r);
                flagRepeat = true;
                i += r;
                continue;
            }

            // 2. a sequence stepping by +1 or -1: abc, 4321
            if (i + 2 < n && IsAlnumCode(pw[i]))
            {
                int d = lower[i + 1] - lower[i];
                if ((d == 1 || d == -1) && lower[i + 2] - lower[i + 1] == d && IsAlnumCode(pw[i + 1]) && IsAlnumCode(pw[i + 2]))
                {
                    int k = 3;
                    while (i + k < n && IsAlnumCode(pw[i + k]) && lower[i + k] - lower[i + k - 1] == d) k++;
                    bits += poolBits + 1 + Math.Log2(k);
                    flagSeq = true;
                    i += k;
                    continue;
                }
            }

            // 3. a walk along a keyboard row: qwerty, lkjh
            int bestKey = 0;
            foreach (string row in KeyRowsBoth)
            {
                int p = row.IndexOf(lower[i]);
                if (p < 0) continue;
                int k = 0;
                while (i + k < n && p + k < row.Length && row[p + k] == lower[i + k]) k++;
                if (k > bestKey) bestKey = k;
            }
            if (bestKey >= 3)
            {
                bits += poolBits + 2 + Math.Log2(bestKey);
                flagKeys = true;
                i += bestKey;
                continue;
            }

            // 4. a dictionary word (longest match, 4+ letters): costs one pick from the list
            int matched = 0;
            for (int len = Math.Min(MaxWordLen, n - i); len >= 4; len--)
            {
                if (WordSet.Contains(lower.Substring(i, len)))
                {
                    matched = len;
                    break;
                }
            }
            if (matched > 0)
            {
                bool hasCap = false;
                for (int k = i; k < i + matched; k++) if (IsUpperCode(pw[k])) hasCap = true;
                bits += WordBits + (hasCap ? 1 : 0);
                dictWords++;
                i += matched;
                continue;
            }

            // 5. a year, 1900-2099: costs about 150 choices
            if (i + 3 < n && IsDigitCode(pw[i + 2]) && IsDigitCode(pw[i + 3]) &&
                ((pw[i] == '1' && pw[i + 1] == '9') || (pw[i] == '2' && pw[i + 1] == '0')))
            {
                bits += Math.Log2(150);
                i += 4;
                continue;
            }

            // 6. an ordinary character
            bits += poolBits;
            i++;
        }

        // very common passwords (and password+digits, or simple l33t versions)
        double common = CommonMatchBits(lower);
        if (!double.IsPositiveInfinity(common))
        {
            flagCommon = true;
            bits = Math.Min(bits, common);
        }

        // under 12 characters never rates above Fair: l33t words look random to this estimate
        int score = bits < 28 ? 0 : bits < 36 ? 1 : bits < 60 || n < 12 ? 2 : bits < 80 ? 3 : 4;

        var tips = new List<string>();
        if (n < 12) tips.Add("Use at least 12 characters.");
        if (flagCommon) tips.Add("This is a very common password, or a small variation of one.");
        if (flagKeys) tips.Add("Avoid keyboard patterns like qwerty.");
        if (flagSeq) tips.Add("Avoid sequences like abc or 123.");
        if (flagRepeat) tips.Add("Avoid repeated characters.");
        if (dictWords == 1) tips.Add("Avoid relying on a single dictionary word.");
        if (classCount == 1 && n < 16) tips.Add("Mix upper and lower case, numbers and symbols.");

        return new StrengthResult { Bits = bits, Score = score, Label = StrengthLabels[score], Tips = tips };
    }
}
