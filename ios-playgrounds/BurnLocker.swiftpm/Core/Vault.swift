// Core/Vault.swift
//
// Swift port of ../../../core/vault.js (and the direct sibling of the
// Windows app's BurnLocker.Core/Vault.cs — read that file's comments too,
// since this follows it closely). Sits one layer above Crypto.swift: this
// is where "the vault" as a concept lives — creating it, unlocking it, and
// adding/editing/removing entries. It doesn't know or care that it's backed
// by a real file on disk (via FileVaultStorage) instead of
// chrome.storage.local/localStorage or a Windows file — that's
// VaultStorage's job — which is what keeps this class's logic a direct
// match of the JS/C# originals.
//
// Everything here that's a security-relevant DECISION (when to upgrade
// PBKDF2 iterations, what "wipe" is scoped to, how the duress password
// works, how import matches entries) is carried over unchanged from the JS
// version, which has its own reasoning written out in core/vault.js — read
// that file alongside this one if you want the full "why," not just the
// "what."
//
// One difference from the C# port worth calling out: Crypto.decryptJSON
// already throws the specific VaultError case a caller needs
// (.wrongPassword for a bad key/tampered ciphertext, .corruptData for a
// successful decrypt that didn't deserialize) — unlike C#'s DecryptJson,
// which throws .NET's own CryptographicException/JsonException that
// Vault.cs then has to catch and translate. So methods below that call
// Crypto.decryptJSON mostly just let its error propagate as-is, rather than
// wrapping it, and still end up with the same caller-visible behavior as
// the C# version.

import CryptoKit
import Foundation

// Pinned to the main actor: every call site in this app (AppModel and the
// SwiftUI views) is already on the main actor, and Vault's `key`/`data`
// are mutated across `await` suspension points with no locking of their
// own — the same "only ever touched from one thread" trust the JS/C#
// ports also rely on, just made a compiler-checked guarantee here instead
// of an informal rule.
@MainActor
final class Vault {
    // What a vault created before iteration counts were stored alongside it
    // must have used — PBKDF2's original hardcoded value. Only used as a
    // fallback when a stored blob (or an old export file) has no
    // iterations field of its own.
    private static let legacyPBKDF2Iterations = 310_000

    // Export-file format tag, shared by every platform.
    private static let exportFormat = "burn-locker-export"

    private enum DuressChange {
        case keep
        case set(DuressConfig)
        case clear
    }

    private let storage: VaultStorage

    private var key: SymmetricKey? // the in-memory AES key, only set while unlocked
    private var data: VaultData? // { entries: [...] }, only set while unlocked

    init(storage: VaultStorage) {
        self.storage = storage
    }

    var unlocked: Bool { key != nil }

    /// Has a vault already been created on this device?
    func exists() async throws -> Bool {
        try await storage.get() != nil
    }

    /// First-time setup: pick a master password and create an empty vault.
    func create(masterPassword: String) async throws {
        CrashReporter.breadcrumb("vault.create begin")
        let salt = Crypto.generateSalt()
        key = await Crypto.deriveKeyAsync(password: masterPassword, salt: salt, iterations: Crypto.defaultPBKDF2Iterations)
        data = VaultData(entries: [])
        try await persist(newSalt: salt, newIterations: Crypto.defaultPBKDF2Iterations)
    }

    /// Attempt to unlock an existing vault. Throws `VaultError.wrongPassword`
    /// if the master password is incorrect (decryption failing IS the
    /// password check — see Crypto.swift for why).
    ///
    /// Also carries a one-time, backward-compatible security upgrade: a
    /// vault created back when the iteration count was lower gets quietly
    /// re-derived with today's `defaultPBKDF2Iterations` and a fresh salt,
    /// right after its password is confirmed correct — the same
    /// "upgrade on next login" pattern a lot of password-hashing systems
    /// use. This only happens once per vault (after which its stored
    /// iteration count matches the default, so this check is a no-op on
    /// every later unlock). Doing it this way — rather than just raising
    /// the constant — is deliberate: silently changing what a stored value
    /// means broke real unlocks once already in this project's history, so
    /// this stores what was actually used.
    func unlock(masterPassword: String) async throws {
        guard let blob = try await storage.get() else {
            throw VaultError.noVaultExists
        }

        guard let saltData = Data(base64Encoded: blob.salt) else {
            throw VaultError.corruptData
        }

        let storedIterations = Self.effectiveIterations(blob.iterations)
        let derivedKey = await Crypto.deriveKeyAsync(password: masterPassword, salt: saltData, iterations: storedIterations)
        try await unlockWithKey(derivedKey)

        if storedIterations < Crypto.defaultPBKDF2Iterations {
            let newSalt = Crypto.generateSalt()
            key = await Crypto.deriveKeyAsync(password: masterPassword, salt: newSalt, iterations: Crypto.defaultPBKDF2Iterations)
            try await persist(newSalt: newSalt, newIterations: Crypto.defaultPBKDF2Iterations)
        }
    }

    /// Unlock using an already-derived key instead of a password — the
    /// equivalent of the JS version's "stay unlocked for this browser
    /// session" cache restore. Throws `VaultError.wrongPassword` if the key
    /// doesn't decrypt the stored vault (e.g. a stale/corrupt cache).
    func unlockWithKey(_ candidateKey: SymmetricKey) async throws {
        guard let blob = try await storage.get() else {
            throw VaultError.noVaultExists
        }

        let decrypted: VaultData = try Crypto.decryptJSON(
            key: candidateKey, ivBase64: blob.iv, ciphertextBase64: blob.ciphertext, as: VaultData.self
        )

        key = candidateKey
        data = decrypted
    }

    /// Derive a copy of the vault key directly from the master password and
    /// the vault's stored salt — independent of whatever key this instance
    /// currently holds after `create`/`unlock`. Used for exactly one
    /// purpose: handing the caller raw key bytes to cache for a "stay
    /// unlocked this session" feature, mirroring the JS version's
    /// `deriveExtractableKey()`/`exportKeyRaw()` split and the C# port's
    /// `DeriveExtractableKeyAsync`. Requires a vault to already exist on
    /// disk; does not require this Vault instance to already be unlocked.
    func deriveExtractableKey(masterPassword: String) async throws -> SymmetricKey {
        guard let blob = try await storage.get() else {
            throw VaultError.noVaultExists
        }
        return try await Self.deriveKeyFromStoredSalt(blob: blob, password: masterPassword)
    }

    /// Wipe the in-memory key and decrypted data. Call this on lock/close.
    func lock() {
        key = nil
        data = nil
    }

    func getEntries() throws -> [Entry] {
        try assertUnlocked()
        return data!.entries
    }

    @discardableResult
    func addEntry(title: String, username: String, password: String, url: String = "", notes: String = "") async throws -> Entry {
        try assertUnlocked()
        let entry = Entry(
            id: UUID().uuidString,
            title: title, username: username, password: password, url: url, notes: notes,
            updatedAt: Self.nowMs()
        )
        data!.entries.append(entry)
        try await persist()
        return entry
    }

    @discardableResult
    func updateEntry(id: String, applyChanges: (inout Entry) -> Void) async throws -> Entry {
        try assertUnlocked()
        guard let index = data!.entries.firstIndex(where: { $0.id == id }) else {
            throw VaultError.entryNotFound
        }
        applyChanges(&data!.entries[index])
        data!.entries[index].updatedAt = Self.nowMs()
        try await persist()
        return data!.entries[index]
    }

    func deleteEntry(id: String) async throws {
        try assertUnlocked()
        data!.entries.removeAll { $0.id == id }
        try await persist()
    }

    private func assertUnlocked() throws {
        if !unlocked {
            throw VaultError.notUnlocked
        }
    }

    /// Checks whether `password` is this vault's real master password,
    /// without changing anything and without requiring the vault to
    /// already be unlocked. Used to gate sensitive actions (deleting the
    /// vault, setting/removing the duress password) behind proof of the
    /// master password, the same re-verify-don't-trust-the-session
    /// approach `exportEntries` has always used.
    func verifyMasterPassword(_ password: String) async throws -> Bool {
        guard let blob = try await storage.get() else {
            throw VaultError.noVaultExists
        }

        let verifyKey = try await Self.deriveKeyFromStoredSalt(blob: blob, password: password)
        do {
            let _: VaultData = try Crypto.decryptJSON(
                key: verifyKey, ivBase64: blob.iv, ciphertextBase64: blob.ciphertext, as: VaultData.self
            )
            return true
        } catch VaultError.wrongPassword {
            return false
        }
        // Any other error (e.g. .corruptData) is a real problem with the
        // stored blob itself, not "wrong password" — let it propagate,
        // same as the C# port only catching CryptographicException.
    }

    /// Package the current entries into an encrypted, portable file — this
    /// is how entries move between Burn Locker and the extension/webapp/
    /// Windows app, since there's no live sync anywhere in this project.
    /// Re-verifies the master password against the actual stored vault
    /// first (rather than trusting whatever was typed), so a typo here
    /// fails loudly now instead of producing a file that silently can't be
    /// decrypted later. The export is protected with its own fresh salt —
    /// never the live vault's — so it's a self-contained encrypted
    /// artifact in its own right, not merely a copy of vault internals.
    func exportEntries(masterPassword: String) async throws -> ExportFile {
        guard try await verifyMasterPassword(masterPassword) else {
            throw VaultError.wrongPassword
        }

        let exportSalt = Crypto.generateSalt()
        let exportIterations = Crypto.defaultPBKDF2Iterations
        let exportKey = await Crypto.deriveKeyAsync(password: masterPassword, salt: exportSalt, iterations: exportIterations)
        let (iv, ciphertext) = try Crypto.encryptJSON(key: exportKey, data: VaultData(entries: data!.entries))

        return ExportFile(
            format: Self.exportFormat,
            version: 1,
            salt: exportSalt.base64EncodedString(),
            iterations: exportIterations,
            iv: iv,
            ciphertext: ciphertext,
            exportedAt: Self.nowMs()
        )
    }

    /// Decrypt a file produced by `exportEntries` (from Burn Locker, the
    /// extension, or the webapp — the format is shared across all
    /// platforms) and merge its entries into the currently unlocked vault.
    ///
    /// "Same entry" is decided by matching title + username
    /// (case-insensitive, trimmed) against what's already here — there's
    /// no shared id between separate vaults to match on, so this is a
    /// heuristic, not a guarantee. For each incoming entry:
    ///   - no match found              -> added as a new entry
    ///   - match found, incoming newer -> the existing entry is updated in
    ///                                    place (its id is kept)
    ///   - match found, not newer      -> skipped, nothing changes
    /// "Newer" compares each entry's `updatedAt` timestamp, so importing
    /// the same file twice is a no-op the second time rather than creating
    /// duplicates.
    @discardableResult
    func importEntries(_ exportedFile: ExportFile, password: String) async throws -> ImportResult {
        try assertUnlocked()
        guard exportedFile.format == Self.exportFormat else {
            throw VaultError.notBurnLockerExport
        }

        guard let saltData = Data(base64Encoded: exportedFile.salt) else {
            throw VaultError.corruptData
        }
        // Older export files predate the iterations field.
        let iterations = exportedFile.iterations != 0 ? exportedFile.iterations : Self.legacyPBKDF2Iterations
        let importKey = await Crypto.deriveKeyAsync(password: password, salt: saltData, iterations: iterations)

        let decrypted: VaultData = try Crypto.decryptJSON(
            key: importKey, ivBase64: exportedFile.iv, ciphertextBase64: exportedFile.ciphertext, as: VaultData.self
        )

        var existingIndexByKey: [String: Int] = [:]
        for (index, entry) in data!.entries.enumerated() {
            existingIndexByKey[Self.matchKey(entry.title, entry.username)] = index
        }

        var added = 0, updated = 0, skipped = 0

        for incoming in decrypted.entries {
            let title = incoming.title.isEmpty ? "(untitled)" : incoming.title
            let matchKey = Self.matchKey(title, incoming.username)

            if let existingIndex = existingIndexByKey[matchKey] {
                if incoming.updatedAt > data!.entries[existingIndex].updatedAt {
                    data!.entries[existingIndex].title = title
                    data!.entries[existingIndex].username = incoming.username
                    data!.entries[existingIndex].password = incoming.password
                    data!.entries[existingIndex].url = incoming.url
                    data!.entries[existingIndex].notes = incoming.notes
                    data!.entries[existingIndex].updatedAt = Self.nowMs()
                    updated += 1
                } else {
                    skipped += 1
                }
            } else {
                let fresh = Entry(
                    id: UUID().uuidString,
                    title: title, username: incoming.username, password: incoming.password,
                    url: incoming.url, notes: incoming.notes, updatedAt: Self.nowMs()
                )
                data!.entries.append(fresh)
                // So a later duplicate within the same file matches this
                // freshly-added entry, rather than being added again.
                existingIndexByKey[Self.matchKey(fresh.title, fresh.username)] = data!.entries.count - 1
                added += 1
            }
        }

        try await persist()
        return ImportResult(added: added, updated: updated, skipped: skipped)
    }

    /// Permanently deletes this vault's own data — the encrypted entries
    /// and whatever salt/iteration/duress config goes with them — and
    /// nothing else. On this platform that's `FileVaultStorage.remove()`
    /// deleting exactly one file; see that type for the guarantee this
    /// method rests on. Callers (the "Delete vault" button and the duress
    /// trigger) are responsible for also clearing any of their own
    /// in-memory session state afterward, the same cleanup already done on
    /// an ordinary `lock()`, this method only owns the persisted vault blob.
    func wipe() async throws {
        lock()
        try await storage.remove()
    }

    /// True if `candidatePassword` is this vault's duress password — the
    /// one that, typed at the unlock screen instead of the real master
    /// password, should trigger a silent wipe rather than an unlock
    /// attempt. Safe (and meant) to call while the vault is still locked,
    /// since that's exactly when it needs to run: before a normal
    /// `unlock()` is even attempted. Returns false if no duress password
    /// has been set up for this vault.
    func isDuressPassword(_ candidatePassword: String) async throws -> Bool {
        guard let blob = try await storage.get(), let duress = blob.duress else {
            return false
        }
        guard let saltData = Data(base64Encoded: duress.salt) else {
            return false
        }

        let candidateKey = await Crypto.deriveKeyAsync(password: candidatePassword, salt: saltData, iterations: duress.iterations)
        let candidateVerifier = Crypto.hashRawKey(candidateKey)
        return candidateVerifier == duress.verifier
    }

    /// Has a duress password been set up for this vault?
    func hasDuressPassword() async throws -> Bool {
        (try await storage.get())?.duress != nil
    }

    /// Sets (or replaces) this vault's duress password. Requires the REAL
    /// master password to be re-entered first — this changes a security
    /// setting, so it shouldn't be settable by anyone who merely finds the
    /// vault open and unlocked, the same reasoning as export re-verifying
    /// the password rather than trusting an already-unlocked session.
    ///
    /// Only a comparison "verifier" is stored for the duress password — a
    /// salted, PBKDF2-hardened hash of it (see `Crypto.hashRawKey`) — not
    /// the password itself, and the duress password is never used to
    /// encrypt anything. There's no decoy vault in this version (a real
    /// one would let an attacker see cover data on a duress unlock, at
    /// real added complexity); entering it here always means "wipe," not
    /// "show something else instead."
    func setDuressPassword(masterPassword: String, duressPassword: String) async throws {
        try assertUnlocked()
        guard duressPassword.count >= 8 else {
            throw VaultError.validation("Use a duress password of at least 8 characters.")
        }
        guard try await verifyMasterPassword(masterPassword) else {
            throw VaultError.wrongPassword
        }
        guard duressPassword != masterPassword else {
            throw VaultError.validation("The duress password must be different from your master password.")
        }

        let duressSalt = Crypto.generateSalt()
        let duressKey = await Crypto.deriveKeyAsync(password: duressPassword, salt: duressSalt, iterations: Crypto.defaultPBKDF2Iterations)
        let verifier = Crypto.hashRawKey(duressKey)

        try await persist(duressChange: .set(DuressConfig(
            salt: duressSalt.base64EncodedString(),
            iterations: Crypto.defaultPBKDF2Iterations,
            verifier: verifier
        )))
    }

    /// Turns off the duress password. Also requires the real master password.
    func removeDuressPassword(masterPassword: String) async throws {
        try assertUnlocked()
        guard try await verifyMasterPassword(masterPassword) else {
            throw VaultError.wrongPassword
        }
        try await persist(duressChange: .clear)
    }

    /// Re-encrypt the current in-memory data and write it to storage.
    /// `newSalt`/`newIterations` only need to be passed when they're
    /// changing (first creation, or the iteration-count upgrade in
    /// `unlock`); otherwise whatever's already on disk is carried forward
    /// unchanged — ordinary saves (adding/editing/deleting an entry) never
    /// touch either. `duressChange` follows the same "omit to keep" pattern
    /// as the JS/C# versions — see `setDuressPassword`/`removeDuressPassword`.
    private func persist(
        newSalt: Data? = nil,
        newIterations: Int? = nil,
        duressChange: DuressChange = .keep
    ) async throws {
        CrashReporter.breadcrumb("vault.persist begin")
        let existing = try await storage.get()

        let saltB64: String
        if let newSalt {
            saltB64 = newSalt.base64EncodedString()
        } else if let existing {
            saltB64 = existing.salt
        } else {
            throw VaultError.validation("Cannot persist without a salt when no existing vault blob exists.")
        }

        let iterations = newIterations ?? Self.effectiveIterations(existing?.iterations ?? 0)

        let duress: DuressConfig?
        switch duressChange {
        case .set(let config): duress = config
        case .clear: duress = nil
        case .keep: duress = existing?.duress
        }

        let (iv, ciphertext) = try Crypto.encryptJSON(key: key!, data: data!)

        let blob = VaultBlob(
            salt: saltB64,
            iterations: iterations,
            iv: iv,
            ciphertext: ciphertext,
            updatedAt: Self.nowMs(),
            duress: duress
        )

        try await storage.set(blob)
        CrashReporter.breadcrumb("vault.persist done")
    }

    private static func deriveKeyFromStoredSalt(blob: VaultBlob, password: String) async throws -> SymmetricKey {
        guard let saltData = Data(base64Encoded: blob.salt) else {
            throw VaultError.corruptData
        }
        let iterations = effectiveIterations(blob.iterations)
        return await Crypto.deriveKeyAsync(password: password, salt: saltData, iterations: iterations)
    }

    private static func effectiveIterations(_ stored: Int) -> Int {
        stored != 0 ? stored : legacyPBKDF2Iterations
    }

    /// Case-insensitive, trimmed title+username pairing used by
    /// `importEntries` to decide "is this the same login" across two
    /// otherwise-unrelated vaults. The NUL separator just keeps an ordinary
    /// title/username pair from colliding with the empty-string case (e.g.
    /// title "ab", username "" vs. title "a", username "b") — same scheme,
    /// same (practically irrelevant) edge case, as the JS/C# ports.
    private static func matchKey(_ title: String, _ username: String) -> String {
        let normalizedTitle = title.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        let normalizedUsername = username.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        return "\(normalizedTitle)\u{0}\(normalizedUsername)"
    }

    private static func nowMs() -> Int64 {
        Int64(Date().timeIntervalSince1970 * 1000)
    }
}
