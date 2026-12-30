// A plain in-memory IVaultStorage, mirroring the { get, set, remove }
// in-memory storage fakes the JS test suites (tests/*.mjs) already use —
// same role, just typed.

using BurnLocker.Core;

namespace BurnLocker.Tests;

public class InMemoryVaultStorage : IVaultStorage
{
    private VaultBlob? _blob;

    public Task<VaultBlob?> GetAsync() => Task.FromResult(_blob);

    public Task SetAsync(VaultBlob blob)
    {
        // Round-trip through JSON, the same way the real file-backed and
        // browser-storage-backed implementations do — catches "only works
        // because it's literally the same in-memory object" bugs that a
        // plain field assignment would hide.
        string json = System.Text.Json.JsonSerializer.Serialize(blob);
        _blob = System.Text.Json.JsonSerializer.Deserialize<VaultBlob>(json);
        return Task.CompletedTask;
    }

    public Task RemoveAsync()
    {
        _blob = null;
        return Task.CompletedTask;
    }
}
