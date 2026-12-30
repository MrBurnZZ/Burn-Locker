// Views/RootView.swift
//
// The view-tree equivalent of MainWindow.xaml.cs's Navigate()/ShowXxx()
// methods: one place that reads AppModel.screen and swaps in the matching
// full-screen view. Every individual screen view below takes no arguments
// beyond what it specifically needs (e.g. EntryFormView's `entry: Entry?`)
// and talks back to AppModel directly via @EnvironmentObject, rather than
// being handed a reference to a "window" the way the Windows UserControls
// are — SwiftUI's natural version of the same "screens don't know about
// each other" separation.

import SwiftUI

struct RootView: View {
    @EnvironmentObject private var appModel: AppModel
    @EnvironmentObject private var settings: AppSettings
    @State private var previousRunReport: String?

    var body: some View {
        ZStack {
            content
                .animation(.default, value: appModel.screen)

            if let toast = appModel.toastMessage {
                VStack {
                    Spacer()
                    Text(toast)
                        .padding(.horizontal, 16)
                        .padding(.vertical, 10)
                        .background(Color.black.opacity(0.85), in: Capsule())
                        .foregroundStyle(Color.white)
                        .padding(.bottom, 24)
                }
                .transition(.opacity)
                .animation(.default, value: appModel.toastMessage)
            }

            // Covers the vault list / entry contents the instant the app
            // stops being frontmost — see AppModel's file comment. This is
            // what keeps a password out of the screenshot iOS takes for
            // the app switcher, on top of the actual lock that follows a
            // moment later for a real backgrounding.
            if appModel.isObscured {
                Color(.systemBackground).ignoresSafeArea()
                Image(systemName: "lock.fill")
                    .font(.system(size: 40))
                    .foregroundStyle(.secondary)
            }
        }
        .onAppear {
            // Always consume the stored report so it can't pile up or show
            // later, but only SHOW it when Developer options is on (Settings
            // -> tap the version label 7 times).
            let report = CrashReporter.takePendingReport()
            if settings.developerMode {
                previousRunReport = report
            }
        }
        .sheet(isPresented: Binding(
            get: { previousRunReport != nil },
            set: { if !$0 { previousRunReport = nil } }
        )) {
            CrashReportView(report: previousRunReport ?? "")
        }
    }

    @ViewBuilder
    private var content: some View {
        switch appModel.screen {
        case .launching:
            ProgressView()
        case .createVault:
            CreateVaultView()
        case .unlock:
            UnlockView()
        case .vaultList:
            NavigationStack { VaultListView() }
        case .entryForm(let entry):
            NavigationStack { EntryFormView(entry: entry) }
        case .settings:
            NavigationStack { SettingsView() }
        case .tools:
            NavigationStack { ToolsView() }
        case .burnConfirm:
            NavigationStack { BurnConfirmView() }
        case .duressSetup:
            NavigationStack { DuressSetupView() }
        case .duressRemove:
            NavigationStack { DuressRemoveView() }
        case .export:
            NavigationStack { ExportView() }
        case .importVault:
            NavigationStack { ImportView() }
        }
    }
}
