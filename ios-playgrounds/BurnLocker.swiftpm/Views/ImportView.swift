// Views/ImportView.swift
//
// Direct equivalent of popup.js's "form-import" handler / the Windows
// port's ImportView, except the file comes from iOS's own document picker
// (`.fileImporter`) instead of an OpenFileDialog or `<input type=file>`.

import SwiftUI
import UniformTypeIdentifiers

struct ImportView: View {
    @EnvironmentObject private var appModel: AppModel

    @State private var password = ""
    @State private var errorMessage: String?
    @State private var isWorking = false
    @State private var isImporterPresented = false
    @State private var selectedFileName: String?
    @State private var selectedFileURL: URL?

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Import entries")
                    .font(.largeTitle.bold())
                Text("Merges entries from an export file (from Burn Locker, the browser extension, or the webapp) into this vault. Matching is by title + username: a match with a newer timestamp updates the existing entry, anything else is added as new.")
                    .foregroundStyle(.secondary)

                HStack {
                    Button("Choose File...") { isImporterPresented = true }
                        .buttonStyle(.bordered)
                    Text(selectedFileName ?? "No file chosen")
                        .foregroundStyle(.secondary)
                }

                PasswordField(label: "Password for that export file", text: $password)

                if let errorMessage {
                    Text(errorMessage).foregroundStyle(.red).font(.footnote)
                }

                HStack {
                    Button("Import") {
                        Task { await performImport() }
                    }
                    .buttonStyle(.borderedProminent)
                    .disabled(isWorking)

                    Button("Cancel") { appModel.screen = .vaultList }
                        .buttonStyle(.bordered)
                }
            }
            .padding()
        }
        .fileImporter(isPresented: $isImporterPresented, allowedContentTypes: [.json]) { result in
            if case .success(let url) = result {
                selectedFileURL = url
                selectedFileName = url.lastPathComponent
            }
        }
    }

    private func performImport() async {
        errorMessage = nil

        guard let selectedFileURL else {
            errorMessage = "Choose an export file first."
            return
        }

        isWorking = true
        defer { isWorking = false }

        // The document picker hands back a security-scoped URL — reading
        // it outside start/stopAccessingSecurityScopedResource can fail
        // once the picker's own grant expires.
        let didStartAccessing = selectedFileURL.startAccessingSecurityScopedResource()
        defer {
            if didStartAccessing {
                selectedFileURL.stopAccessingSecurityScopedResource()
            }
        }

        do {
            let data = try Data(contentsOf: selectedFileURL)
            let exported = try JSONDecoder.burnLocker.decode(ExportFile.self, from: data)
            let result = try await appModel.vault.importEntries(exported, password: password)
            password = ""
            appModel.resetIdleTimer()
            appModel.showToast(summarize(result))
            appModel.screen = .vaultList
        } catch VaultError.wrongPassword {
            errorMessage = "Incorrect password for that export file."
        } catch VaultError.notBurnLockerExport {
            errorMessage = "That file doesn't look like a valid export."
        } catch is DecodingError {
            errorMessage = "That file doesn't look like a valid export."
        } catch {
            errorMessage = "Something went wrong. Please try again."
        }
    }

    /// Turns { added, updated, skipped } into one readable line — same
    /// phrasing as popup.js's summarizeImport() / the Windows port's
    /// SummarizeImport().
    private func summarize(_ result: ImportResult) -> String {
        var parts: [String] = []
        if result.added > 0 { parts.append("\(result.added) added") }
        if result.updated > 0 { parts.append("\(result.updated) updated") }
        if result.skipped > 0 { parts.append("\(result.skipped) already up to date") }
        return parts.isEmpty ? "Nothing new to import" : parts.joined(separator: ", ")
    }
}
