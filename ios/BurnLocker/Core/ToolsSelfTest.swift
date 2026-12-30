// Core/ToolsSelfTest.swift
//
// Checks for the Tools feature, run as part of the self-test in
// Settings → Developer options (see CryptoSelfTest.runBlocking).
//
//   1. Wordlists — the EFF list and the name / common-password lists have the
//      expected sizes and ends, so none was truncated when pasted in.
//   2. Strength estimator — every case in ToolsVectors (produced by running the
//      real JavaScript) gets the same score, the same tips, and bits within 0.001.
//   3. Generators — right length, only allowed characters, every enabled
//      character type present, and the passphrase / username shapes come out as asked.

import Foundation

enum ToolsSelfTest {
    static func run(_ record: (String, Bool, String) -> Void) {
        // 1. Wordlists
        let countsOK = Wordlists.effWords.count == ToolsVectors.effCount
            && Wordlists.adjectives.count == ToolsVectors.adjectiveCount
            && Wordlists.nouns.count == ToolsVectors.nounCount
            && Wordlists.commonPasswords.count == ToolsVectors.commonCount
            && Wordlists.effWords.first == ToolsVectors.effFirst
            && Wordlists.effWords.last == ToolsVectors.effLast
        record("Tools wordlists intact", countsOK,
               countsOK ? "" : "eff \(Wordlists.effWords.count), adjectives \(Wordlists.adjectives.count), nouns \(Wordlists.nouns.count), common \(Wordlists.commonPasswords.count)")

        // 2. Strength estimator vs the JavaScript results
        var failures: [String] = []
        for c in ToolsVectors.strength {
            let r = Tools.estimateStrength(c.password)
            let bitsOK = abs(r.bits - c.bits) <= 0.001
            if r.score != c.score || r.tips != c.tips || !bitsOK {
                failures.append("\"\(c.password)\": got \(r.score)/\(Int((r.bits * 1000).rounded()))e-3, want \(c.score)/\(Int((c.bits * 1000).rounded()))e-3")
            }
        }
        record("Strength estimates match the JS version (\(ToolsVectors.strength.count) cases)", failures.isEmpty,
               failures.isEmpty ? "" : failures.prefix(3).joined(separator: "; "))

        // 3. Generators
        var all = PasswordOptions()
        all.length = 64
        let p = Tools.generatePassword(all)
        let pwOK = p.count == 64
            && p.contains(where: { $0.isUppercase })
            && p.contains(where: { $0.isLowercase })
            && p.contains(where: { $0.isNumber })
            && p.contains(where: { "!@#$%^&*()-_=+[]{}".contains($0) })
            && !p.contains(where: { "Il1O0".contains($0) })
        record("Password generator (all types, no look-alikes)", pwOK)

        all.maxSymbols = 2
        let limited = Tools.generatePassword(all)
        let symbolCount = limited.filter { "!@#$%^&*()-_=+[]{}".contains($0) }.count
        record("Password generator (at most 2 symbols)", limited.count == 64 && symbolCount >= 1 && symbolCount <= 2)

        var digitsOnly = PasswordOptions()
        digitsOnly.length = 12
        digitsOnly.uppercase = false
        digitsOnly.lowercase = false
        digitsOnly.symbols = false
        let d = Tools.generatePassword(digitsOnly)
        record("Password generator (digits only)", d.count == 12 && d.allSatisfy { $0.isNumber })

        var phrase = PassphraseOptions()
        phrase.words = 6
        phrase.separator = "-"
        phrase.capitalize = true
        let pp = Tools.generatePassphrase(phrase)
        let pieces = pp.text.split(separator: "-")
        let phraseOK = pieces.count == 6
            && pieces.allSatisfy { $0.first?.isUppercase == true }
            && abs(pp.bits - 6 * log2(Double(Wordlists.effWords.count))) < 0.0001
        record("Passphrase generator (6 words, capitalized, hyphens)", phraseOK)

        var user = UsernameOptions()
        user.style = .random
        user.length = 14
        let u = Tools.generateUsername(user)
        record("Username generator (random, 14 characters)",
               u.count == 14 && u.first?.isLetter == true && u.allSatisfy { $0.isLowercase || $0.isNumber })

        var words = UsernameOptions()
        words.style = .words
        words.digits = 3
        let w = Tools.generateUsername(words)
        record("Username generator (two words + 3 digits)",
               w.count > 3 && w.suffix(3).allSatisfy { $0.isNumber })
    }
}
