// Views/DuressRemoveView.swift
//
// Direct equivalent of popup.js's "form-duress-remove" handler / the
// Windows port's DuressRemoveView.

import SwiftUI

struct DuressRemoveView: View {
    @EnvironmentObject private var appModel: AppModel

    @State private var password = ""
    @State private var errorMessage: String?
    @State private var isWorking = false

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("Remove duress password")
                    .font(.largeTitle.bold())
                Text("Turns off the duress password. Confirm with your real master password.")
                    .foregroundStyle(.secondary)

                PasswordField(label: "Master password", text: $password)

                if let errorMessage {
                    Text(errorMessage).foregroundStyle(.red).font(.footnote)
                }

                HStack {
                    Button("Remove Duress Password") {
                        Task { await remove() }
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

    private func remove() async {
        errorMessage = nil
        isWorking = true
        defer { isWorking = false }

        do {
            try await appModel.vault.removeDuressPassword(masterPassword: password)
            password = ""
            appModel.showToast("Duress password removed")
            appModel.screen = .settings
        } catch VaultError.wrongPassword {
            errorMessage = "Incorrect master password."
        } catch {
            errorMessage = "Something went wrong. Please try again."
        }
    }
}
