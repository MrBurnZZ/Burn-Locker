// Views/VaultListView.swift
//
// The main "unlocked" screen. Direct equivalent of popup.js's
// renderEntryList() / the Windows port's VaultListView.
//
// One deliberate difference from the extension: there's no "Fill into this
// page" button here, and no "This site" badge — those both depend on
// knowing which browser tab/site you're looking at, which this app has no
// equivalent of. Instead, "User"/"Pass" copy to the system clipboard, the
// same compromise the Windows app's Phase 1 made before its later
// system-wide autofill — that's deliberately out of scope here for now.

import SwiftUI
import UIKit

struct VaultListView: View {
    @EnvironmentObject private var appModel: AppModel
    @State private var searchText = ""
    @State private var entries: [Entry] = []

    private var filteredEntries: [Entry] {
        let query = searchText.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        let matches = entries.filter {
            query.isEmpty
                || $0.title.lowercased().contains(query)
                || $0.username.lowercased().contains(query)
        }
        return matches.sorted { $0.title.localizedCaseInsensitiveCompare($1.title) == .orderedAscending }
    }

    var body: some View {
        List {
            if filteredEntries.isEmpty {
                Text(entries.isEmpty ? "No saved logins yet. Tap + to create your first one." : "No matches.")
                    .foregroundStyle(.secondary)
            }
            ForEach(filteredEntries) { entry in
                entryRow(entry)
            }
        }
        .searchable(text: $searchText)
        .navigationTitle("Burn Locker")
        .toolbar {
            ToolbarItem(placement: .navigationBarLeading) {
                Menu {
                    Button {
                        appModel.screen = .export
                    } label: {
                        Label("Export", systemImage: "square.and.arrow.up")
                    }
                    Button {
                        appModel.screen = .importVault
                    } label: {
                        Label("Import", systemImage: "square.and.arrow.down")
                    }
                    Button {
                        appModel.screen = .tools
                    } label: {
                        Label("Tools", systemImage: "wand.and.stars")
                    }
                    Button {
                        appModel.screen = .settings
                    } label: {
                        Label("Settings", systemImage: "gear")
                    }
                    Button {
                        Task { await appModel.lockNow() }
                    } label: {
                        Label("Lock Now", systemImage: "lock")
                    }
                } label: {
                    Image(systemName: "ellipsis.circle")
                }
            }
            ToolbarItem(placement: .navigationBarTrailing) {
                Button {
                    appModel.screen = .entryForm(nil)
                } label: {
                    Image(systemName: "plus")
                }
            }
        }
        .onAppear { refresh() }
    }

    private func refresh() {
        entries = (try? appModel.vault.getEntries()) ?? []
    }

    @ViewBuilder
    private func entryRow(_ entry: Entry) -> some View {
        HStack {
            // A separate Button (rather than a tap gesture on the row)
            // deliberately, so it doesn't fight the "User"/"Pass" buttons
            // sitting right next to it for the same tap — each has its own
            // independent hit area.
            Button {
                appModel.screen = .entryForm(entry)
            } label: {
                VStack(alignment: .leading) {
                    Text(entry.title).fontWeight(.semibold)
                    Text(entry.username.isEmpty ? "(no username)" : entry.username)
                        .font(.footnote)
                        .foregroundStyle(.secondary)
                }
            }
            .buttonStyle(.plain)

            Spacer()

            Button("User") { copy(entry.username, message: "Username copied") }
                .buttonStyle(.bordered)
                .controlSize(.small)
            Button("Pass") { copy(entry.password, message: "Password copied") }
                .buttonStyle(.bordered)
                .controlSize(.small)
        }
    }

    private func copy(_ text: String, message: String) {
        UIPasteboard.general.string = text
        appModel.showToast(message)
        appModel.resetIdleTimer()
    }
}
