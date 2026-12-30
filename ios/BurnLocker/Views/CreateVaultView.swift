// Views/CreateVaultView.swift
//
// First-run screen: pick a master password and create an empty vault.
// Direct equivalent of popup.js's "form-create" handler / the Windows
// port's CreateVaultView.

import SwiftUI

struct CreateVaultView: View {
    @EnvironmentObject private var appModel: AppModel

    @State private var password = ""
    @State private var confirmPassword = ""
    @State private var errorMessage: String?
    @State private var isWorking = false

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Create your vault")
                    .font(.largeTitle.bold())
                Text("Choose a master password. It never leaves this device and isn't stored anywhere — if you lose it, there is no way to recover your saved logins.")
                    .foregroundStyle(.secondary)

                PasswordField(label: "Master password", text: $password)
                PasswordField(label: "Confirm master password", text: $confirmPassword)

                if let errorMessage {
                    Text(errorMessage).foregroundStyle(.red).font(.footnote)
                }

                Button {
                    Task { await create() }
                } label: {
                    HStack {
                        Spacer()
                        if isWorking {
                            ProgressView()
                        } else {
                            Text("Create Vault")
                        }
                        Spacer()
                    }
                }
                .buttonStyle(.borderedProminent)
                .disabled(isWorking)
            }
            .padding()
        }
    }

    private func create() async {
        errorMessage = nil

        guard password == confirmPassword else {
            errorMessage = "Passwords don't match."
            return
        }
        guard password.count >= 8 else {
            errorMessage = "Use at least 8 characters — longer is better."
            return
        }

        isWorking = true
        defer { isWorking = false }

        do {
            try await appModel.vault.create(masterPassword: password)
            password = ""
            confirmPassword = ""
            appModel.resetIdleTimer()
            appModel.screen = .vaultList
        } catch {
            errorMessage = "Something went wrong. Please try again."
        }
    }
}
