// Core vault lifecycle: create, unlock, add/edit/delete entries, lock.
// Mirrors the scenarios in tests/test-vault.mjs.

using BurnLocker.Core;
using Xunit;

namespace BurnLocker.Tests;

public class VaultTests
{
    [Fact]
    public async Task Create_ThenUnlock_WithTheSamePassword_Succeeds()
    {
        var storage = new InMemoryVaultStorage();
        var vault = new Vault(storage);
        await vault.CreateAsync("correct horse battery staple");
        Assert.True(vault.Unlocked);
        vault.Lock();
        Assert.False(vault.Unlocked);

        await vault.UnlockAsync("correct horse battery staple");
        Assert.True(vault.Unlocked);
        Assert.Empty(vault.GetEntries());
    }

    [Fact]
    public async Task Unlock_WithWrongPassword_ThrowsWrongPasswordException()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("the real password");
        vault.Lock();

        await Assert.ThrowsAsync<WrongPasswordException>(() => vault.UnlockAsync("not the real password"));
    }

    [Fact]
    public async Task Unlock_WhenNoVaultExists_Throws()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await Assert.ThrowsAsync<InvalidOperationException>(() => vault.UnlockAsync("anything"));
    }

    [Fact]
    public async Task AddEntry_ThenLockAndUnlock_EntryPersists()
    {
        var storage = new InMemoryVaultStorage();
        var vault = new Vault(storage);
        await vault.CreateAsync("master password");
        await vault.AddEntryAsync("Email", "nate@example.com", "hunter2", "mail.example.com", "primary");

        vault.Lock();
        await vault.UnlockAsync("master password");

        List<Entry> entries = vault.GetEntries();
        Assert.Single(entries);
        Assert.Equal("Email", entries[0].Title);
        Assert.Equal("hunter2", entries[0].Password);
    }

    [Fact]
    public async Task UpdateEntry_ChangesFieldsAndBumpsUpdatedAt()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");
        Entry entry = await vault.AddEntryAsync("Email", "nate", "old-pass");
        long originalUpdatedAt = entry.UpdatedAt;

        await Task.Delay(5); // ensure the clock actually advances
        Entry updated = await vault.UpdateEntryAsync(entry.Id, e => e.Password = "new-pass");

        Assert.Equal("new-pass", updated.Password);
        Assert.True(updated.UpdatedAt >= originalUpdatedAt);
    }

    [Fact]
    public async Task UpdateEntry_WithUnknownId_Throws()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            vault.UpdateEntryAsync("does-not-exist", e => e.Password = "x"));
    }

    [Fact]
    public async Task DeleteEntry_RemovesItAndPersists()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");
        Entry entry = await vault.AddEntryAsync("Email", "nate", "pw");

        await vault.DeleteEntryAsync(entry.Id);
        Assert.Empty(vault.GetEntries());

        vault.Lock();
        await vault.UnlockAsync("master password");
        Assert.Empty(vault.GetEntries()); // confirms the delete was actually persisted, not just in-memory
    }

    [Fact]
    public async Task OperationsOnALockedVault_ThrowInsteadOfSilentlyFailing()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");
        vault.Lock();

        Assert.Throws<InvalidOperationException>(() => vault.GetEntries());
        await Assert.ThrowsAsync<InvalidOperationException>(() => vault.AddEntryAsync("t", "u", "p"));
    }

    [Fact]
    public async Task DeriveExtractableKey_CanBeUsedToUnlockWithKey_LikeASessionCache()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");
        await vault.AddEntryAsync("Email", "nate", "hunter2");
        vault.Lock();

        byte[] cachedKey = await vault.DeriveExtractableKeyAsync("master password");
        await vault.UnlockWithKeyAsync(cachedKey);

        Assert.True(vault.Unlocked);
        Assert.Single(vault.GetEntries());
    }

    [Fact]
    public async Task DeriveExtractableKey_WithWrongPassword_ProducesAKeyThatFailsToUnlock()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");
        vault.Lock();

        byte[] wrongKey = await vault.DeriveExtractableKeyAsync("wrong password");
        await Assert.ThrowsAsync<WrongPasswordException>(() => vault.UnlockWithKeyAsync(wrongKey));
    }

    [Fact]
    public async Task ExistsAsync_ReflectsWhetherAVaultHasBeenCreated()
    {
        var storage = new InMemoryVaultStorage();
        var vault = new Vault(storage);
        Assert.False(await vault.ExistsAsync());

        await vault.CreateAsync("master password");
        Assert.True(await vault.ExistsAsync());
    }
}
