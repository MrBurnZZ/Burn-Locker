// Export/Import: the mechanism entries move between BurnLocker, the
// extension, and the webapp, since there's no live sync anywhere in this
// project. Mirrors tests/test-export-import.mjs, plus one cross-platform
// test that imports a file the REAL core/vault.js actually produced (see
// windows/vectors/generate-vectors.mjs) — the strongest possible check
// that a file exported from the extension or webapp today will import
// correctly into BurnLocker.

using BurnLocker.Core;
using Xunit;

namespace BurnLocker.Tests;

public class ExportImportTests
{
    [Fact]
    public async Task ExportRequiresTheCorrectMasterPassword()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("the real password");

        await Assert.ThrowsAsync<WrongPasswordException>(() => vault.ExportEntriesAsync("a guess"));
    }

    [Fact]
    public async Task ExportThenImport_IntoADifferentVault_BringsEntriesAcross()
    {
        var sourceVault = new Vault(new InMemoryVaultStorage());
        await sourceVault.CreateAsync("source password");
        await sourceVault.AddEntryAsync("Email", "nate", "hunter2", "mail.example.com");
        await sourceVault.AddEntryAsync("Bank", "nate2", "xyz789", "mybank.com");

        ExportFile exported = await sourceVault.ExportEntriesAsync("source password");
        Assert.Equal("burn-locker-export", exported.Format);

        var destVault = new Vault(new InMemoryVaultStorage());
        await destVault.CreateAsync("dest password"); // a DIFFERENT password — the export carries its own

        ImportResult result = await destVault.ImportEntriesAsync(exported, "source password");

        Assert.Equal(2, result.Added);
        Assert.Equal(0, result.Updated);
        Assert.Equal(0, result.Skipped);
        Assert.Equal(2, destVault.GetEntries().Count);
    }

    [Fact]
    public async Task Import_WithWrongExportPassword_Throws()
    {
        var sourceVault = new Vault(new InMemoryVaultStorage());
        await sourceVault.CreateAsync("source password");
        await sourceVault.AddEntryAsync("Email", "nate", "hunter2");
        ExportFile exported = await sourceVault.ExportEntriesAsync("source password");

        var destVault = new Vault(new InMemoryVaultStorage());
        await destVault.CreateAsync("dest password");

        await Assert.ThrowsAsync<WrongPasswordException>(() => destVault.ImportEntriesAsync(exported, "wrong password"));
    }

    [Fact]
    public async Task Import_RejectsAFileThatIsNotABurnLockerExport()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("password");

        var notAnExport = new ExportFile { Format = "something-else" };
        await Assert.ThrowsAsync<InvalidOperationException>(() => vault.ImportEntriesAsync(notAnExport, "password"));
    }

    [Fact]
    public async Task ImportingTheSameFileTwice_IsANoOpTheSecondTime()
    {
        var sourceVault = new Vault(new InMemoryVaultStorage());
        await sourceVault.CreateAsync("source password");
        await sourceVault.AddEntryAsync("Email", "nate", "hunter2");
        ExportFile exported = await sourceVault.ExportEntriesAsync("source password");

        var destVault = new Vault(new InMemoryVaultStorage());
        await destVault.CreateAsync("dest password");

        ImportResult first = await destVault.ImportEntriesAsync(exported, "source password");
        Assert.Equal(1, first.Added);

        ImportResult second = await destVault.ImportEntriesAsync(exported, "source password");
        Assert.Equal(0, second.Added);
        Assert.Equal(0, second.Updated);
        Assert.Equal(1, second.Skipped);
        Assert.Single(destVault.GetEntries()); // still just one entry, not a duplicate
    }

    [Fact]
    public async Task Import_MatchingIsByTitleAndUsername_CaseInsensitiveAndTrimmed()
    {
        var destVault = new Vault(new InMemoryVaultStorage());
        await destVault.CreateAsync("dest password");
        Entry existing = await destVault.AddEntryAsync("  Email  ", "  NATE@Example.com  ", "old-password");

        // Build a one-entry export file "from" a source vault whose entry
        // differs only in case/whitespace and has a strictly later timestamp.
        var sourceVault = new Vault(new InMemoryVaultStorage());
        await sourceVault.CreateAsync("source password");
        await sourceVault.AddEntryAsync("email", "nate@example.com", "new-password");
        ExportFile exported = await sourceVault.ExportEntriesAsync("source password");

        ImportResult result = await destVault.ImportEntriesAsync(exported, "source password");

        Assert.Equal(0, result.Added);
        Assert.Equal(1, result.Updated);
        Entry updated = destVault.GetEntries().Single();
        Assert.Equal(existing.Id, updated.Id); // the SAME entry, updated in place — not a duplicate
        Assert.Equal("new-password", updated.Password);
    }

    // --- Cross-platform: a file the real JS vault.js actually produced ---

    [Fact]
    public async Task CrossCompat_ImportsARealExportFileProducedByTheJsVault()
    {
        // Generated by windows/vectors/generate-vectors.mjs, which called
        // the REAL core/vault.js's exportEntries() after creating a vault
        // with password "Master Password 123!" and adding two entries
        // (Email, Bank). If this test ever fails after a crypto.js or
        // vault.js change, re-run that script and update this literal.
        var exported = new ExportFile
        {
            Format = "burn-locker-export",
            Version = 1,
            Salt = "/0oMX+mlOw68rMUhnLLOdg==",
            Iterations = 600_000,
            Iv = "CIfUC+yIuAI2Tqpb",
            Ciphertext = "oCiwuFnAQPIkU+8qy31pFZKK3NBCPuP7fO9DoEfy4T8NmStaD7flpUF+LfYsAYL85NeRDvmOWvkh03kwDesU8EeFG6I6mLC0Gz0elhEaYKxJqsQ5NwK/6BPR/Lfxv2/4Isc0BLdycw/HxFQNHlbklPw1soJYFvbpU1eGu+0f8a10G2XxC8cdxQ7Pg8WISbCt4i1hg7PpmVvFWFxx2Wi++Qa+zt9Ueeh01/lZrRmypejriEM67RRV0qgIxsOiuBl6wM0ddE1s90WrmT9K6St0MhiNODp1RPFK1rIVnmlV/jL8yQsi5C3Wu6D/Ghu61l4B2bAVm7XwE3Cdd9giduUcIjEwTNDkH+eqiieaidmEREpOCA0S1yB6WsUSMpPodRtMKMcoI+5bKjFhvlP/cz1Wyx/6lStSqedtXSQ5Jbb20xtYmBvBmazWgZzA3Ob2hxMAEhj1VXx6bOJMlJQuPh/qRourMGVjtkPurbW0e+CnxqI=",
            ExportedAt = 1790733261777,
        };

        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("a fresh BurnLocker vault");

        ImportResult result = await vault.ImportEntriesAsync(exported, "Master Password 123!");

        Assert.Equal(2, result.Added);
        List<Entry> entries = vault.GetEntries();
        Entry email = entries.Single(e => e.Title == "Email");
        Assert.Equal("nate@example.com", email.Username);
        Assert.Equal("p4ssw0rd", email.Password);
        Assert.Equal("mail.example.com", email.Url);
        Assert.Equal("primary", email.Notes);

        Entry bank = entries.Single(e => e.Title == "Bank");
        Assert.Equal("nate2", bank.Username);
        Assert.Equal("xyz789", bank.Password);
    }

    [Fact]
    public async Task CrossCompat_WrongPasswordAgainstTheRealJsExportFile_Fails()
    {
        var exported = new ExportFile
        {
            Format = "burn-locker-export",
            Version = 1,
            Salt = "/0oMX+mlOw68rMUhnLLOdg==",
            Iterations = 600_000,
            Iv = "CIfUC+yIuAI2Tqpb",
            Ciphertext = "oCiwuFnAQPIkU+8qy31pFZKK3NBCPuP7fO9DoEfy4T8NmStaD7flpUF+LfYsAYL85NeRDvmOWvkh03kwDesU8EeFG6I6mLC0Gz0elhEaYKxJqsQ5NwK/6BPR/Lfxv2/4Isc0BLdycw/HxFQNHlbklPw1soJYFvbpU1eGu+0f8a10G2XxC8cdxQ7Pg8WISbCt4i1hg7PpmVvFWFxx2Wi++Qa+zt9Ueeh01/lZrRmypejriEM67RRV0qgIxsOiuBl6wM0ddE1s90WrmT9K6St0MhiNODp1RPFK1rIVnmlV/jL8yQsi5C3Wu6D/Ghu61l4B2bAVm7XwE3Cdd9giduUcIjEwTNDkH+eqiieaidmEREpOCA0S1yB6WsUSMpPodRtMKMcoI+5bKjFhvlP/cz1Wyx/6lStSqedtXSQ5Jbb20xtYmBvBmazWgZzA3Ob2hxMAEhj1VXx6bOJMlJQuPh/qRourMGVjtkPurbW0e+CnxqI=",
            ExportedAt = 1790733261777,
        };

        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("a fresh BurnLocker vault");

        await Assert.ThrowsAsync<WrongPasswordException>(() => vault.ImportEntriesAsync(exported, "wrong password"));
    }
}
