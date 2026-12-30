// Core/VaultStorage.swift
//
// Swift port of ../../../windows/BurnLocker.Core/IVaultStorage.cs.
// Vault.swift is written against this protocol, not against a concrete
// file-backed type, for the same reason the Windows port keeps the two
// separate: a plain in-memory fake can stand in for storage (e.g. in a unit
// test), without Vault's actual logic — PBKDF2, AES-GCM, iteration
// upgrades, duress handling, import/export — ever needing to change.
//
// The real, on-disk implementation is Core/FileVaultStorage.swift: one JSON
// file under Application Support, explicitly excluded from iCloud backup
// and protected with NSFileProtectionComplete, matching this project's
// "stays only on your device" privacy promise (see Legal/PrivacyPolicy.html).

import Foundation

protocol VaultStorage {
    /// The stored vault blob, or `nil` if no vault has been created yet.
    func get() async throws -> VaultBlob?

    /// Overwrite the stored vault blob.
    func set(_ blob: VaultBlob) async throws

    /// Permanently remove the stored vault blob. This is the operation
    /// `Vault.wipe()` calls — see FileVaultStorage for why it's scoped to
    /// exactly one file and nothing else.
    func remove() async throws
}
