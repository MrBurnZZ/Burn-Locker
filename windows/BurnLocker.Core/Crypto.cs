// BurnLocker.Core/Crypto.cs
//
// C# port of ../../core/crypto.js. This is the only file in the Windows
// project that touches actual cryptography — same one-file-owns-crypto
// discipline as the JS original, for the same reason: it's the single
// place a mistake would matter most, so it's the single place to review
// carefully.
//
// Design in plain terms (unchanged from the JS version):
//   - Nothing here ever sends anything anywhere. It only runs on the device.
//   - The master password itself is NEVER stored, anywhere, in any form.
//   - Instead, we derive an encryption key FROM the master password
//     (PBKDF2), and use that key to encrypt/decrypt the vault (AES-GCM).
//   - "Is the password correct?" is answered by "did decryption succeed?"
//     — there's no separate password hash stored to check against.
//   - Uses only .NET's own System.Security.Cryptography. No third-party
//     crypto library to trust, same principle as the JS version using only
//     the browser's built-in Web Crypto API.
//
// One real difference from the JS version, worth knowing before you read
// the rest of this file: Web Crypto's derived keys can be marked
// "non-extractable" — a runtime guarantee that the raw key bytes can never
// be read back out of the CryptoKey object, only used. .NET has no
// equivalent concept: a derived key here is just a byte[] in memory, and
// anything holding a reference to it can read it. That's not a flaw in
// .NET's crypto APIs, just a different model — but it means the discipline
// that used to be partly enforced by the runtime (JS) now has to be
// enforced by how this code is used (C#): never persist a raw key, clear
// it from memory the moment it's no longer needed (see Vault.cs), and
// never log or serialize it. Nothing in this file does any of those
// things, but it's on every caller of DeriveKey to keep it that way too.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BurnLocker.Core;

public static class Crypto
{
    // OWASP's current recommended floor for PBKDF2-SHA256, matching the JS
    // side exactly (core/crypto.js's DEFAULT_PBKDF2_ITERATIONS). This is a
    // MOVING target by design: Vault.cs stores whichever iteration count
    // was actually used to protect a given vault, so this constant can be
    // raised again later without breaking anyone already using the app —
    // see the migration logic in Vault.Unlock().
    public const int DefaultPbkdf2Iterations = 600_000;

    private const int KeyLengthBytes = 32; // AES-256
    private const int SaltLengthBytes = 16;
    private const int IvLengthBytes = 12; // recommended nonce size for AES-GCM
    private const int TagLengthBytes = 16; // 128-bit GCM authentication tag

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Random salt, generated fresh once per vault (stored alongside the
    /// vault, not secret).
    /// </summary>
    public static byte[] GenerateSalt() => RandomNumberGenerator.GetBytes(SaltLengthBytes);

    /// <summary>
    /// Derive an AES-256 key from a master password + salt. PBKDF2 with a
    /// high iteration count makes brute-forcing the master password
    /// computationally expensive even if someone steals the encrypted
    /// vault file.
    ///
    /// Returns the raw key bytes directly — see the file-level comment
    /// above for why there's no "non-extractable key object" concept here
    /// the way there is in the JS version, and what that means for callers.
    ///
    /// <paramref name="iterations"/> defaults to
    /// <see cref="DefaultPbkdf2Iterations"/>, but a caller can pass a
    /// specific value — Vault.cs does this to keep deriving an EXISTING
    /// vault's key with whatever iteration count it was actually created
    /// with, so raising the default here never breaks a vault created
    /// under an older, lower count.
    /// </summary>
    public static byte[] DeriveKey(string masterPassword, byte[] salt, int iterations = DefaultPbkdf2Iterations)
    {
        // UTF-8 explicitly, to match JS's `new TextEncoder().encode(...)`,
        // which always encodes as UTF-8 regardless of platform.
        byte[] passwordBytes = Encoding.UTF8.GetBytes(masterPassword);
        return Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, iterations, HashAlgorithmName.SHA256, KeyLengthBytes);
    }

    /// <summary>
    /// SHA-256 hash of a raw key's bytes, base64-encoded. This exists for
    /// exactly one purpose: letting Vault.cs recognize "was the duress
    /// password just typed at the unlock screen" (see SetDuressPassword /
    /// IsDuressPassword there). It is NOT used anywhere in the main vault
    /// unlock path, which stays "did decryption succeed?" per the design
    /// note at the top of this file — the duress password has no
    /// ciphertext of its own to test a decrypt against, so it needs some
    /// other stored comparison value, the same way a conventional password
    /// hash works. That's a narrower guarantee than the rest of this file,
    /// which is why it's kept to this one clearly-labeled function rather
    /// than baked into DeriveKey.
    /// </summary>
    public static string HashRawKey(byte[] rawKey) => Convert.ToBase64String(SHA256.HashData(rawKey));

    /// <summary>
    /// Encrypt an object under the given key. Returns base64 strings safe
    /// to store in a JSON file on disk.
    ///
    /// A fresh random IV/nonce is used every time — reusing a nonce with
    /// AES-GCM is the one mistake that breaks its guarantees, so a new one
    /// is generated per call, same as the JS version.
    ///
    /// Web Crypto's AES-GCM implementation appends its 16-byte
    /// authentication tag to the end of the returned ciphertext. .NET's
    /// <see cref="AesGcm"/> keeps the tag as a separate output instead —
    /// this method re-appends it by hand so the resulting base64 string is
    /// byte-for-byte what the JS version would have produced for the same
    /// key/IV/plaintext, which is what makes an export file from either
    /// platform importable on the other.
    /// </summary>
    public static (string Iv, string Ciphertext) EncryptJson<T>(byte[] key, T data)
    {
        byte[] iv = RandomNumberGenerator.GetBytes(IvLengthBytes);
        byte[] plaintext = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data, JsonOptions));

        byte[] ciphertext = new byte[plaintext.Length];
        byte[] tag = new byte[TagLengthBytes];
        using (var aesGcm = new AesGcm(key, TagLengthBytes))
        {
            aesGcm.Encrypt(iv, plaintext, ciphertext, tag);
        }

        byte[] combined = new byte[ciphertext.Length + tag.Length];
        Buffer.BlockCopy(ciphertext, 0, combined, 0, ciphertext.Length);
        Buffer.BlockCopy(tag, 0, combined, ciphertext.Length, tag.Length);

        return (Convert.ToBase64String(iv), Convert.ToBase64String(combined));
    }

    /// <summary>
    /// Decrypt back to an object. AES-GCM is "authenticated" encryption:
    /// if the key is wrong (wrong master password) or the data was
    /// tampered with, this throws instead of silently returning garbage.
    /// That's what lets Vault.cs use "did decryption succeed?" as the
    /// password check — .NET throws
    /// <see cref="AuthenticationTagMismatchException"/> (a subclass of
    /// <see cref="CryptographicException"/>) on a bad tag, the direct
    /// equivalent of Web Crypto's decrypt() rejecting its promise.
    /// </summary>
    public static T DecryptJson<T>(byte[] key, string ivBase64, string ciphertextBase64)
    {
        byte[] iv = Convert.FromBase64String(ivBase64);
        byte[] combined = Convert.FromBase64String(ciphertextBase64);

        if (combined.Length < TagLengthBytes)
        {
            throw new CryptographicException("Ciphertext is too short to contain a GCM authentication tag.");
        }

        int cipherLength = combined.Length - TagLengthBytes;
        byte[] ciphertext = combined[..cipherLength];
        byte[] tag = combined[cipherLength..];
        byte[] plaintext = new byte[cipherLength];

        using (var aesGcm = new AesGcm(key, TagLengthBytes))
        {
            // Throws on a wrong key or tampered data — this IS the
            // password check. See the summary above.
            aesGcm.Decrypt(iv, ciphertext, tag, plaintext);
        }

        return JsonSerializer.Deserialize<T>(plaintext, JsonOptions)
               ?? throw new JsonException("Decrypted payload deserialized to null.");
    }

    /// <summary>
    /// Cryptographically secure password generator. Uses rejection
    /// sampling (not modulo on random bytes) so every allowed character
    /// stays equally likely — a `% charset.Length` shortcut subtly biases
    /// toward the low end of the charset, which is a real weakness in a
    /// "random" password. Same character sets and exclusions as the JS
    /// version (no I/O/l/0/1 — easy to misread), so a generated password
    /// looks the same kind of "shape" on either platform.
    /// </summary>
    public static string GeneratePassword(
        int length = 20,
        bool uppercase = true,
        bool lowercase = true,
        bool numbers = true,
        bool symbols = true)
    {
        string charset = "";
        if (uppercase) charset += "ABCDEFGHJKLMNPQRSTUVWXYZ"; // no I/O — easy to misread
        if (lowercase) charset += "abcdefghijkmnopqrstuvwxyz"; // no l
        if (numbers) charset += "23456789"; // no 0/1
        if (symbols) charset += "!@#$%^&*()-_=+[]{}";

        if (charset.Length == 0)
        {
            throw new ArgumentException("At least one character set must be enabled.");
        }

        int maxValid = 256 - (256 % charset.Length);
        var result = new StringBuilder(length);
        Span<byte> buf = stackalloc byte[1];

        while (result.Length < length)
        {
            RandomNumberGenerator.Fill(buf);
            if (buf[0] >= maxValid) continue; // reject biased range, try again
            result.Append(charset[buf[0] % charset.Length]);
        }

        return result.ToString();
    }
}
