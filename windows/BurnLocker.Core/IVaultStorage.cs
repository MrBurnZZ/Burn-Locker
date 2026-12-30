// BurnLocker.Core/IVaultStorage.cs
//
// The JS version's Vault class takes a generic { get(key), set(key, val) }
// storage object, because the same class has to run against two different
// backends (chrome.storage.local in the extension, localStorage in the
// webapp) that share a key-value shape. The Windows app only ever has one
// backend — a single file on disk — and only ever stores one thing, the
// vault blob, so this interface drops the generic "key" parameter that
// backend diversity required in JS. It's a deliberate simplification, not
// a missing feature: FileVaultStorage (the real implementation) and
// InMemoryVaultStorage (the tests' fake, mirroring the JS tests' in-memory
// storage fakes) both just work with "the vault," full stop.

namespace BurnLocker.Core;

public interface IVaultStorage
{
    /// <summary>The stored vault blob, or null if no vault has been created yet.</summary>
    Task<VaultBlob?> GetAsync();

    /// <summary>Overwrite the stored vault blob.</summary>
    Task SetAsync(VaultBlob blob);

    /// <summary>
    /// Permanently remove the stored vault blob. This is the operation
    /// Vault.Wipe() calls — see FileVaultStorage for why it's scoped to
    /// exactly one file and nothing else.
    /// </summary>
    Task RemoveAsync();
}
