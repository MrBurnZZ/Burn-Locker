// Views/ExportView.swift
//
// Export uses the standard iOS share sheet (choose "Save to Files"). The
// system "save file" dialog (.fileExporter) failed to compile under Swift
// Playgrounds, so this is the version verified on a real iPad. The file
// handed to the sheet is already fully encrypted; the temporary copy is
// deleted when the sheet closes.
//
import SwiftUI
import UIKit

/// Wraps the system share sheet. The file handed to it is the already-
/// encrypted export JSON in a temporary file; it is deleted as soon as the
/// sheet closes.
struct ShareSheet: UIViewControllerRepresentable {
    let fileURL: URL
    let onFinish: (Bool) -> Void

    func makeUIViewController(context: Context) -> UIActivityViewController {
        let controller = UIActivityViewController(activityItems: [fileURL], applicationActivities: nil)
        controller.completionWithItemsHandler = { _, completed, _, _ in
            onFinish(completed)
        }
        return controller
    }

    func updateUIViewController(_ uiViewController: UIActivityViewController, context: Context) {}
}

struct ExportView: View {
    @EnvironmentObject private var appModel: AppModel

    @State private var password = ""
    @State private var errorMessage: String?
    @State private var isWorking = false
    @State private var shareURL: URL?
    @State private var isSharing = false

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Export entries")
                    .font(.largeTitle.bold())
                Text("Saves an encrypted copy of your entries to a .json file, protected by its own fresh encryption key — not the same key that protects the live vault. Choose \"Save to Files\" in the sheet that appears. This is how entries move to the browser extension, the webapp, or another Burn Locker install; there is no cloud sync anywhere in this project.")
                    .foregroundStyle(.secondary)

                PasswordField(label: "Master password", text: $password)

                if let errorMessage {
                    Text(errorMessage).foregroundStyle(.red).font(.footnote)
                }

                HStack {
                    Button("Export") {
                        Task { await prepareExport() }
                    }
                    .buttonStyle(.borderedProminent)
                    .disabled(isWorking)

                    Button("Cancel") { appModel.screen = .vaultList }
                        .buttonStyle(.bordered)
                }
            }
            .padding()
        }
        .sheet(isPresented: $isSharing) {
            if let shareURL {
                ShareSheet(fileURL: shareURL) { completed in
                    finishSharing(completed)
                }
            }
        }
    }

    @MainActor
    private func finishSharing(_ completed: Bool) {
        if let shareURL {
            try? FileManager.default.removeItem(at: shareURL)
        }
        shareURL = nil
        isSharing = false
        if completed {
            password = ""
            appModel.resetIdleTimer()
            appModel.showToast("Export saved")
            appModel.screen = .vaultList
        }
    }

    private func prepareExport() async {
        errorMessage = nil
        isWorking = true
        defer { isWorking = false }

        do {
            let exportFile = try await appModel.vault.exportEntries(masterPassword: password)
            let json = try JSONEncoder.burnLocker.encode(exportFile)

            let formatter = DateFormatter()
            formatter.dateFormat = "yyyy-MM-dd"
            let name = "burn-locker-export-" + formatter.string(from: Date()) + ".json"

            let url = FileManager.default.temporaryDirectory.appendingPathComponent(name)
            try json.write(to: url, options: .atomic)

            shareURL = url
            isSharing = true
        } catch VaultError.wrongPassword {
            errorMessage = "Incorrect master password."
        } catch {
            errorMessage = "Something went wrong. Please try again."
        }
    }
}
