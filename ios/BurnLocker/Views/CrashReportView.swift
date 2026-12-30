// Views/CrashReportView.swift
//
// Shows the "what happened last time" report from CrashReporter, once, at
// the next launch after the app died. Select-and-copy or tap Copy, then
// paste it wherever you're getting help debugging. It contains only fixed
// step names and technical crash details — never passwords or vault
// contents (see the rule on CrashReporter.breadcrumb).

import SwiftUI
import UIKit

struct CrashReportView: View {
    let report: String
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    Text("The app didn't close normally last time. This shows what it was doing when it stopped.")
                        .foregroundStyle(.secondary)
                    Text(report)
                        .font(.system(.footnote, design: .monospaced))
                        .textSelection(.enabled)
                }
                .padding()
            }
            .navigationTitle("Last run report")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Copy") { UIPasteboard.general.string = report }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Done") { dismiss() }
                }
            }
        }
    }
}
