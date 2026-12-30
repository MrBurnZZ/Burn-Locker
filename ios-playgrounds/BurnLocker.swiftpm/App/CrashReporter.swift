// App/CrashReporter.swift
//
// A tiny self-diagnosis tool, added because testing in Swift Playgrounds
// gives you no console and no crash log: when the app dies, nothing tells
// you why. This records two things and shows them on the NEXT launch:
//
//   1. "Breadcrumbs" — a short rolling list of what the app was doing
//      (screen changes, "key derivation started/finished", "writing vault
//      file"…). Only fixed step names, never any password, entry, or other
//      vault content — see the rule at `breadcrumb(_:)`.
//   2. If the app dies from a crash the app itself can see (a Swift runtime
//      trap like a failed precondition or force-unwrap, or an uncaught
//      Objective-C exception), the signal/exception plus the top of the
//      call stack.
//
// If the app is instead killed from outside (so none of this code gets to
// run), the next launch notices that the previous run never marked a clean
// exit and shows the breadcrumbs anyway — the last step listed is where it
// stopped.
//
// Nothing here leaves the device. The report is shown in a sheet with a
// Copy button so you can paste it back to whoever is debugging; it is only
// stored in this app's own UserDefaults and is deleted the moment it's shown.

import Foundation

enum CrashReporter {
    private static let crumbsKey = "br.diag.breadcrumbs"
    private static let crashKey = "br.diag.pendingReport"
    private static let runningKey = "br.diag.running"
    private static let maxCrumbs = 60

    /// Call as early as possible at launch.
    static func install() {
        let defaults = UserDefaults.standard

        // If the previous run never marked a clean exit and no crash handler
        // got to write a report, build one from the breadcrumbs.
        if defaults.string(forKey: crashKey) == nil,
           defaults.bool(forKey: runningKey),
           let crumbs = defaults.stringArray(forKey: crumbsKey), !crumbs.isEmpty {
            defaults.set(
                "The previous run ended without a clean exit. It may have crashed, been stopped from outside the app, or been closed while open.\n\nLast steps:\n"
                    + crumbs.suffix(25).joined(separator: "\n"),
                forKey: crashKey
            )
        }
        defaults.removeObject(forKey: crumbsKey)
        defaults.set(true, forKey: runningKey)

        NSSetUncaughtExceptionHandler { exception in
            CrashReporter.recordCrash(
                "Uncaught exception: \(exception.name.rawValue)\nReason: \(exception.reason ?? "none")\n\n"
                    + exception.callStackSymbols.prefix(20).joined(separator: "\n")
            )
        }

        for sig in [SIGABRT, SIGILL, SIGTRAP, SIGSEGV, SIGBUS, SIGFPE] {
            signal(sig) { number in
                CrashReporter.recordCrash(
                    "Crash signal \(number) (4=illegal instruction, 5=trap — a Swift runtime check failing, 6=abort, 10/11=bad memory access)\n\n"
                        + Thread.callStackSymbols.prefix(25).joined(separator: "\n")
                )
                // Hand the signal back to the system so the app still ends
                // the normal way afterward.
                signal(number, SIG_DFL)
                raise(number)
            }
        }

        breadcrumb("launch")
    }

    /// Records one step. RULE: only ever pass fixed descriptive text here —
    /// never a password, username, entry title, key, or anything else from
    /// the vault. These are saved to disk in plain text and shown on screen.
    static func breadcrumb(_ text: String) {
        let defaults = UserDefaults.standard
        var crumbs = defaults.stringArray(forKey: crumbsKey) ?? []
        let line = "\(timestamp()) \(text)"
        crumbs.append(line)
        // Also to the console, unbuffered (stderr), so Swift Playgrounds'
        // console shows each step live even if the app dies a moment later.
        FileHandle.standardError.write(Data(("[BurnLocker] " + line + "\n").utf8))
        if crumbs.count > maxCrumbs {
            crumbs.removeFirst(crumbs.count - maxCrumbs)
        }
        defaults.set(crumbs, forKey: crumbsKey)
        defaults.synchronize()
    }

    /// Call when the app goes to the background normally, so the next
    /// launch doesn't mistake an ordinary exit for a crash.
    static func markCleanExit() {
        UserDefaults.standard.set(false, forKey: runningKey)
        UserDefaults.standard.synchronize()
    }

    /// Call when the app comes back to the foreground.
    static func markRunning() {
        UserDefaults.standard.set(true, forKey: runningKey)
    }

    /// Returns the report from the previous run, if there is one, and
    /// deletes it so it's only ever shown once.
    static func takePendingReport() -> String? {
        let defaults = UserDefaults.standard
        guard let report = defaults.string(forKey: crashKey) else { return nil }
        defaults.removeObject(forKey: crashKey)
        defaults.synchronize()
        return report
    }

    fileprivate static func recordCrash(_ text: String) {
        let defaults = UserDefaults.standard
        let crumbs = defaults.stringArray(forKey: crumbsKey) ?? []
        let report = "Time of crash: \(timestamp())\n\nLast steps before it:\n"
            + crumbs.suffix(25).joined(separator: "\n")
            + "\n\n" + text
        defaults.set(report, forKey: crashKey)
        defaults.synchronize()
    }

    private static func timestamp() -> String {
        let formatter = DateFormatter()
        formatter.dateFormat = "HH:mm:ss.SSS"
        return formatter.string(from: Date())
    }
}
