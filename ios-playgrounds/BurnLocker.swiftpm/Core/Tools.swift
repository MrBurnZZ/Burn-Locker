// Core/Tools.swift
//
// The "Tools" feature set: password generator, passphrase generator,
// username generator and password-strength estimator. A line-for-line port of
// core/tools.js (and windows/BurnLocker.Core/Tools.cs) — the three must agree,
// and `ToolsSelfTest` (Settings → Developer options) checks this file's strength
// estimates against the vectors generated from the real JavaScript.
//
// Pure functions, no storage: nothing here is ever saved, and nothing leaves the
// device. Every random choice goes through `randomInt`, which uses the system
// CSPRNG with rejection sampling so each option is exactly equally likely.

import Foundation
import Security

// MARK: - Option and result types

struct PasswordOptions {
    var length: Int = 20
    var uppercase: Bool = true
    var lowercase: Bool = true
    var numbers: Bool = true
    var symbols: Bool = true
    /// Most special characters to use (at least one while symbols are on). Can't apply when
    /// symbols are the only type.
    var maxSymbols: Int = 4
    /// Drops I, l, 1, O and 0 — easy to misread when typed from a screen.
    var avoidAmbiguous: Bool = true
}

struct PassphraseOptions {
    var words: Int = 5
    var capitalize: Bool = true
    var includeNumber: Bool = false
    /// "-", ".", "_", " ", "" or "random" (a different symbol for each gap).
    var separator: String = "-"
}

struct PassphraseResult {
    let text: String
    let bits: Double
}

enum UsernameStyle {
    /// adjective + noun (+ digits), e.g. QuietFalcon42
    case words
    /// letters and digits, e.g. k7x2mq9d
    case random
    /// noun + digits — the "tag" part of you+TAG@example.com
    case alias
}

struct UsernameOptions {
    var style: UsernameStyle = .words
    /// "", "-", "_" or "."
    var separator: String = ""
    var capitalize: Bool = false
    var digits: Int = 2
    /// Only used by the random style.
    var length: Int = 10
}

struct StrengthResult {
    let bits: Double
    /// 0 (very weak) ... 4 (very strong)
    let score: Int
    let label: String
    let tips: [String]
}

// MARK: - Tools

enum Tools {
    static let passwordMinLength = 6
    static let passwordMaxSymbols = 20 // top of the limit slider
    static let passwordMaxLength = 64
    static let passphraseMinWords = 3
    static let passphraseMaxWords = 12
    static let randomSeparators: [String] = ["-", "_", ".", ",", ":", ";", "!", "?", "+", "=", "*", "#"]
    static let usernameMinRandomLength = 6
    static let usernameMaxRandomLength = 24
    static let usernameMaxDigits = 6

    static let strengthLabels: [String] = ["Very weak", "Weak", "Fair", "Strong", "Very strong"]

    // MARK: random

    /// Uniform random integer in [0, n).
    static func randomInt(_ n: Int) -> Int {
        precondition(n > 0, "randomInt needs a positive integer")
        let range: UInt64 = 1 << 32
        let bound: UInt64 = (range / UInt64(n)) * UInt64(n)
        while true {
            var value: UInt32 = 0
            let status = SecRandomCopyBytes(kSecRandomDefault, 4, &value)
            precondition(status == errSecSuccess, "SecRandomCopyBytes failed with status \(status)")
            if UInt64(value) < bound {
                return Int(UInt64(value) % UInt64(n))
            }
        }
    }

    private static func pick(_ list: [String]) -> String {
        return list[randomInt(list.count)]
    }

    private static func shuffled(_ input: [Character]) -> [Character] {
        var arr = input
        var i = arr.count - 1
        while i > 0 {
            let j = randomInt(i + 1)
            arr.swapAt(i, j)
            i -= 1
        }
        return arr
    }

    private static func capitalizeWord(_ w: String) -> String {
        guard let first = w.first else { return w }
        return String(first).uppercased() + String(w.dropFirst())
    }

    // MARK: password

    private static let lowerChars: [Character] = Array("abcdefghijklmnopqrstuvwxyz")
    private static let upperChars: [Character] = Array("ABCDEFGHIJKLMNOPQRSTUVWXYZ")
    private static let digitChars: [Character] = Array("0123456789")
    private static let symbolChars: [Character] = Array("!@#$%^&*()-_=+[]{}")
    private static let ambiguousChars: Set<Character> = Set("Il1O0")

    /// Random password. Every enabled character type appears at least once; the
    /// rest is drawn uniformly from all enabled types, then the whole thing is shuffled.
    static func generatePassword(_ options: PasswordOptions = PasswordOptions()) -> String {
        func strip(_ chars: [Character]) -> [Character] {
            return options.avoidAmbiguous ? chars.filter { !ambiguousChars.contains($0) } : chars
        }

        var sets: [[Character]] = []
        if options.lowercase { sets.append(strip(lowerChars)) }
        if options.uppercase { sets.append(strip(upperChars)) }
        if options.numbers { sets.append(strip(digitChars)) }
        if options.symbols { sets.append(symbolChars) }
        precondition(!sets.isEmpty, "At least one character type must be enabled")

        let length = min(passwordMaxLength, max(sets.count, options.length))
        var all: [Character] = []
        for s in sets { all.append(contentsOf: s) }
        let plain: [Character] = all.filter { !symbolChars.contains($0) }
        var symbolsLeft: Int = plain.isEmpty ? Int.max : max(1, options.maxSymbols) - 1

        var out: [Character] = []
        for s in sets { out.append(s[randomInt(s.count)]) }
        while out.count < length {
            let from: [Character] = symbolsLeft > 0 ? all : plain
            let c: Character = from[randomInt(from.count)]
            if symbolChars.contains(c) { symbolsLeft -= 1 }
            out.append(c)
        }
        return String(shuffled(out))
    }

    // MARK: passphrase

    /// Random passphrase from the EFF large wordlist. `bits` is the exact entropy of
    /// the choices made (capitalization is deterministic, so it adds nothing).
    static func generatePassphrase(_ options: PassphraseOptions = PassphraseOptions()) -> PassphraseResult {
        let count = min(passphraseMaxWords, max(passphraseMinWords, options.words))
        var parts: [String] = []
        for _ in 0..<count {
            var w = pick(Wordlists.effWords)
            if options.capitalize { w = capitalizeWord(w) }
            parts.append(w)
        }
        if options.includeNumber {
            let i = randomInt(count)
            parts[i] += String(randomInt(10))
        }

        var text = parts[0]
        for i in 1..<count {
            let sep: String = options.separator == "random"
                ? randomSeparators[randomInt(randomSeparators.count)]
                : options.separator
            text += sep + parts[i]
        }

        var bits = Double(count) * log2(Double(Wordlists.effWords.count))
        if options.includeNumber { bits += log2(Double(count)) + log2(10.0) }
        if options.separator == "random" {
            bits += Double(count - 1) * log2(Double(randomSeparators.count))
        }
        return PassphraseResult(text: text, bits: bits)
    }

    // MARK: username

    private static func randomDigits(_ n: Int) -> String {
        var s = ""
        for _ in 0..<n { s += String(randomInt(10)) }
        return s
    }

    /// Random username. See `UsernameStyle`.
    static func generateUsername(_ options: UsernameOptions = UsernameOptions()) -> String {
        let nDigits = min(usernameMaxDigits, max(0, options.digits))
        let sep = options.separator

        if options.style == .random {
            let len = min(usernameMaxRandomLength, max(usernameMinRandomLength, options.length))
            let alnum: [Character] = Array("abcdefghijklmnopqrstuvwxyz0123456789")
            // start with a letter: many sites require it
            var s = String(lowerChars[randomInt(26)])
            for _ in 1..<len {
                s.append(alnum[randomInt(alnum.count)])
            }
            return options.capitalize ? capitalizeWord(s) : s
        }

        if options.style == .alias {
            var noun = pick(Wordlists.nouns)
            if options.capitalize { noun = capitalizeWord(noun) }
            return nDigits > 0 ? noun + sep + randomDigits(nDigits) : noun
        }

        var adj = pick(Wordlists.adjectives)
        var noun = pick(Wordlists.nouns)
        if options.capitalize {
            adj = capitalizeWord(adj)
            noun = capitalizeWord(noun)
        }
        return adj + sep + noun + (nDigits > 0 ? sep + randomDigits(nDigits) : "")
    }

    // MARK: strength

    private static let wordSet: Set<String> = Set(Wordlists.effWords)
    private static let wordBits: Double = log2(Double(Wordlists.effWords.count))
    private static let maxWordLen: Int = Wordlists.effWords.reduce(0) { max($0, $1.utf16.count) }
    private static let commonSet: Set<String> = Set(Wordlists.commonPasswords)
    private static let commonBits: Double = log2(Double(Wordlists.commonPasswords.count))
    private static let trailingBits: Double = log2(43.0) // a trailing digit or symbol

    private static let keyRows: [[UInt16]] = {
        let rows = ["qwertyuiop", "asdfghjkl", "zxcvbnm"]
        var out: [[UInt16]] = rows.map { Array($0.utf16) }
        for r in rows { out.append(Array(r.utf16.reversed())) }
        return out
    }()

    private static let leet: [UInt16: UInt16] = [
        64: 97,   // @ -> a
        48: 111,  // 0 -> o
        49: 108,  // 1 -> l
        51: 101,  // 3 -> e
        52: 97,   // 4 -> a
        53: 115,  // 5 -> s
        55: 116,  // 7 -> t
        36: 115,  // $ -> s
        33: 105,  // ! -> i
    ]

    // All character tests work on UTF-16 code units and ASCII only, so this agrees
    // with the JavaScript (which indexes UTF-16 units) and C# versions exactly.
    private static func isLower(_ c: UInt16) -> Bool { return c >= 97 && c <= 122 }
    private static func isUpper(_ c: UInt16) -> Bool { return c >= 65 && c <= 90 }
    private static func isDigit(_ c: UInt16) -> Bool { return c >= 48 && c <= 57 }
    private static func isAlnum(_ c: UInt16) -> Bool { return isLower(c) || isUpper(c) || isDigit(c) }

    private static func string(_ units: ArraySlice<UInt16>) -> String {
        return String(decoding: units, as: UTF16.self)
    }

    private static func leetNormalize(_ s: ArraySlice<UInt16>) -> String {
        var out: [UInt16] = []
        out.reserveCapacity(s.count)
        for c in s {
            out.append(leet[c] ?? c)
        }
        return String(decoding: out, as: UTF16.self)
    }

    /// Bits to guess `s` if it is a very common password, a simple l33t version of
    /// one, or one of those followed by trailing digits/symbols; infinity if not.
    private static func commonMatchBits(_ s: [UInt16]) -> Double {
        let whole = s[0..<s.count]
        if commonSet.contains(string(whole)) || commonSet.contains(leetNormalize(whole)) {
            return commonBits
        }
        var end = s.count
        while end > 0 && !isLower(s[end - 1]) { end -= 1 }
        if end >= 3 && end < s.count {
            let stem = s[0..<end]
            if commonSet.contains(string(stem)) || commonSet.contains(leetNormalize(stem)) {
                return commonBits + Double(s.count - end) * trailingBits
            }
        }
        return Double.infinity
    }

    /// Estimates how hard a password is to guess. See core/tools.js for the method.
    static func estimateStrength(_ password: String) -> StrengthResult {
        let codes: [UInt16] = Array(password.utf16)
        let n = codes.count
        if n == 0 {
            return StrengthResult(bits: 0, score: 0, label: strengthLabels[0], tips: ["Enter a password."])
        }

        let lower: [UInt16] = codes.map { isUpper($0) ? $0 + 32 : $0 }

        var hasLower = false, hasUpper = false, hasDigit = false, hasSymbol = false, hasOther = false
        for c in codes {
            if isLower(c) { hasLower = true }
            else if isUpper(c) { hasUpper = true }
            else if isDigit(c) { hasDigit = true }
            else if c >= 32 && c <= 126 { hasSymbol = true }
            else { hasOther = true }
        }
        var pool = 0
        if hasLower { pool += 26 }
        if hasUpper { pool += 26 }
        if hasDigit { pool += 10 }
        if hasSymbol { pool += 33 }
        if hasOther { pool += 64 }
        var classCount = 0
        for flag in [hasLower, hasUpper, hasDigit, hasSymbol, hasOther] where flag { classCount += 1 }
        let poolBits = log2(Double(pool))

        var bits = 0.0
        var flagRepeat = false, flagSeq = false, flagKeys = false, flagCommon = false
        var dictWords = 0
        var i = 0
        while i < n {
            // 1. the same character repeated: aaaa
            var r = 1
            while i + r < n && codes[i + r] == codes[i] { r += 1 }
            if r >= 3 {
                bits += poolBits + log2(Double(r))
                flagRepeat = true
                i += r
                continue
            }

            // 2. a sequence stepping by +1 or -1: abc, 4321
            if i + 2 < n && isAlnum(codes[i]) {
                let d = Int(lower[i + 1]) - Int(lower[i])
                if (d == 1 || d == -1)
                    && Int(lower[i + 2]) - Int(lower[i + 1]) == d
                    && isAlnum(codes[i + 1]) && isAlnum(codes[i + 2]) {
                    var k = 3
                    while i + k < n && isAlnum(codes[i + k]) && Int(lower[i + k]) - Int(lower[i + k - 1]) == d {
                        k += 1
                    }
                    bits += poolBits + 1 + log2(Double(k))
                    flagSeq = true
                    i += k
                    continue
                }
            }

            // 3. a walk along a keyboard row: qwerty, lkjh
            var bestKey = 0
            for row in keyRows {
                guard let p = row.firstIndex(of: lower[i]) else { continue }
                var k = 0
                while i + k < n && p + k < row.count && row[p + k] == lower[i + k] { k += 1 }
                if k > bestKey { bestKey = k }
            }
            if bestKey >= 3 {
                bits += poolBits + 2 + log2(Double(bestKey))
                flagKeys = true
                i += bestKey
                continue
            }

            // 4. a dictionary word (longest match, 4+ letters): costs one pick from the list
            var matched = 0
            var len = min(maxWordLen, n - i)
            while len >= 4 {
                if wordSet.contains(string(lower[i..<(i + len)])) {
                    matched = len
                    break
                }
                len -= 1
            }
            if matched > 0 {
                var hasCap = false
                for k in i..<(i + matched) where isUpper(codes[k]) { hasCap = true }
                bits += wordBits + (hasCap ? 1.0 : 0.0)
                dictWords += 1
                i += matched
                continue
            }

            // 5. a year, 1900-2099: costs about 150 choices
            if i + 3 < n
                && isDigit(codes[i + 2]) && isDigit(codes[i + 3])
                && ((codes[i] == 49 && codes[i + 1] == 57) || (codes[i] == 50 && codes[i + 1] == 48)) {
                bits += log2(150.0)
                i += 4
                continue
            }

            // 6. an ordinary character
            bits += poolBits
            i += 1
        }

        // very common passwords (and password+digits, or simple l33t versions)
        let common = commonMatchBits(lower)
        if common != Double.infinity {
            flagCommon = true
            bits = min(bits, common)
        }

        // under 12 characters never rates above Fair: l33t words look random to this estimate
        let score: Int
        if bits < 28 { score = 0 }
        else if bits < 36 { score = 1 }
        else if bits < 60 || n < 12 { score = 2 }
        else if bits < 80 { score = 3 }
        else { score = 4 }

        var tips: [String] = []
        if n < 12 { tips.append("Use at least 12 characters.") }
        if flagCommon { tips.append("This is a very common password, or a small variation of one.") }
        if flagKeys { tips.append("Avoid keyboard patterns like qwerty.") }
        if flagSeq { tips.append("Avoid sequences like abc or 123.") }
        if flagRepeat { tips.append("Avoid repeated characters.") }
        if dictWords == 1 { tips.append("Avoid relying on a single dictionary word.") }
        if classCount == 1 && n < 16 { tips.append("Mix upper and lower case, numbers and symbols.") }

        return StrengthResult(bits: bits, score: score, label: strengthLabels[score], tips: tips)
    }
}
