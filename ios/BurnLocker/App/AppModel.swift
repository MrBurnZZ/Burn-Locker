// App/AppModel.swift
//
// The app's navigation + session "controller" — the SwiftUI analog of the
// Windows app's MainWindow.xaml.cs (which screen is showing) combined with
// its SessionController.cs (is the vault still allowed to stay open). One
// observable root object is the natural SwiftUI home for both, rather than
// two classes wired together by hand the way the WPF app needs.
//
// Mobile-specific decision, deliberately different from the two desktop
// ports: there is no "stay unlocked while minimized, resume on reopen"
// key cache here. The vault locks the instant the app leaves the
// foreground (see `handleScenePhaseChange` below) — a phone gets
// backgrounded far more often and far less predictably than a desktop
// window gets minimized (a phone call, Control Center, switching away to
// scan a 2FA code), and the expectation for an app like this is the same
// as a banking app: leaving it shows a locked screen, full stop, no grace
// period. The 15-minute idle timeout the extension and Windows app use
// while a session stays open is still kept here too, for the case where
// the app is left foregrounded but untouched.

import Foundation
import SwiftUI

enum Screen: Equatable {
    case launching
    case createVault
    case unlock
    case vaultList
    case entryForm(Entry?)
    case settings
    case tools
    case burnConfirm
    case duressSetup
    case duressRemove
    case export
    case importVault

    /// Fixed names only — safe to write into the crash breadcrumbs. (Don't
    /// use `String(describing:)` here: `.entryForm` carries a whole Entry,
    /// which includes its password.)
    var debugName: String {
        switch self {
        case .launching: return "launching"
        case .createVault: return "createVault"
        case .unlock: return "unlock"
        case .vaultList: return "vaultList"
        case .entryForm: return "entryForm"
        case .settings: return "settings"
        case .tools: return "tools"
        case .burnConfirm: return "burnConfirm"
        case .duressSetup: return "duressSetup"
        case .duressRemove: return "duressRemove"
        case .export: return "export"
        case .importVault: return "importVault"
        }
    }
}

@MainActor
final class AppModel: ObservableObject {
    // Matches the extension's IDLE_TIMEOUT_MINUTES / the Windows port's
    // SessionController.IdleTimeoutMinutes exactly.
    private static let idleTimeoutSeconds: TimeInterval = 15 * 60

    let vault: Vault

    @Published var screen: Screen = .launching {
        didSet { CrashReporter.breadcrumb("screen -> \(screen.debugName)") }
    }
    @Published var toastMessage: String?

    /// True while the app isn't frontmost (including the brief moment the
    /// app switcher is capturing a snapshot) — drives a cover screen so a
    /// password never ends up visible in that snapshot or during a
    /// Control Center / notification-center swipe. Distinct from an actual
    /// lock: a lock also drops the in-memory key and decrypted entries;
    /// this is purely a visual cover that clears the moment the app is
    /// active again.
    @Published var isObscured = false

    private var idleTimerTask: Task<Void, Never>?
    private var toastTask: Task<Void, Never>?

    init(vault: Vault) {
        self.vault = vault
    }

    /// Call once at launch, and again after any lock/wipe, to land on
    /// whichever of Create/Unlock makes sense — the direct equivalent of
    /// MainWindow's ShowUnlockOrCreate().
    func start() async {
        CrashReporter.breadcrumb("start: checking whether a vault exists")
        let exists = (try? await vault.exists()) ?? false
        CrashReporter.breadcrumb("start: vault exists = \(exists)")
        screen = exists ? .unlock : .createVault
    }

    func showToast(_ message: String) {
        toastMessage = message
        toastTask?.cancel()
        toastTask = Task {
            try? await Task.sleep(nanoseconds: 2_500_000_000)
            if !Task.isCancelled {
                self.toastMessage = nil
            }
        }
    }

    /// Call after a successful create/unlock, and on any meaningful action
    /// (add/edit/delete, copy, export/import) to push the idle timeout
    /// back out — same intent as SessionController.ResetIdleTimer.
    func resetIdleTimer() {
        idleTimerTask?.cancel()
        idleTimerTask = Task {
            try? await Task.sleep(nanoseconds: UInt64(Self.idleTimeoutSeconds * 1_000_000_000))
            if !Task.isCancelled {
                await self.lockDueToIdle()
            }
        }
    }

    private func stopIdleTimer() {
        idleTimerTask?.cancel()
        idleTimerTask = nil
    }

    private func lockDueToIdle() async {
        stopIdleTimer()
        vault.lock()
        await start()
    }

    /// The ordinary "Lock Now" action — immediate, not waiting on the idle
    /// timer.
    func lockNow() async {
        stopIdleTimer()
        vault.lock()
        await start()
    }

    /// Wired to BurnLockerApp's `.onChange(of: scenePhase)`. See this
    /// file's top comment for why backgrounding locks immediately here,
    /// unlike the desktop ports' "stay unlocked while minimized."
    func handleScenePhaseChange(_ phase: ScenePhase) {
        CrashReporter.breadcrumb("scene phase: \(phase)")
        switch phase {
        case .active:
            isObscured = false
            CrashReporter.markRunning()
        case .inactive:
            isObscured = true
        case .background:
            isObscured = true
            CrashReporter.markCleanExit()
            if vault.unlocked {
                Task { await self.lockNow() }
            }
        @unknown default:
            break
        }
    }
}
