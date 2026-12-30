// Core/CryptoSelfTest.swift
//
// A built-in known-answer test, runnable from Settings → Developer options.
//
// Why this exists: Swift Playgrounds (and a first-time Xcode setup with no
// test target yet) gives you no test runner, and nothing in this project
// has ever been compiled by its author. This is the one check that matters
// most — "does this Swift crypto produce byte-for-byte what the real
// JavaScript version produced?" — packaged so a person can run it with one
// tap on the device itself.
//
// The vector below is the same one documented in Crypto.swift's header: it
// was computed by running the actual core/crypto.js (Node), then
// independently reproduced in Python (hashlib.pbkdf2_hmac + the
// `cryptography` package's AESGCM). The password and plaintext are made up
// for this test; nothing here is, or touches, real vault data.
//
// What each check proves:
//   1. Key derivation — PBKDF2 (whichever backend is active) turns the
//      password+salt into exactly the same 32 bytes the JS version does.
//      If this fails, no vault or export file will ever be readable across
//      platforms, so it's checked first.
//   2. Encryption layout — sealing the known plaintext with a forced IV
//      gives exactly the known "ciphertext + 16-byte tag" bytes. This is
//      the check that catches the CryptoKit `.combined` trap described in
//      Crypto.encryptJSON.
//   3. Decryption — the app's own decryptJSON reads that known ciphertext
//      and recovers the plaintext fields.
//   4. Wrong key rejected — a different key must fail as .wrongPassword.
//      This is the "decryption failing IS the password check" property the
//      whole unlock flow depends on.
//   5. Round trip — the app's own encryptJSON → decryptJSON works.
//   6. Generator — correct length, and only characters from the allowed
//      sets (no I/O/l/0/1).

import CryptoKit
import Foundation

enum CryptoSelfTest {
    struct Outcome {
        let passed: Bool
        /// One line per check, "PASS …" or "FAIL …", plus the timing/backend line.
        let lines: [String]
    }

    private static let password = "correct horse battery staple"
    private static let saltBytes: [UInt8] = Array(0x00...0x0f)
    private static let ivBytes: [UInt8] = Array(0x00...0x0b)
    private static let iterations = 600_000
    private static let expectedKeyBase64 = "7xdxRO7JQgy8EJPSqLNEqSvFBtDU7JwCjdGfgyTYweY="
    private static let ivBase64 = "AAECAwQFBgcICQoL"
    private static let expectedCiphertextBase64 =
        "deTt7wXGVemfC70Yx5/h2cejnxr8ZqVAV3JLQLVMxxiMVW39/UIpYy4WjvQtTySyxrylEyIJNIQ68W5r190NBeULkUm50doh7cMWj0//8pzf9cEAI+NMMwFYmsVmkZxDtdaNOLd3YGlQGGfi937//k53E4Jxtwo="
    private static let plaintextJSON =
        #"{"entries":[{"id":"1","title":"Test","username":"u","password":"p","url":"","notes":"","updatedAt":0}]}"#

    /// Runs off the main thread (PBKDF2 at 600,000 iterations is slow by
    /// design — noticeably so on the CryptoKit fallback).
    static func run() async -> Outcome {
        CrashReporter.breadcrumb("self-test begin")
        defer { CrashReporter.breadcrumb("self-test end") }
        return await Task.detached(priority: .userInitiated) { CryptoSelfTest.runBlocking() }.value
    }

    private static func runBlocking() -> Outcome {
        var lines: [String] = []
        var allPassed = true

        func record(_ name: String, _ ok: Bool, _ detail: String = "") {
            if !ok { allPassed = false }
            lines.append((ok ? "PASS  " : "FAIL  ") + name + (detail.isEmpty ? "" : " — " + detail))
        }

        let started = Date()
        let salt = Data(saltBytes)
        let key = Crypto.deriveKey(password: password, salt: salt, iterations: iterations)
        let elapsed = Date().timeIntervalSince(started)

        // 1. Key derivation
        let keyBase64 = key.withUnsafeBytes { Data($0) }.base64EncodedString()
        record("Key derivation matches the JS version", keyBase64 == expectedKeyBase64,
               keyBase64 == expectedKeyBase64 ? "" : "got \(keyBase64)")

        // 2. Encryption layout (forced IV so the output is predictable)
        do {
            let nonce = try AES.GCM.Nonce(data: Data(ivBytes))
            let sealed = try AES.GCM.seal(Data(plaintextJSON.utf8), using: key, nonce: nonce)
            var combined = Data(sealed.ciphertext)
            combined.append(sealed.tag)
            let got = combined.base64EncodedString()
            record("Ciphertext + tag layout matches the JS version", got == expectedCiphertextBase64,
                   got == expectedCiphertextBase64 ? "" : "got \(got)")
        } catch {
            record("Ciphertext + tag layout matches the JS version", false, "\(error)")
        }

        // 3. Decrypt the known ciphertext with the app's own decrypt path
        do {
            let vault: VaultData = try Crypto.decryptJSON(
                key: key, ivBase64: ivBase64, ciphertextBase64: expectedCiphertextBase64, as: VaultData.self
            )
            let ok = vault.entries.count == 1
                && vault.entries[0].title == "Test"
                && vault.entries[0].username == "u"
                && vault.entries[0].password == "p"
            record("Decrypts the JS-produced ciphertext", ok)
        } catch {
            record("Decrypts the JS-produced ciphertext", false, "\(error)")
        }

        // 4. A different key must be rejected as a wrong password
        do {
            let wrongKey = SymmetricKey(size: .bits256)
            let _: VaultData = try Crypto.decryptJSON(
                key: wrongKey, ivBase64: ivBase64, ciphertextBase64: expectedCiphertextBase64, as: VaultData.self
            )
            record("Wrong key is rejected", false, "decryption unexpectedly succeeded")
        } catch VaultError.wrongPassword {
            record("Wrong key is rejected", true)
        } catch {
            record("Wrong key is rejected", false, "threw \(error) instead of wrongPassword")
        }

        // 5. Round trip through the app's own encrypt/decrypt
        do {
            let original = VaultData(entries: [
                Entry(id: "x", title: "Round trip", username: "me", password: "p@ss", url: "", notes: "", updatedAt: 1),
            ])
            let box = try Crypto.encryptJSON(key: key, data: original)
            let back: VaultData = try Crypto.decryptJSON(
                key: key, ivBase64: box.iv, ciphertextBase64: box.ciphertext, as: VaultData.self
            )
            record("Encrypt → decrypt round trip", back.entries == original.entries)
        } catch {
            record("Encrypt → decrypt round trip", false, "\(error)")
        }

        // 6. Password generator
        let allowed = Set("ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$%^&*()-_=+[]{}")
        let generated = Crypto.generatePassword(length: 64)
        record("Password generator output", generated.count == 64 && generated.allSatisfy { allowed.contains($0) })

        // 7+. Tools (wordlists, strength estimator vs the JS vectors, generators)
        ToolsSelfTest.run(record)

        lines.append("Backend: \(Crypto.kdfBackend) · key derivation took \(Double(Int((elapsed * 100).rounded())) / 100) s")
        return Outcome(passed: allPassed, lines: lines)
    }
}
