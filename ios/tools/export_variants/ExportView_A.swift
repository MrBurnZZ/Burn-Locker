// Views/ExportView.swift  (variant A: system "save file" sheet)
import SwiftUI
import UniformTypeIdentifiers

struct ExportDocument: FileDocument {
    static var readableContentTypes: [UTType] { [UTType.json] }

    var data: Data

    init(data: Data) {
        self.data = data
    }

    init(configuration: FileDocumentReadConfiguration) throws {
        self.data = configuration.file.regularFileContents ?? Data()
    }

    func fileWrapper(configuration: FileDocumentWriteConfiguration) throws -> FileWrapper {
        return FileWrapper(regularFileContents: data)
    }
}

struct ExportView: View {
    @EnvironmentObject private var appModel: AppModel

    @State private var password = ""
    @State private var errorMessage: String?
    @State private var isWorking = false
    @State private var exportDocument: ExportDocument?
    @State private var isExporterPresented = false
    @State private var defaultFileName = "burn-locker-export.json"

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Export vault")
                    .font(.largeTitle.bold())
                Text("Saves an encrypted copy of your entries to a .json file, protected by its own fresh encryption key — not the same key that protects the live vault. This is how entries move to the browser extension, the webapp, or another Burn Locker install; there is no cloud sync anywhere in this project.")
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
        .fileExporter(
            isPresented: $isExporterPresented,
            document: exportDocument,
            contentType: UTType.json,
            defaultFilename: defaultFileName,
            onCompletion: { result in
                Task { @MainActor in
                    handleExporterResult(result)
                }
            }
        )
    }

    @MainActor
    private func handleExporterResult(_ result: Result<URL, Error>) {
        switch result {
        case .success:
            password = ""
            appModel.resetIdleTimer()
            appModel.showToast("Export saved")
            appModel.screen = .vaultList
        case .failure:
            // Cancelling the save sheet also lands here; not worth an error.
            break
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
            defaultFileName = "burn-locker-export-" + formatter.string(from: Date()) + ".json"

            exportDocument = ExportDocument(data: json)
            isExporterPresented = true
        } catch VaultError.wrongPassword {
            errorMessage = "Incorrect master password."
        } catch {
            errorMessage = "Something went wrong. Please try again."
        }
    }
}
