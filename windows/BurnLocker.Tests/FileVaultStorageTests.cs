// FileVaultStorage: the real disk-backed storage BurnLocker actually
// uses. Nothing here exists in the JS test suites (chrome.storage.local /
// localStorage don't need this kind of test), because writing a real file
// safely is new work the Windows port takes on that the browser platforms
// got for free.

using BurnLocker.Core;
using Xunit;

namespace BurnLocker.Tests;

public class FileVaultStorageTests
{
    [Fact]
    public async Task GetAsync_WhenNoFileExistsYet_ReturnsNull()
    {
        string path = Path.Combine(Path.GetTempPath(), $"burnlocker-missing-{Guid.NewGuid()}.json");
        var storage = new FileVaultStorage(path);
        Assert.Null(await storage.GetAsync());
    }

    [Fact]
    public async Task SetThenGet_RoundTripsTheBlobExactly()
    {
        string dir = Directory.CreateTempSubdirectory("burnlocker-storage-test-").FullName;
        try
        {
            string path = Path.Combine(dir, "vault.json");
            var storage = new FileVaultStorage(path);
            var blob = new VaultBlob
            {
                Salt = "c29tZXNhbHQ=",
                Iterations = 600_000,
                Iv = "c29tZWl2",
                Ciphertext = "c29tZWNpcGhlcnRleHQ=",
                UpdatedAt = 1700000000000,
            };

            await storage.SetAsync(blob);
            VaultBlob? readBack = await storage.GetAsync();

            Assert.NotNull(readBack);
            Assert.Equal(blob.Salt, readBack!.Salt);
            Assert.Equal(blob.Iterations, readBack.Iterations);
            Assert.Equal(blob.Iv, readBack.Iv);
            Assert.Equal(blob.Ciphertext, readBack.Ciphertext);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task SetAsync_CreatesItsDirectoryIfMissing()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"burnlocker-newdir-{Guid.NewGuid()}");
        Assert.False(Directory.Exists(dir));
        try
        {
            var storage = new FileVaultStorage(Path.Combine(dir, "vault.json"));
            await storage.SetAsync(new VaultBlob { Salt = "x", Iterations = 1, Iv = "y", Ciphertext = "z" });

            Assert.True(Directory.Exists(dir));
            Assert.True(File.Exists(Path.Combine(dir, "vault.json")));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task SetAsync_OverwritesThePreviousBlob_NoStaleTempFileLeftBehind()
    {
        string dir = Directory.CreateTempSubdirectory("burnlocker-overwrite-test-").FullName;
        try
        {
            string path = Path.Combine(dir, "vault.json");
            var storage = new FileVaultStorage(path);
            await storage.SetAsync(new VaultBlob { Salt = "first", Iterations = 1, Iv = "a", Ciphertext = "b" });
            await storage.SetAsync(new VaultBlob { Salt = "second", Iterations = 2, Iv = "c", Ciphertext = "d" });

            VaultBlob? final = await storage.GetAsync();
            Assert.Equal("second", final!.Salt);

            // The atomic-write temp file must not be left lying around.
            Assert.False(File.Exists(path + ".tmp"));
            Assert.Single(Directory.GetFiles(dir)); // exactly vault.json, nothing else
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void DefaultPath_IsUnderLocalAppDataInABurnLockerFolder()
    {
        string path = FileVaultStorage.DefaultPath();
        Assert.Contains("BurnLocker", path);
        Assert.EndsWith("vault.json", path);
    }
}
