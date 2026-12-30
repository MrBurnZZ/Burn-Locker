// Views/BurnConfirmView.swift
//
// Delete-vault confirmation. Direct equivalent of popup.js's
// "form-burn-confirm" handler / the Windows port's BurnConfirmView:
// re-verifies the master password (never trusts that this screen being
// open at all means the action is authorized) before calling Vault.wipe().

import SwiftUI

struct BurnConfirmView: View {
    @EnvironmentObject private var appModel: AppModel

    @State private var password = ""
    @State private var errorMessage: String?
    @State private var isWorking = false

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Delete vault")
                    .font(.largeTitle.bold())
                Text("This permanently deletes every saved login on this device. There is no undo. Enter your master password to confirm.")
                    .foregroundStyle(.secondary)

                PasswordField(label: "Master password", text: $password)

                if let errorMessage {
                    Text(errorMessage).foregroundStyle(.red).font(.footnote)
                }

                HStack {
                    Button("Delete Vault", role: .destructive) {
                        Task { await confirm() }
                    }
                    .buttonStyle(.borderedProminent)
                    .tint(.red)
                    .disabled(isWorking)

                    Button("Cancel") { appModel.screen = .settings }
                        .buttonStyle(.bordered)
                }
            }
            .padding()
        }
    }

    private func confirm() async {
        errorMessage = nil
        isWorking = true
        defer { isWorking = false }

        do {
            guard try await appModel.vault.verifyMasterPassword(password) else {
                errorMessage = "Incorrect master password."
                return
            }
            try await appModel.vault.wipe()
            password = ""
            // Same screen a brand new install shows.
            await appModel.start()
        } catch {
            errorMessage = "Something went wrong. Please try again."
        }
    }
}
