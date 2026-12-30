// Views/DuressSetupView.swift
//
// Direct equivalent of popup.js's "form-duress-setup" handler / the
// Windows port's DuressSetupView.

import SwiftUI

struct DuressSetupView: View {
    @EnvironmentObject private var appModel: AppModel

    @State private var masterPassword = ""
    @State private var duressPassword = ""
    @State private var confirmPassword = ""
    @State private var errorMessage: String?
    @State private var isWorking = false

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Set up duress password")
                    .font(.largeTitle.bold())
                Text("Entering this password at the unlock screen instead of your real master password silently deletes the vault, then shows the normal \"no vault yet\" screen — no warning, no confirmation. Use it only if you understand that means permanent, unrecoverable deletion.")
                    .foregroundStyle(.secondary)

                PasswordField(label: "Current master password", text: $masterPassword)
                PasswordField(label: "New duress password", text: $duressPassword)
                PasswordField(label: "Confirm duress password", text: $confirmPassword)

                if let errorMessage {
                    Text(errorMessage).foregroundStyle(.red).font(.footnote)
                }

                HStack {
                    Button("Set Duress Password") {
                        Task { await setDuress() }
                    }
                    .buttonStyle(.borderedProminent)
                    .disabled(isWorking)

                    Button("Cancel") { appModel.screen = .settings }
                        .buttonStyle(.bordered)
                }
            }
            .padding()
        }
    }

    private func setDuress() async {
        errorMessage = nil

        guard duressPassword == confirmPassword else {
            errorMessage = "Duress passwords don't match."
            return
        }

        isWorking = true
        defer { isWorking = false }

        do {
            try await appModel.vault.setDuressPassword(masterPassword: masterPassword, duressPassword: duressPassword)
            masterPassword = ""
            duressPassword = ""
            confirmPassword = ""
            appModel.showToast("Duress password set")
            appModel.screen = .settings
        } catch VaultError.wrongPassword {
            errorMessage = "Incorrect master password."
        } catch VaultError.validation(let message) {
            errorMessage = message
        } catch {
            errorMessage = "Something went wrong. Please try again."
        }
    }
}
