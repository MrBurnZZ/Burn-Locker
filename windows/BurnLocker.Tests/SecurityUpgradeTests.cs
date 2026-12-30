// PBKDF2 iteration migration, wipe() scoping, VerifyMasterPasswordAsync,
// and the full duress-password lifecycle. Mirrors tests/test-security.mjs.
// These are the tests worth reading closely if you're reviewing this port
// for correctness rather than just skimming it — see the project's
// README/ROADMAP for why each of these behaviors exists in the first
// place; these tests just confirm the C# port kept them.

using BurnLocker.Core;
using Xunit;

namespace BurnLocker.Tests;

public class SecurityUpgradeTests
{
    private const int LegacyIterations = 310_000; // must match Vault.cs's private LegacyPbkdf2Iterations

    /// <summary>
    /// Builds a vault blob directly, as if it had been created a long time
    /// ago under the old, lower iteration count — bypassing Vault.CreateAsync
    /// (which always uses today's default) so the migration path can
    /// actually be exercised.
    /// </summary>
    private static async Task<InMemoryVaultStorage> SeedLegacyVaultAsync(string password)
    {
        var storage = new InMemoryVaultStorage();
        byte[] salt = Crypto.GenerateSalt();
        byte[] key = Crypto.DeriveKey(password, salt, LegacyIterations);
        (string iv, string ciphertext) = Crypto.EncryptJson(key, new VaultData());
        await storage.SetAsync(new VaultBlob
        {
            Salt = Convert.ToBase64String(salt),
            Iterations = LegacyIterations,
            Iv = iv,
            Ciphertext = ciphertext,
            UpdatedAt = 0,
        });
        return storage;
    }

    [Fact]
    public async Task Unlock_OfALegacyVault_UpgradesIterationsAndRotatesSalt()
    {
        InMemoryVaultStorage storage = await SeedLegacyVaultAsync("legacy password");
        VaultBlob before = (await storage.GetAsync())!;
        Assert.Equal(LegacyIterations, before.Iterations);

        var vault = new Vault(storage);
        await vault.UnlockAsync("legacy password");

        VaultBlob after = (await storage.GetAsync())!;
        Assert.Equal(Crypto.DefaultPbkdf2Iterations, after.Iterations);
        Assert.NotEqual(before.Salt, after.Salt); // a genuinely fresh salt, not the same one relabeled

        // And the vault still unlocks correctly with the SAME password afterward.
        vault.Lock();
        await vault.UnlockAsync("legacy password");
        Assert.True(vault.Unlocked);
    }

    [Fact]
    public async Task Unlock_OfALegacyVault_WithWrongPassword_NeverTouchesStorage()
    {
        // The upgrade must only ever happen after a password is CONFIRMED
        // correct — never as a side effect of an attempted (and failed)
        // unlock. This is the one that would have silently broken real
        // vaults if gotten wrong (see README's account of the original
        // "master password no longer works" incident).
        InMemoryVaultStorage storage = await SeedLegacyVaultAsync("legacy password");
        VaultBlob before = (await storage.GetAsync())!;

        var vault = new Vault(storage);
        await Assert.ThrowsAsync<WrongPasswordException>(() => vault.UnlockAsync("wrong password"));

        VaultBlob after = (await storage.GetAsync())!;
        Assert.Equal(before.Salt, after.Salt);
        Assert.Equal(before.Iterations, after.Iterations);
        Assert.Equal(before.Ciphertext, after.Ciphertext);
    }

    [Fact]
    public async Task Unlock_OfAnAlreadyUpgradedVault_DoesNotUpgradeAgain()
    {
        var storage = new InMemoryVaultStorage();
        var vault = new Vault(storage);
        await vault.CreateAsync("master password"); // Create() always uses the current default already

        VaultBlob before = (await storage.GetAsync())!;
        vault.Lock();
        await vault.UnlockAsync("master password");
        VaultBlob after = (await storage.GetAsync())!;

        Assert.Equal(before.Salt, after.Salt); // untouched — nothing to upgrade
        Assert.Equal(Crypto.DefaultPbkdf2Iterations, after.Iterations);
    }

    // --- wipe() scope ---

    [Fact]
    public async Task Wipe_OnFileVaultStorage_DeletesOnlyTheVaultFile_NothingElseInTheDirectory()
    {
        string tempDir = Directory.CreateTempSubdirectory("burnlocker-wipe-test-").FullName;
        try
        {
            string vaultPath = Path.Combine(tempDir, "vault.json");
            string unrelatedFile = Path.Combine(tempDir, "not-the-vault.txt");
            await File.WriteAllTextAsync(unrelatedFile, "this must survive a wipe untouched");

            var storage = new FileVaultStorage(vaultPath);
            var vault = new Vault(storage);
            await vault.CreateAsync("master password");
            Assert.True(File.Exists(vaultPath));

            await vault.WipeAsync();

            Assert.False(File.Exists(vaultPath));
            Assert.True(File.Exists(unrelatedFile), "wipe must never touch anything outside the vault's own file");
            Assert.Equal("this must survive a wipe untouched", await File.ReadAllTextAsync(unrelatedFile));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task Wipe_AlsoLocksTheVault()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");
        Assert.True(vault.Unlocked);

        await vault.WipeAsync();
        Assert.False(vault.Unlocked);
    }

    [Fact]
    public async Task Wipe_WhenNoVaultExistsYet_DoesNotThrow()
    {
        var storage = new FileVaultStorage(Path.Combine(Path.GetTempPath(), $"burnlocker-never-created-{Guid.NewGuid()}.json"));
        var vault = new Vault(storage);
        await vault.WipeAsync(); // must be a no-op, not an exception
    }

    // --- VerifyMasterPasswordAsync ---

    [Fact]
    public async Task VerifyMasterPassword_TrueForTheRealPassword_FalseOtherwise()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("the real password");

        Assert.True(await vault.VerifyMasterPasswordAsync("the real password"));
        Assert.False(await vault.VerifyMasterPasswordAsync("a guess"));
    }

    [Fact]
    public async Task VerifyMasterPassword_WorksEvenWhileLocked()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("the real password");
        vault.Lock();

        Assert.True(await vault.VerifyMasterPasswordAsync("the real password"));
    }

    // --- Duress password lifecycle ---

    [Fact]
    public async Task SetDuressPassword_RequiresTheRealMasterPasswordFirst()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");

        await Assert.ThrowsAsync<WrongPasswordException>(() =>
            vault.SetDuressPasswordAsync("wrong master password", "a different duress password"));
    }

    [Fact]
    public async Task SetDuressPassword_RejectsSameAsMasterPassword()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            vault.SetDuressPasswordAsync("master password", "master password"));
    }

    [Fact]
    public async Task SetDuressPassword_RejectsUnderEightCharacters()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            vault.SetDuressPasswordAsync("master password", "short"));
    }

    [Fact]
    public async Task DuressPassword_FullLifecycle_SetDetectRemove()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");

        Assert.False(await vault.HasDuressPasswordAsync());
        Assert.False(await vault.IsDuressPasswordAsync("a duress password!"));

        await vault.SetDuressPasswordAsync("master password", "a duress password!");
        Assert.True(await vault.HasDuressPasswordAsync());

        // The duress password is recognized...
        Assert.True(await vault.IsDuressPasswordAsync("a duress password!"));
        // ...but nothing else is, including the real master password —
        // typing the master password at the unlock screen must never be
        // mistaken for the duress trigger.
        Assert.False(await vault.IsDuressPasswordAsync("master password"));
        Assert.False(await vault.IsDuressPasswordAsync("some other guess"));

        await vault.RemoveDuressPasswordAsync("master password");
        Assert.False(await vault.HasDuressPasswordAsync());
        Assert.False(await vault.IsDuressPasswordAsync("a duress password!"));
    }

    [Fact]
    public async Task DuressPassword_NeverActuallyUnlocksTheVault()
    {
        // The duress password has no ciphertext of its own — it was never
        // used to encrypt anything (see Vault.SetDuressPasswordAsync's
        // comments). Confirms that directly: trying to UNLOCK with it
        // (as opposed to checking IsDuressPasswordAsync, which the real
        // UI does first) must fail exactly like any other wrong password.
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");
        await vault.SetDuressPasswordAsync("master password", "a duress password!");
        vault.Lock();

        await Assert.ThrowsAsync<WrongPasswordException>(() => vault.UnlockAsync("a duress password!"));
    }

    [Fact]
    public async Task RemoveDuressPassword_RequiresTheRealMasterPassword()
    {
        var vault = new Vault(new InMemoryVaultStorage());
        await vault.CreateAsync("master password");
        await vault.SetDuressPasswordAsync("master password", "a duress password!");

        await Assert.ThrowsAsync<WrongPasswordException>(() => vault.RemoveDuressPasswordAsync("wrong password"));
        Assert.True(await vault.HasDuressPasswordAsync()); // still set — the failed removal changed nothing
    }

    [Fact]
    public async Task SettingDuressPassword_NeverChangesTheVaultsSaltOrIterations()
    {
        // Persisting a duress config goes through the same _persist() path
        // as an ordinary save — confirms it correctly "keeps" salt/
        // iterations rather than accidentally resetting them.
        var storage = new InMemoryVaultStorage();
        var vault = new Vault(storage);
        await vault.CreateAsync("master password");
        VaultBlob before = (await storage.GetAsync())!;

        await vault.SetDuressPasswordAsync("master password", "a duress password!");
        VaultBlob after = (await storage.GetAsync())!;

        Assert.Equal(before.Salt, after.Salt);
        Assert.Equal(before.Iterations, after.Iterations);
        Assert.NotNull(after.Duress);
    }
}
