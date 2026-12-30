// Core/Crypto.swift
//
// Swift port of ../../../core/crypto.js (and the direct sibling of the
// Windows app's BurnLocker.Core/Crypto.cs — read that file's comments too,
// since this follows it closely). This is the only file in the iOS project
// that touches actual cryptography — same one-file-owns-crypto discipline
// as the other two ports, for the same reason: it's the single place a
// mistake would matter most, so it's the single place to review carefully.
//
// Design in plain terms (unchanged from the JS/C# versions):
//   - Nothing here ever sends anything anywhere. It only runs on the device.
//   - The master password itself is NEVER stored, anywhere, in any form.
//   - Instead, we derive an encryption key FROM the master password
//     (PBKDF2), and use that key to encrypt/decrypt the vault (AES-GCM).
//   - "Is the password correct?" is answered by "did decryption succeed?"
//     — there's no separate password hash stored to check against.
//
// Two Apple frameworks are used, both built into iOS — no third-party
// crypto dependency, same principle as the JS version using only the
// browser's Web Crypto API:
//   - CommonCrypto for PBKDF2. CryptoKit (Apple's modern Swift crypto
//     library) deliberately does NOT expose PBKDF2 — Apple's own stance is
//     that newer KDFs (HKDF, which CryptoKit does expose) are preferable
//     for NEW designs. But PBKDF2-SHA256 is what the JS/C# vaults already
//     use, and changing it would mean every existing vault and every
//     export file stops being readable, so this app matches them exactly
//     rather than picking a "better" KDF in isolation. CommonCrypto's
//     PBKDF2 is the standard, battle-tested way to get it on Apple
//     platforms.
//   - CryptoKit for AES-GCM, SHA-256, and secure random bytes.
//
// `import CommonCrypto` should work directly in an Xcode App target with no
// extra setup — Xcode provides its module map automatically for app
// targets (unlike a Swift Package, which needs a shim). If Xcode reports it
// can't find the module, see ios/README.md's troubleshooting section for
// the bridging-header fallback.
//
// VERIFIED TEST VECTOR — see ios/README.md's "Verifying the crypto port"
// section for how this was produced and how to turn it into a real XCTest.
// This exact input/output pair was computed by the REAL, already-shipped
// core/crypto.js (via Node) and independently reproduced byte-for-byte in
// Python (hashlib.pbkdf2_hmac + the `cryptography` package's AESGCM) before
// this file was written, so there is a verified ground truth to check this
// Swift implementation against once it can actually be compiled and run:
//
//   password:    "correct horse battery staple"
//   salt (hex):  000102030405060708090a0b0c0d0e0f
//   iterations:  600000
//   derived key (base64): 7xdxRO7JQgy8EJPSqLNEqSvFBtDU7JwCjdGfgyTYweY=
//
//   plaintext JSON: {"entries":[{"id":"1","title":"Test","username":"u","password":"p","url":"","notes":"","updatedAt":0}]}
//   iv (hex):    000102030405060708090a0b
//   ciphertext+tag (base64): deTt7wXGVemfC70Yx5/h2cejnxr8ZqVAV3JLQLVMxxiMVW39/UIpYy4WjvQtTySyxrylEyIJNIQ68W5r190NBeULkUm50doh7cMWj0//8pzf9cEAI+NMMwFYmsVmkZxDtdaNOLd3YGlQGGfi937//k53E4Jxtwo=
//
// If DeriveKey(password, salt, iterations) ever produces a different key
// for this input, or EncryptJson with that key + a forced IV of
// 00 01 02 ... 0b ever produces different ciphertext, something here has
// drifted from the JS/C# versions and export files will stop moving
// between platforms correctly.

// CommonCrypto is imported only where the compiler can actually find it.
// In a normal Xcode app target it always can. It's guarded because this
// project is also packaged as a Swift Playgrounds app (see
// ../../ios-playgrounds/), where its availability couldn't be confirmed
// ahead of time — if it's missing there, deriveKey() below quietly uses
// pbkdf2FallbackSHA256 (plain RFC 8018 PBKDF2 built on CryptoKit's HMAC)
// instead of failing to build. Both paths produce identical output; the
// in-app self-test (Core/CryptoSelfTest.swift) checks whichever one is
// active against the verified test vector above.
#if canImport(CommonCrypto)
import CommonCrypto
#endif
import CryptoKit
import Foundation

enum Crypto {
    /// Which PBKDF2 implementation this build is using — shown in
    /// Settings → Developer options next to the self-test result.
    static var kdfBackend: String {
        #if canImport(CommonCrypto)
        return "CommonCrypto"
        #else
        return "CryptoKit HMAC fallback"
        #endif
    }

    // OWASP's current recommended floor for PBKDF2-SHA256, matching the
    // JS/C# sides exactly. This is a MOVING target by design: Vault.swift
    // stores whichever iteration count was actually used to protect a
    // given vault, so this constant can be raised again later without
    // breaking anyone already using the app — see the migration logic in
    // Vault.unlock().
    static let defaultPBKDF2Iterations = 600_000

    private static let keyLengthBytes = 32 // AES-256
    private static let saltLengthBytes = 16
    private static let ivLengthBytes = 12 // recommended nonce size for AES-GCM
    private static let tagLengthBytes = 16 // 128-bit GCM authentication tag

    /// Random salt, generated fresh once per vault (stored alongside the
    /// vault, not secret).
    static func generateSalt() -> Data {
        Data(randomBytes(count: saltLengthBytes))
    }

    /// Derive an AES-256 key from a master password + salt. PBKDF2 with a
    /// high iteration count makes brute-forcing the master password
    /// computationally expensive even if someone steals the encrypted
    /// vault file.
    ///
    /// `iterations` defaults to `defaultPBKDF2Iterations`, but a caller can
    /// pass a specific value — Vault.swift does this to keep deriving an
    /// EXISTING vault's key with whatever iteration count it was actually
    /// created with, so raising the default here never breaks a vault
    /// created under an older, lower count.
    static func deriveKey(password: String, salt: Data, iterations: Int = defaultPBKDF2Iterations) -> SymmetricKey {
        let derivedKeyBytes: [UInt8]
        #if canImport(CommonCrypto)
        derivedKeyBytes = pbkdf2CommonCrypto(password: password, salt: salt, iterations: iterations)
        #else
        derivedKeyBytes = pbkdf2FallbackSHA256(
            password: Array(password.utf8), salt: [UInt8](salt),
            iterations: iterations, keyLength: keyLengthBytes
        )
        #endif
        return SymmetricKey(data: derivedKeyBytes)
    }

    /// Same as `deriveKey`, but runs the (deliberately slow) PBKDF2 off the
    /// main thread so the UI — the "working" spinner especially — keeps
    /// moving while it runs. Vault.swift uses this everywhere it derives a
    /// key; the plain synchronous version above is for the self-test and
    /// anywhere already off the main thread.
    static func deriveKeyAsync(password: String, salt: Data, iterations: Int = defaultPBKDF2Iterations) async -> SymmetricKey {
        CrashReporter.breadcrumb("key derivation started (\(kdfBackend), \(iterations) iterations)")
        let key = await Task.detached(priority: .userInitiated) {
            Crypto.deriveKey(password: password, salt: salt, iterations: iterations)
        }.value
        CrashReporter.breadcrumb("key derivation finished")
        return key
    }

    #if canImport(CommonCrypto)
    private static func pbkdf2CommonCrypto(password: String, salt: Data, iterations: Int) -> [UInt8] {
        // UTF-8 explicitly, to match JS's `new TextEncoder().encode(...)`
        // and C#'s `Encoding.UTF8.GetBytes(...)`, both of which always
        // encode as UTF-8 regardless of platform. CCKeyDerivationPBKDF's
        // `password` parameter is declared `const char *` (signed Int8 in
        // Swift) — re-interpreting the UTF-8 bytes as Int8 here (same bits,
        // just a different signedness label) is what lets this array bridge
        // directly to that parameter. Passing a [UInt8] here instead would
        // not compile: Swift's array-to-pointer bridging requires the
        // element type to match the parameter's pointee type exactly.
        let passwordBytes = Array(password.utf8).map { Int8(bitPattern: $0) }
        var derivedKeyBytes = [UInt8](repeating: 0, count: keyLengthBytes)

        let saltBytes = [UInt8](salt)
        let status = CCKeyDerivationPBKDF(
            CCPBKDFAlgorithm(kCCPBKDF2),
            passwordBytes, passwordBytes.count,
            saltBytes, saltBytes.count,
            CCPseudoRandomAlgorithm(kCCPRFHmacAlgSHA256),
            UInt32(iterations),
            &derivedKeyBytes, derivedKeyBytes.count
        )

        // kCCSuccess is 0. A non-zero status here means CommonCrypto itself
        // rejected the call (e.g. a bad parameter) — not a wrong password,
        // which is an entirely different, expected, and recoverable case
        // handled by AES-GCM's authentication tag check in decryptJSON
        // below. This should never actually happen with the fixed-size
        // inputs this app always passes.
        precondition(Int(status) == Int(kCCSuccess), "PBKDF2 key derivation failed with status \(status)")

        return derivedKeyBytes
    }
    #endif

    /// PBKDF2-HMAC-SHA256 (RFC 8018 §5.2) built directly on CryptoKit's
    /// HMAC, for builds where CommonCrypto isn't available. It is always
    /// compiled (even when CommonCrypto is present and used instead) so the
    /// self-test can cross-check it, but only `deriveKey` decides which one
    /// a real vault uses.
    ///
    /// The algorithm, in plain terms: for each 32-byte block of output,
    /// start with HMAC(password, salt || blockNumber), then repeatedly
    /// HMAC the previous result and XOR everything together — `iterations`
    /// times. That repeated work is the whole point; it's what makes each
    /// password guess expensive. A 32-byte key needs exactly one block.
    ///
    /// Slower than CommonCrypto (CryptoKit's HMAC allocates on every call),
    /// so expect a few seconds at 600,000 iterations instead of well under
    /// one — correct, just not fast. Security-wise it's the same function
    /// producing the same bytes; the self-test's known-answer check is the
    /// proof of that, not a claim to take on faith.
    static func pbkdf2FallbackSHA256(password: [UInt8], salt: [UInt8], iterations: Int, keyLength: Int) -> [UInt8] {
        let hmacKey = SymmetricKey(data: password)
        let hashLength = 32 // SHA-256 output size
        let blockCount = (keyLength + hashLength - 1) / hashLength

        var derived: [UInt8] = []
        derived.reserveCapacity(blockCount * hashLength)

        for blockIndex in 1...blockCount {
            // salt || INT_32_BE(blockIndex)
            var firstInput = salt
            firstInput.append(UInt8((blockIndex >> 24) & 0xff))
            firstInput.append(UInt8((blockIndex >> 16) & 0xff))
            firstInput.append(UInt8((blockIndex >> 8) & 0xff))
            firstInput.append(UInt8(blockIndex & 0xff))

            var u = Array(HMAC<SHA256>.authenticationCode(for: firstInput, using: hmacKey))
            var t = u

            if iterations > 1 {
                for _ in 2...iterations {
                    u = Array(HMAC<SHA256>.authenticationCode(for: u, using: hmacKey))
                    for i in 0..<hashLength {
                        t[i] ^= u[i]
                    }
                }
            }

            derived.append(contentsOf: t)
        }

        return Array(derived.prefix(keyLength))
    }

    /// SHA-256 hash of a raw key's bytes, base64-encoded. This exists for
    /// exactly one purpose: letting Vault.swift recognize "was the duress
    /// password just typed at the unlock screen" (see setDuressPassword /
    /// isDuressPassword there). It is NOT used anywhere in the main vault
    /// unlock path, which stays "did decryption succeed?" per the design
    /// note at the top of this file — the duress password has no
    /// ciphertext of its own to test a decrypt against, so it needs some
    /// other stored comparison value, the same way a conventional password
    /// hash works.
    static func hashRawKey(_ key: SymmetricKey) -> String {
        let digest = SHA256.hash(data: key.withUnsafeBytes { Data($0) })
        return Data(digest).base64EncodedString()
    }

    /// Encrypt an object under the given key. Returns base64 strings safe
    /// to store in a JSON file on disk.
    ///
    /// A fresh random IV/nonce is used every time — reusing a nonce with
    /// AES-GCM is the one mistake that breaks its guarantees, so a new one
    /// is generated per call, same as the JS/C# versions.
    ///
    /// CryptoKit's `AES.GCM.SealedBox.combined` is nonce || ciphertext ||
    /// tag all concatenated — NOT the layout this app's export format uses.
    /// The JS/C# versions keep the IV as its own separate field and
    /// concatenate only ciphertext + tag together for the "ciphertext"
    /// field, so this builds that combination by hand instead of using
    /// `.combined`. Getting this wrong would silently produce export files
    /// that look fine on this platform but can't be read by the extension,
    /// webapp, or Windows app (or the reverse) — see the verified test
    /// vector in this file's header comment for a concrete check.
    static func encryptJSON<T: Encodable>(key: SymmetricKey, data: T) throws -> (iv: String, ciphertext: String) {
        let nonce = AES.GCM.Nonce() // CryptoKit generates this randomly
        let plaintext = try JSONEncoder.burnLocker.encode(data)
        let sealedBox = try AES.GCM.seal(plaintext, using: key, nonce: nonce)

        var combined = Data(sealedBox.ciphertext)
        combined.append(sealedBox.tag)

        return (Data(nonce).base64EncodedString(), combined.base64EncodedString())
    }

    /// Decrypt back to an object. AES-GCM is "authenticated" encryption:
    /// if the key is wrong (wrong master password) or the data was
    /// tampered with, this throws instead of silently returning garbage.
    /// That's what lets Vault.swift use "did decryption succeed?" as the
    /// password check.
    static func decryptJSON<T: Decodable>(key: SymmetricKey, ivBase64: String, ciphertextBase64: String, as type: T.Type) throws -> T {
        guard let ivData = Data(base64Encoded: ivBase64),
              let combined = Data(base64Encoded: ciphertextBase64),
              combined.count >= tagLengthBytes else {
            throw VaultError.wrongPassword
        }

        let ciphertext = combined.prefix(combined.count - tagLengthBytes)
        let tag = combined.suffix(tagLengthBytes)

        do {
            let nonce = try AES.GCM.Nonce(data: ivData)
            let sealedBox = try AES.GCM.SealedBox(nonce: nonce, ciphertext: ciphertext, tag: tag)
            let plaintext = try AES.GCM.open(sealedBox, using: key)
            return try JSONDecoder.burnLocker.decode(T.self, from: plaintext)
        } catch is DecodingError {
            // A JSON decode failure after a SUCCESSFUL decrypt means the
            // key was right but the shape was unexpected — rethrow as-is
            // so callers can tell this apart from a wrong password if they
            // ever need to.
            throw VaultError.corruptData
        } catch {
            // Any CryptoKit failure here (bad tag, bad nonce length, etc.)
            // is the authenticated-encryption check failing — this IS the
            // password check. See the summary above.
            throw VaultError.wrongPassword
        }
    }

    /// Cryptographically secure password generator. Uses rejection
    /// sampling (not modulo on random bytes) so every allowed character
    /// stays equally likely — a `% charset.count` shortcut subtly biases
    /// toward the low end of the charset, which is a real weakness in a
    /// "random" password. Same character sets and exclusions as the JS/C#
    /// versions (no I/O/l/0/1 — easy to misread), so a generated password
    /// looks the same kind of "shape" on every platform.
    static func generatePassword(
        length: Int = 20,
        uppercase: Bool = true,
        lowercase: Bool = true,
        numbers: Bool = true,
        symbols: Bool = true
    ) -> String {
        var charset = ""
        if uppercase { charset += "ABCDEFGHJKLMNPQRSTUVWXYZ" } // no I/O — easy to misread
        if lowercase { charset += "abcdefghijkmnopqrstuvwxyz" } // no l
        if numbers { charset += "23456789" } // no 0/1
        if symbols { charset += "!@#$%^&*()-_=+[]{}" }

        precondition(!charset.isEmpty, "At least one character set must be enabled")
        let charsetArray = Array(charset)

        let maxValid = 256 - (256 % charsetArray.count)
        var result = ""
        result.reserveCapacity(length)

        while result.count < length {
            var byte: UInt8 = 0
            let status = SecRandomCopyBytes(kSecRandomDefault, 1, &byte)
            precondition(status == errSecSuccess, "SecRandomCopyBytes failed with status \(status)")
            if Int(byte) >= maxValid { continue } // reject biased range, try again
            result.append(charsetArray[Int(byte) % charsetArray.count])
        }

        return result
    }
}

/// Thrown wherever the JS version throws WrongPasswordError / the C#
/// version throws WrongPasswordException: a master password (or duress
/// password, or import password) that failed to decrypt.
enum VaultError: Error {
    case wrongPassword
    case noVaultExists
    case notUnlocked
    case entryNotFound
    case corruptData
    case notBurnLockerExport
    case validation(String)
}

extension JSONEncoder {
    /// camelCase field names, matching core/vault.js's plain JSON objects
    /// exactly — Swift's own naming convention already matches, so unlike
    /// the C# port, no CodingKeys renaming is needed anywhere in this app.
    static let burnLocker: JSONEncoder = {
        let encoder = JSONEncoder()
        return encoder
    }()
}

extension JSONDecoder {
    static let burnLocker = JSONDecoder()
}

/// Cryptographically secure random bytes of an arbitrary length — used by
/// generateSalt() (16 bytes) above. AES-GCM's own nonce already has a fixed
/// 12-byte size tied to the algorithm, so this is a separate, general
/// helper rather than something borrowed from `AES.GCM.Nonce`.
private func randomBytes(count: Int) -> [UInt8] {
    var bytes = [UInt8](repeating: 0, count: count)
    let status = SecRandomCopyBytes(kSecRandomDefault, count, &bytes)
    precondition(status == errSecSuccess, "SecRandomCopyBytes failed with status \(status)")
    return bytes
}
