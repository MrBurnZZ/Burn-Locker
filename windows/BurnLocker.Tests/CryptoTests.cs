// Mirrors tests/test-crypto.mjs, plus (most importantly) known-answer
// cross-compatibility tests against vectors generated from the REAL
// core/crypto.js — not hand-invented numbers. See
// windows/vectors/generate-vectors.mjs, which produced every literal
// value below by actually running the JS code. If crypto.js ever changes,
// re-run that script and update the constants here to match.
//
// Run with: dotnet test windows/BurnLocker.Tests

using System.Security.Cryptography;
using BurnLocker.Core;
using Xunit;

namespace BurnLocker.Tests;

public class CryptoTests
{
    // --- Self-consistency: encrypt and decrypt on the C# side alone ---

    [Fact]
    public void EncryptThenDecrypt_RoundTripsTheSameData()
    {
        byte[] salt = Crypto.GenerateSalt();
        byte[] key = Crypto.DeriveKey("a reasonable master password", salt, iterations: 1000);
        var original = new VaultData
        {
            Entries = new List<Entry>
            {
                new() { Id = "1", Title = "Example", Username = "nate", Password = "s3cret", Url = "example.com", Notes = "n", UpdatedAt = 123 },
            },
        };

        (string iv, string ciphertext) = Crypto.EncryptJson(key, original);
        VaultData decrypted = Crypto.DecryptJson<VaultData>(key, iv, ciphertext);

        Assert.Single(decrypted.Entries);
        Assert.Equal("Example", decrypted.Entries[0].Title);
        Assert.Equal("s3cret", decrypted.Entries[0].Password);
    }

    [Fact]
    public void Decrypt_WithWrongKey_ThrowsInsteadOfReturningGarbage()
    {
        byte[] salt = Crypto.GenerateSalt();
        byte[] rightKey = Crypto.DeriveKey("right password", salt, iterations: 1000);
        byte[] wrongKey = Crypto.DeriveKey("wrong password", salt, iterations: 1000);

        (string iv, string ciphertext) = Crypto.EncryptJson(rightKey, new VaultData());

        Assert.Throws<AuthenticationTagMismatchException>(() =>
            Crypto.DecryptJson<VaultData>(wrongKey, iv, ciphertext));
    }

    [Fact]
    public void GenerateSalt_Is16BytesAndActuallyRandom()
    {
        byte[] a = Crypto.GenerateSalt();
        byte[] b = Crypto.GenerateSalt();
        Assert.Equal(16, a.Length);
        Assert.NotEqual(Convert.ToBase64String(a), Convert.ToBase64String(b));
    }

    // --- Known-answer cross-compatibility tests: real JS output ---

    [Fact]
    public void CrossCompat_DecryptsAFileEncryptedByTheRealJsCrypto_LowIterations()
    {
        byte[] salt = Convert.FromBase64String("AQIDBAUGBwgJCgsMDQ4PEA==");
        byte[] key = Crypto.DeriveKey("correct horse battery staple", salt, iterations: 1000);

        VaultData decrypted = Crypto.DecryptJson<VaultData>(
            key,
            ivBase64: "uc5wNUs4JilKGnZx",
            ciphertextBase64: "+EhNBngw/JfOtcn2BKn+1jv8FshNr6z+0JXz4ZpR+QzWD9a3jn/Tzm/VuuZ14WNjAmFTHtvVsuu3bJVA4QA9hW8whlAYXtKe4iGLM7uiPTn/U4eAnItqNVMZTvceCu+G/P/Sjma5nT86+jtETrULFiU+DWLLLrnt/7wSbQ1dMVAYDxFHXx+1mAR3+g/u9xU7Rbuk6wOY8De2ZE0=");

        Assert.Single(decrypted.Entries);
        Entry entry = decrypted.Entries[0];
        Assert.Equal("e1", entry.Id);
        Assert.Equal("Example", entry.Title);
        Assert.Equal("nate", entry.Username);
        Assert.Equal("hunter2", entry.Password);
        Assert.Equal("example.com", entry.Url);
        Assert.Equal(1700000000000, entry.UpdatedAt);
    }

    [Fact]
    public void CrossCompat_DecryptsAFileEncryptedByTheRealJsCrypto_AtRealProductionIterationCount()
    {
        // 600,000 iterations — the actual Crypto.DefaultPbkdf2Iterations
        // value, not a fast test-only count. Confirms both that the
        // envelope format matches AND that 600k iterations round-trips
        // correctly (not just quickly) on the .NET side.
        byte[] salt = Convert.FromBase64String("EA8ODQwLCgkIBwYFBAMCAQ==");
        Assert.Equal(Crypto.DefaultPbkdf2Iterations, 600_000);
        byte[] key = Crypto.DeriveKey("Tr0ub4dor&3 correct horse", salt, iterations: 600_000);

        VaultData decrypted = Crypto.DecryptJson<VaultData>(
            key,
            ivBase64: "EBRWvw601t3TbACK",
            ciphertextBase64: "zZP0bWsQ70ChJGjPjiAqfk2k5rT02RVi77rMnIXp");

        Assert.Empty(decrypted.Entries);
    }

    [Fact]
    public void CrossCompat_WrongPasswordAgainstARealJsEncryptedFile_FailsToDecrypt()
    {
        byte[] salt = Convert.FromBase64String("BQUFBQUFBQUFBQUFBQUFBQ==");
        byte[] wrongKey = Crypto.DeriveKey("not the real password", salt, iterations: 1000);

        Assert.Throws<AuthenticationTagMismatchException>(() =>
            Crypto.DecryptJson<VaultData>(
                wrongKey,
                ivBase64: "9mQAEw/jCncTvCq6",
                ciphertextBase64: "JfSnT14b+dVlvJyUnoGVTMarSddiQN//75TONxYkSfxSacBFUpCsNT0Ci0JgO2W2lB8xXJPGi8MDoPtvHFeQxGCA8mtkNB51AgWRNtRfkV/yP6tFYN6x+u1z8yhLd6w2FqMsxoaukdX5Fznlns9vwRTnRx8Rf5YiUg=="));
    }

    [Fact]
    public void CrossCompat_HashRawKey_MatchesTheRealJsDuressVerifier()
    {
        byte[] salt = Convert.FromBase64String("CQkJCQkJCQkJCQkJCQkJCQ==");
        byte[] key = Crypto.DeriveKey("a totally different password!", salt, iterations: 1000);
        string verifier = Crypto.HashRawKey(key);

        Assert.Equal("0cz6SPGsUZ3sxufQGyJUem5fY8OxOTV1bspSZHQnu1E=", verifier);
    }

    // --- Password generator ---

    [Theory]
    [InlineData(8)]
    [InlineData(20)]
    [InlineData(64)]
    public void GeneratePassword_ProducesExactlyTheRequestedLength(int length)
    {
        string password = Crypto.GeneratePassword(length: length);
        Assert.Equal(length, password.Length);
    }

    [Fact]
    public void GeneratePassword_NeverIncludesEasilyMisreadCharacters()
    {
        string password = Crypto.GeneratePassword(length: 500); // long enough to sample the whole charset with high probability
        foreach (char excluded in new[] { 'I', 'O', 'l', '0', '1' })
        {
            Assert.DoesNotContain(excluded, password);
        }
    }

    [Fact]
    public void GeneratePassword_RespectsDisabledCharacterSets()
    {
        string numbersOnly = Crypto.GeneratePassword(length: 50, uppercase: false, lowercase: false, numbers: true, symbols: false);
        Assert.All(numbersOnly, c => Assert.True(char.IsDigit(c)));
    }

    [Fact]
    public void GeneratePassword_ThrowsWhenNoCharacterSetIsEnabled()
    {
        Assert.Throws<ArgumentException>(() =>
            Crypto.GeneratePassword(uppercase: false, lowercase: false, numbers: false, symbols: false));
    }

    [Fact]
    public void GeneratePassword_TwoCallsProduceDifferentPasswords()
    {
        string a = Crypto.GeneratePassword();
        string b = Crypto.GeneratePassword();
        Assert.NotEqual(a, b);
    }
}
