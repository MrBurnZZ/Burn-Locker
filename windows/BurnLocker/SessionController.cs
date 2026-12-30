// Owns the app's one Vault instance and everything about "staying
// unlocked" across the window being hidden to tray and reopened — the
// direct equivalent of the extension's chrome.storage.session key cache
// plus its chrome.alarms idle timer, both living in background.js so they
// keep working while the popup itself is closed. Here, the whole process
// stays running (in the tray) instead of a service worker, so a plain
// in-memory field and a DispatcherTimer do the same job.

using System.Security.Cryptography;
using System.Windows.Threading;
using BurnLocker.Core;

namespace BurnLocker;

public class SessionController
{
    // Matches the extension's IDLE_TIMEOUT_MINUTES constant exactly.
    private const int IdleTimeoutMinutes = 15;

    public Vault Vault { get; }
    public AppSettings Settings { get; }

    /// <summary>
    /// Raised when the idle timer locks the vault out from under whatever
    /// view is currently showing — MainWindow listens for this so it can
    /// jump back to the Unlock view immediately, the same way the
    /// extension's alarm firing forces the next popup open back to
    /// view-unlock.
    /// </summary>
    public event Action? IdleLocked;

    private byte[]? _cachedKey;
    private readonly DispatcherTimer _idleTimer;

    public SessionController(Vault vault, AppSettings settings)
    {
        Vault = vault;
        Settings = settings;
        _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(IdleTimeoutMinutes) };
        _idleTimer.Tick += (_, _) => LockDueToIdle();
    }

    /// <summary>
    /// Call right after a successful password-based unlock. Caches a raw
    /// key (re-derived independently — see Vault.DeriveExtractableKeyAsync)
    /// so the window can be hidden to tray and reopened later without
    /// asking for the master password again, and starts the idle clock.
    /// </summary>
    public async Task CacheKeyAfterUnlockAsync(string masterPassword)
    {
        _cachedKey = await Vault.DeriveExtractableKeyAsync(masterPassword);
        ResetIdleTimer();
    }

    /// <summary>
    /// Tries to silently re-unlock from the cached key — call this whenever
    /// the window is shown again after being hidden. Returns false (with
    /// no cached key left afterward) if there's no cache, or the cache no
    /// longer works (e.g. the vault was wiped since it was cached).
    /// </summary>
    public async Task<bool> TryRestoreSessionAsync()
    {
        if (_cachedKey is null)
        {
            return false;
        }

        try
        {
            await Vault.UnlockWithKeyAsync(_cachedKey);
            ResetIdleTimer();
            return true;
        }
        catch (WrongPasswordException)
        {
            ClearCachedKey();
            return false;
        }
    }

    /// <summary>Call on any meaningful action (add/edit/delete, copy, fill) to push the idle timeout back out.</summary>
    public void ResetIdleTimer()
    {
        if (_cachedKey is null)
        {
            return; // nothing to protect if there's no session cached
        }

        _idleTimer.Stop();
        _idleTimer.Start();
    }

    /// <summary>Ordinary Lock button / tray "Lock" menu item — immediate, not waiting for the idle timer.</summary>
    public void Lock()
    {
        Vault.Lock();
        ClearCachedKey();
        _idleTimer.Stop();
    }

    private void LockDueToIdle()
    {
        _idleTimer.Stop();
        Vault.Lock();
        ClearCachedKey();
        IdleLocked?.Invoke();
    }

    private void ClearCachedKey()
    {
        if (_cachedKey is not null)
        {
            // Best-effort zeroing before letting go of the reference — see
            // Crypto.cs's file comment on why .NET can't offer the same
            // "non-extractable, can never be read back out" guarantee the
            // JS version's CryptoKey objects have; this is the discipline
            // that stands in for it.
            CryptographicOperations.ZeroMemory(_cachedKey);
            _cachedKey = null;
        }
    }
}
