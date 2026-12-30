// Core/Models.swift
//
// Swift port of ../../../windows/BurnLocker.Core/Models.cs. Plain Codable
// data shapes shared by Vault.swift — same field names as the JS/C# wire
// format (camelCase), same meaning, just typed. Swift's own naming
// convention already matches the JSON exactly (see Crypto.swift's
// JSONEncoder/JSONDecoder extensions), so none of these need a CodingKeys
// remapping the way the C# port needs JsonNamingPolicy.CamelCase.
//
// VaultError (the equivalent of C#'s WrongPasswordException and friends)
// lives in Crypto.swift, not here — it's thrown from both Crypto.swift and
// Vault.swift, and Crypto.swift is where it was first needed, so it stayed
// there rather than splitting error cases across two files.

import Foundation

/// One saved login. Same shape as an entry in the JS/C# vaults.
struct Entry: Codable, Identifiable, Equatable {
    var id: String
    var title: String
    var username: String
    var password: String
    var url: String
    var notes: String

    /// Unix milliseconds — matches JS's `Date.now()` / C#'s
    /// `DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()`, used for import's
    /// "which is newer" comparison.
    var updatedAt: Int64
}

/// The decrypted vault contents — what's actually encrypted/decrypted as
/// one JSON blob.
struct VaultData: Codable {
    var entries: [Entry] = []
}

/// The duress password's stored verifier config. Only a salted PBKDF2 hash
/// of the duress password is kept (see `Crypto.hashRawKey`) — never the
/// password itself, and it's never used to encrypt anything.
struct DuressConfig: Codable {
    var salt: String
    var iterations: Int
    var verifier: String
}

/// The encrypted, on-disk envelope for the whole vault — one JSON object,
/// one file. Direct equivalent of the JS version's single `vaultBlob` entry
/// in chrome.storage.local / localStorage, just written to a real file
/// instead (see FileVaultStorage, Core/FileVaultStorage.swift).
///
/// Decoding is written by hand instead of left to Codable's synthesis for
/// one reason: `iterations` didn't exist in vault blobs written before
/// this project started storing iteration counts per-vault. The JS version
/// reads a missing field as `undefined` and C#'s `JsonSerializer` just
/// leaves an absent int field at its type's default (0) — Swift's
/// `JSONDecoder` has no such leniency and would throw "key not found" on
/// exactly the old files `Vault.swift`'s legacy-iteration fallback exists
/// to keep supporting. Decoding it as "0 if absent" and letting that
/// existing fallback (`Vault.effectiveIterations`) take it from there
/// matches the other two ports' behavior for the same files.
struct VaultBlob: Codable {
    var salt: String
    var iterations: Int
    var iv: String
    var ciphertext: String
    var updatedAt: Int64
    var duress: DuressConfig?

    init(salt: String, iterations: Int, iv: String, ciphertext: String, updatedAt: Int64, duress: DuressConfig? = nil) {
        self.salt = salt
        self.iterations = iterations
        self.iv = iv
        self.ciphertext = ciphertext
        self.updatedAt = updatedAt
        self.duress = duress
    }

    init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        salt = try container.decode(String.self, forKey: .salt)
        iterations = try container.decodeIfPresent(Int.self, forKey: .iterations) ?? 0
        iv = try container.decode(String.self, forKey: .iv)
        ciphertext = try container.decode(String.self, forKey: .ciphertext)
        updatedAt = try container.decode(Int64.self, forKey: .updatedAt)
        duress = try container.decodeIfPresent(DuressConfig.self, forKey: .duress)
    }
}

/// A portable, encrypted export file — what Export/Import move between
/// platforms. The literal "burn-locker-export" format tag is shared
/// verbatim with the JS/C# versions' export/import: it's what lets a file
/// exported from the extension, webapp, or Windows app be imported here,
/// and the reverse. Never rename this string again.
///
/// Same hand-written decode, same reason, as `VaultBlob` above: older
/// export files predate the `iterations` field, and `Vault.importEntries`
/// already has a legacy-iteration fallback that only works if a missing
/// field decodes to 0 rather than throwing.
struct ExportFile: Codable {
    var format: String
    var version: Int
    var salt: String
    var iterations: Int
    var iv: String
    var ciphertext: String
    var exportedAt: Int64

    init(format: String = "burn-locker-export", version: Int = 1, salt: String, iterations: Int, iv: String, ciphertext: String, exportedAt: Int64) {
        self.format = format
        self.version = version
        self.salt = salt
        self.iterations = iterations
        self.iv = iv
        self.ciphertext = ciphertext
        self.exportedAt = exportedAt
    }

    init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        format = try container.decode(String.self, forKey: .format)
        version = try container.decode(Int.self, forKey: .version)
        salt = try container.decode(String.self, forKey: .salt)
        iterations = try container.decodeIfPresent(Int.self, forKey: .iterations) ?? 0
        iv = try container.decode(String.self, forKey: .iv)
        ciphertext = try container.decode(String.self, forKey: .ciphertext)
        exportedAt = try container.decode(Int64.self, forKey: .exportedAt)
    }
}

/// Counts returned by `Vault.importEntries` — added / updated / left alone.
struct ImportResult {
    let added: Int
    let updated: Int
    let skipped: Int
}
