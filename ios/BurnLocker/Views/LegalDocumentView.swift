// Views/LegalDocumentView.swift
//
// Displays one of the Terms of Service / Privacy Policy pages (see
// Views/LegalDocuments.swift, generated from Legal/*.html — the same
// content as the Windows app's). These are the same self-contained HTML
// documents the Windows app embeds as resources and the extension/webapp
// open as a second tab. Here the HTML text is handed straight to a local
// `WKWebView` with `loadHTMLString`: no network request, no file lookup,
// and nothing ever leaves the device to show this screen.

import SwiftUI
import WebKit

struct LegalDocumentView: View {
    let html: String
    let title: String

    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            LegalWebView(html: html)
                .navigationTitle(title)
                .navigationBarTitleDisplayMode(.inline)
                .toolbar {
                    ToolbarItem(placement: .confirmationAction) {
                        Button("Done") { dismiss() }
                    }
                }
        }
    }
}

private struct LegalWebView: UIViewRepresentable {
    let html: String

    func makeUIView(context: Context) -> WKWebView {
        let webView = WKWebView()
        // baseURL nil: the page references nothing external, and leaving
        // it unset means it can't resolve any relative request either.
        webView.loadHTMLString(html, baseURL: nil)
        return webView
    }

    func updateUIView(_ webView: WKWebView, context: Context) {}
}
