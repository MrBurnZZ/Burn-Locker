// Core/FileVaultStorage.swift
//
// Swift port of ../../../windows/BurnLocker.Core/FileVaultStorage.cs — the
// real, disk-backed VaultStorage the app actually uses. One JSON file, one
// vault. Default location: Application Support/BurnLocker/vault.json (the
// iOS analog of the Windows app's %LOCALAPPDATA%\BurnLocker\vault.json —
// per-app, not shared, no reason to roam between devices given this
// project has no sync at all, by design).
//
// Two protections are applied that the Windows port has no equivalent for,
// because they're iOS-specific risks:
//   - Excluded from iCloud backup (`URLResourceValues.isExcludedFromBackup`).
//     Application Support is backed up to iCloud by default on iOS; the
//     vault file never should be, so it can't end up sitting encrypted-at-
//     rest-with-a-key-derived-from-your-password inside somebody's iCloud
//     backup, where it would outlive "delete vault" on the device and
//     outlive uninstalling the app. This is what makes "stays only on your
//     device" (see Legal/PrivacyPolicy.html) actually true on this
//     platform, the same way FileVaultStorage.RemoveAsync()'s single
//     File.Delete is what makes "Delete Vault is permanent" true on
//     Windows.
//   - `NSFileProtectionComplete` (`FileProtectionType.complete`). iOS's
//     strongest on-disk protection class: the file's own encryption key is
//     derived from the device passcode/biometry and is discarded from
//     memory while the device is locked, so the file is unreadable (even
//     to this app) whenever the device is locked — not just "until first
//     unlock after boot," which is the default for ordinary app data.
//
// This is also where the "wipe only ever touches the vault's own data,
// nothing else this app, this device, or any other app stores" guarantee
// actually lives, on this platform — remove() deletes exactly the one file
// this class owns and nothing else. If you're reviewing this file for that
// guarantee, that's the whole of it: no directory recursion, no glob, one
// FileManager.removeItem on one known path.

import Foundation

final class FileVaultStorage: VaultStorage {
    private let fileURL: URL

    init(fileURL: URL? = nil) {
        self.fileURL = fileURL ?? Self.defaultURL()
    }

    /// Application Support/BurnLocker/vault.json — see the file-level
    /// comment above. `.applicationSupportDirectory` is per-app and (unlike
    /// Documents) not user-visible in the Files app, which matches how
    /// this file is meant to be treated: an internal store the app owns,
    /// not a document the user manages directly — same role as
    /// %LOCALAPPDATA% on Windows.
    static func defaultURL() -> URL {
        let appSupport = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        return appSupport
            .appendingPathComponent("BurnLocker", isDirectory: true)
            .appendingPathComponent("vault.json", isDirectory: false)
    }

    func get() async throws -> VaultBlob? {
        guard FileManager.default.fileExists(atPath: fileURL.path) else {
            return nil
        }

        let data = try Data(contentsOf: fileURL)
        if data.isEmpty {
            return nil
        }

        return try JSONDecoder.burnLocker.decode(VaultBlob.self, from: data)
    }

    func set(_ blob: VaultBlob) async throws {
        CrashReporter.breadcrumb("storage.set: creating folder")
        let directory = fileURL.deletingLastPathComponent()
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        CrashReporter.breadcrumb("storage.set: excluding folder from backup")
        try excludeFromBackup(directory)

        let data = try JSONEncoder.burnLocker.encode(blob)

        // Write to a temp file then atomically swap it into place, so a
        // crash or termination mid-write can never leave a half-written,
        // corrupted vault file behind — the existing file (if any) is only
        // ever replaced by a complete, fully-flushed one. Same reasoning as
        // the Windows port's temp-file-then-File.Move; this has no
        // equivalent need in the JS version, since chrome.storage.local /
        // localStorage already handle this kind of atomicity themselves.
        let tempURL = fileURL.appendingPathExtension("tmp")
        CrashReporter.breadcrumb("storage.set: writing temp file")
        try data.write(to: tempURL, options: .atomic)
        CrashReporter.breadcrumb("storage.set: moving into place")
        if FileManager.default.fileExists(atPath: fileURL.path) {
            _ = try FileManager.default.replaceItemAt(fileURL, withItemAt: tempURL)
        } else {
            // First save: there's nothing to replace yet, so a plain move.
            // (replaceItemAt is meant for swapping over an EXISTING file.)
            try FileManager.default.moveItem(at: tempURL, to: fileURL)
        }

        CrashReporter.breadcrumb("storage.set: applying file protection")
        do {
            try applyCompleteProtection(fileURL)
        } catch {
            // Upgrading the file to NSFileProtectionComplete is
            // defense-in-depth on top of the encryption itself (the vault
            // contents are AES-GCM encrypted regardless). It's not silently
            // swallowed: Settings -> Developer options reports the protection
            // level the file ACTUALLY has (see `describeProtection`).
            CrashReporter.breadcrumb("storage.set: file protection NOT applied")
        }
        CrashReporter.breadcrumb("storage.set: done")
    }

    /// For Settings -> Developer options: what protection class the vault file on
    /// disk actually has right now, or why that can't be read. This is how
    /// you confirm the "unreadable while the device is locked" promise in
    /// this file's header is really in effect, not just attempted.
    static func describeProtection() -> String {
        let path = defaultURL().path
        guard FileManager.default.fileExists(atPath: path) else {
            return "no vault file yet"
        }
        do {
            let attributes = try FileManager.default.attributesOfItem(atPath: path)
            guard let value = attributes[.protectionKey] as? FileProtectionType else {
                return "not reported by this system"
            }
            return value == .complete ? "complete (strongest)" : value.rawValue
        } catch {
            return "could not be read: \(error.localizedDescription)"
        }
    }

    func remove() async throws {
        // The whole guarantee, in one line: delete exactly this file, and
        // only if it exists. Nothing recursive, nothing pattern-matched,
        // nothing that could reach outside this one path.
        if FileManager.default.fileExists(atPath: fileURL.path) {
            try FileManager.default.removeItem(at: fileURL)
        }
    }

    private func excludeFromBackup(_ url: URL) throws {
        var url = url
        var resourceValues = URLResourceValues()
        resourceValues.isExcludedFromBackup = true
        try url.setResourceValues(resourceValues)
    }

    private func applyCompleteProtection(_ url: URL) throws {
        try FileManager.default.setAttributes(
            [.protectionKey: FileProtectionType.complete],
            ofItemAtPath: url.path
        )
    }
}
