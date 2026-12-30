// BurnLocker.Core/Vault.cs
//
// C# port of ../../core/vault.js. Sits one layer above Crypto.cs: this is
// where "the vault" as a concept lives — creating one, unlocking it, and
// adding/editing/removing entries. It doesn't know or care that it's
// backed by a real file on disk instead of chrome.storage.local /
// localStorage — that's IVaultStorage's job — which is what keeps this
// class's logic a direct, line-for-line match of the JS original.
//
// Everything here that's a security-relevant DECISION (when to upgrade
// PBKDF2 iterations, what "wipe" is scoped to, how the duress password
// works, how import matches entries) is carried over unchanged from the
// JS version, which has its own reasoning written out in core/vault.js —
// read that file alongside this one if you want the full "why," not just
// the "what."

namespace BurnLocker.Core;

public class Vault
{
    // What a vault created before iteration counts were stored alongside
    // it must have used — PBKDF2's original hardcoded value. Only used as
    // a fallback when a stored blob (or an old export file) has no
    // iterations field of its own.
    private const int LegacyPbkdf2Iterations = 310_000;

    // Export-file format tag, shared by every platform.
    private const string ExportFormat = "burn-locker-export";

    private enum DuressChange { Keep, Set, Clear }

    private readonly IVaultStorage _storage;

    private byte[]? _key; // the in-memory AES key, only set while unlocked
    private VaultData? _data; // { entries: [...] }, only set while unlocked

    public Vault(IVaultStorage storage)
    {
        _storage = storage;
    }

    /// <summary>Has a vault already been created on this device?</summary>
    public async Task<bool> ExistsAsync() => await _storage.GetAsync() is not null;

    public bool Unlocked => _key is not null;

    /// <summary>First-time setup: pick a master password and create an empty vault.</summary>
    public async Task CreateAsync(string masterPassword)
    {
        byte[] salt = Crypto.GenerateSalt();
        _key = Crypto.DeriveKey(masterPassword, salt, Crypto.DefaultPbkdf2Iterations);
        _data = new VaultData();
        await PersistAsync(newSalt: salt, newIterations: Crypto.DefaultPbkdf2Iterations);
    }

    /// <summary>
    /// Attempt to unlock an existing vault. Throws WrongPasswordException
    /// if the master password is incorrect (decryption failing IS the
    /// password check — see Crypto.cs for why).
    ///
    /// Also carries a one-time, backward-compatible security upgrade: a
    /// vault created back when the iteration count was lower gets quietly
    /// re-derived with today's DefaultPbkdf2Iterations and a fresh salt,
    /// right after its password is confirmed correct — the same
    /// "upgrade on next login" pattern a lot of password-hashing systems
    /// use. This only happens once per vault (after which its stored
    /// iteration count matches the default, so this check is a no-op on
    /// every later unlock). Doing it this way — rather than just raising
    /// the constant — is deliberate: silently changing what a stored value
    /// means broke real unlocks once already in this project's history
    /// (see README/ROADMAP), so this stores what was actually used.
    /// </summary>
    public async Task UnlockAsync(string masterPassword)
    {
        VaultBlob blob = await _storage.GetAsync()
            ?? throw new InvalidOperationException("No vault exists on this device yet.");

        int storedIterations = EffectiveIterations(blob.Iterations);
        byte[] key = Crypto.DeriveKey(masterPassword, Convert.FromBase64String(blob.Salt), storedIterations);
        await UnlockWithKeyAsync(key);

        if (storedIterations < Crypto.DefaultPbkdf2Iterations)
        {
            byte[] newSalt = Crypto.GenerateSalt();
            _key = Crypto.DeriveKey(masterPassword, newSalt, Crypto.DefaultPbkdf2Iterations);
            await PersistAsync(newSalt: newSalt, newIterations: Crypto.DefaultPbkdf2Iterations);
        }
    }

    /// <summary>
    /// Unlock using an already-derived key instead of a password — the
    /// equivalent of the JS version's "stay unlocked for this browser
    /// session" cache restore. Throws WrongPasswordException if the key
    /// doesn't decrypt the stored vault (e.g. a stale/corrupt cache).
    /// </summary>
    public async Task UnlockWithKeyAsync(byte[] key)
    {
        VaultBlob blob = await _storage.GetAsync()
            ?? throw new InvalidOperationException("No vault exists on this device yet.");

        VaultData data;
        try
        {
            data = Crypto.DecryptJson<VaultData>(key, blob.Iv, blob.Ciphertext);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            throw new WrongPasswordException();
        }

        _key = key;
        _data = data;
    }

    /// <summary>
    /// Derive a copy of the vault key directly from the master password
    /// and the vault's stored salt — independent of whatever key this
    /// instance currently holds after CreateAsync/UnlockAsync. Used for
    /// exactly one purpose: handing the caller raw key bytes to cache for
    /// a "stay unlocked this session" feature (see the WPF app's
    /// SessionController), mirroring the JS version's
    /// deriveExtractableKey()/exportKeyRaw() split — in JS that split
    /// exists because the "real" unlock key is a non-extractable
    /// CryptoKey; in C# every key is already just bytes (see Crypto.cs's
    /// file comment), so this is a plain re-derivation, not an export
    /// step. Requires a vault to already exist on disk; does not require
    /// this Vault instance to already be unlocked.
    /// </summary>
    public async Task<byte[]> DeriveExtractableKeyAsync(string masterPassword)
    {
        VaultBlob blob = await _storage.GetAsync()
            ?? throw new InvalidOperationException("No vault exists on this device yet.");
        return DeriveKeyFromStoredSalt(blob, masterPassword);
    }

    /// <summary>Wipe the in-memory key and decrypted data. Call this on lock/close.</summary>
    public void Lock()
    {
        _key = null;
        _data = null;
    }

    public List<Entry> GetEntries()
    {
        AssertUnlocked();
        return _data!.Entries;
    }

    public async Task<Entry> AddEntryAsync(string title, string username, string password, string url = "", string notes = "")
    {
        AssertUnlocked();
        var entry = new Entry
        {
            Id = Guid.NewGuid().ToString(),
            Title = title,
            Username = username,
            Password = password,
            Url = url,
            Notes = notes,
            UpdatedAt = NowMs(),
        };
        _data!.Entries.Add(entry);
        await PersistAsync();
        return entry;
    }

    public async Task<Entry> UpdateEntryAsync(string id, Action<Entry> applyChanges)
    {
        AssertUnlocked();
        Entry entry = _data!.Entries.FirstOrDefault(e => e.Id == id)
            ?? throw new InvalidOperationException("Entry not found.");
        applyChanges(entry);
        entry.UpdatedAt = NowMs();
        await PersistAsync();
        return entry;
    }

    public async Task DeleteEntryAsync(string id)
    {
        AssertUnlocked();
        _data!.Entries.RemoveAll(e => e.Id == id);
        await PersistAsync();
    }

    private void AssertUnlocked()
    {
        if (!Unlocked)
        {
            throw new InvalidOperationException("Vault is locked.");
        }
    }

    /// <summary>
    /// Checks whether <paramref name="password"/> is this vault's real
    /// master password, without changing anything and without requiring
    /// the vault to already be unlocked. Used to gate sensitive actions
    /// (deleting the vault, setting/removing the duress password) behind
    /// proof of the master password, the same re-verify-don't-trust-the-
    /// session approach ExportEntriesAsync has always used.
    /// </summary>
    public async Task<bool> VerifyMasterPasswordAsync(string password)
    {
        VaultBlob blob = await _storage.GetAsync()
            ?? throw new InvalidOperationException("No vault exists on this device yet.");

        byte[] verifyKey = DeriveKeyFromStoredSalt(blob, password);
        try
        {
            Crypto.DecryptJson<VaultData>(verifyKey, blob.Iv, blob.Ciphertext);
            return true;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// Package the current entries into an encrypted, portable file — this
    /// is how entries move between BurnLocker and the extension/webapp,
    /// since there's no live sync anywhere in this project. Re-verifies
    /// the master password against the actual stored vault first (rather
    /// than trusting whatever was typed), so a typo here fails loudly now
    /// instead of producing a file that silently can't be decrypted later.
    /// The export is protected with its own fresh salt — never the live
    /// vault's — so it's a self-contained encrypted artifact in its own
    /// right, not merely a copy of vault internals.
    /// </summary>
    public async Task<ExportFile> ExportEntriesAsync(string masterPassword)
    {
        if (!await VerifyMasterPasswordAsync(masterPassword))
        {
            throw new WrongPasswordException();
        }

        byte[] exportSalt = Crypto.GenerateSalt();
        int exportIterations = Crypto.DefaultPbkdf2Iterations;
        byte[] exportKey = Crypto.DeriveKey(masterPassword, exportSalt, exportIterations);
        (string iv, string ciphertext) = Crypto.EncryptJson(exportKey, new VaultData { Entries = _data!.Entries });

        return new ExportFile
        {
            Format = ExportFormat,
            Version = 1,
            Salt = Convert.ToBase64String(exportSalt),
            Iterations = exportIterations,
            Iv = iv,
            Ciphertext = ciphertext,
            ExportedAt = NowMs(),
        };
    }

    /// <summary>
    /// Decrypt a file produced by ExportEntriesAsync (from BurnLocker, the
    /// extension, or the webapp — the format is shared across all three)
    /// and merge its entries into the currently unlocked vault.
    ///
    /// "Same entry" is decided by matching title + username
    /// (case-insensitive, trimmed) against what's already here — there's
    /// no shared id between separate vaults to match on, so this is a
    /// heuristic, not a guarantee. For each incoming entry:
    ///   - no match found              -> added as a new entry
    ///   - match found, incoming newer -> the existing entry is updated in
    ///                                    place (its id is kept)
    ///   - match found, not newer      -> skipped, nothing changes
    /// "Newer" compares each entry's UpdatedAt timestamp, so importing the
    /// same file twice is a no-op the second time rather than creating
    /// duplicates.
    /// </summary>
    public async Task<ImportResult> ImportEntriesAsync(ExportFile exportedFile, string password)
    {
        AssertUnlocked();
        if (exportedFile is null || exportedFile.Format != ExportFormat)
        {
            throw new InvalidOperationException("This file is not a Burn Locker export.");
        }

        byte[] salt = Convert.FromBase64String(exportedFile.Salt);
        int iterations = exportedFile.Iterations != 0 ? exportedFile.Iterations : LegacyPbkdf2Iterations; // older export files predate this field
        byte[] key = Crypto.DeriveKey(password, salt, iterations);

        VaultData decrypted;
        try
        {
            decrypted = Crypto.DecryptJson<VaultData>(key, exportedFile.Iv, exportedFile.Ciphertext);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            throw new WrongPasswordException();
        }

        List<Entry> incoming = decrypted.Entries ?? new List<Entry>();
        var existingByKey = new Dictionary<string, Entry>();
        foreach (Entry e in _data!.Entries)
        {
            existingByKey[MatchKey(e.Title, e.Username)] = e;
        }

        int added = 0, updated = 0, skipped = 0;

        foreach (Entry incomingEntry in incoming)
        {
            string title = string.IsNullOrEmpty(incomingEntry.Title) ? "(untitled)" : incomingEntry.Title;
            string username = incomingEntry.Username ?? "";
            string password2 = incomingEntry.Password ?? "";
            string url = incomingEntry.Url ?? "";
            string notes = incomingEntry.Notes ?? "";
            string key2 = MatchKey(title, username);

            if (!existingByKey.TryGetValue(key2, out Entry? existing))
            {
                var fresh = new Entry
                {
                    Id = Guid.NewGuid().ToString(),
                    Title = title,
                    Username = username,
                    Password = password2,
                    Url = url,
                    Notes = notes,
                    UpdatedAt = NowMs(),
                };
                _data!.Entries.Add(fresh);
                existingByKey[MatchKey(fresh.Title, fresh.Username)] = fresh; // so a later dup within the same file matches this, not re-adds
                added++;
                continue;
            }

            long incomingUpdatedAt = incomingEntry.UpdatedAt;
            if (incomingUpdatedAt > existing.UpdatedAt)
            {
                existing.Title = title;
                existing.Username = username;
                existing.Password = password2;
                existing.Url = url;
                existing.Notes = notes;
                existing.UpdatedAt = NowMs();
                updated++;
            }
            else
            {
                skipped++;
            }
        }

        await PersistAsync();
        return new ImportResult(added, updated, skipped);
    }

    /// <summary>
    /// Permanently deletes this vault's own data — the encrypted entries
    /// and whatever salt/iteration/duress config goes with them — and
    /// nothing else. On this platform that's FileVaultStorage.RemoveAsync
    /// deleting exactly one file; see that class for the guarantee this
    /// method rests on. Callers (the "Delete vault" button and the duress
    /// trigger) are responsible for also clearing any of their own
    /// in-memory session state afterward, the same cleanup already done on
    /// an ordinary Lock — this method only owns the persisted vault blob.
    /// </summary>
    public async Task WipeAsync()
    {
        Lock();
        await _storage.RemoveAsync();
    }

    /// <summary>
    /// True if <paramref name="candidatePassword"/> is this vault's duress
    /// password — the one that, typed at the unlock screen instead of the
    /// real master password, should trigger a silent wipe rather than an
    /// unlock attempt. Safe (and meant) to call while the vault is still
    /// locked, since that's exactly when it needs to run: before a normal
    /// UnlockAsync is even attempted. Returns false if no duress password
    /// has been set up for this vault.
    /// </summary>
    public async Task<bool> IsDuressPasswordAsync(string candidatePassword)
    {
        VaultBlob? blob = await _storage.GetAsync();
        if (blob?.Duress is null)
        {
            return false;
        }

        byte[] key = Crypto.DeriveKey(candidatePassword, Convert.FromBase64String(blob.Duress.Salt), blob.Duress.Iterations);
        string candidateVerifier = Crypto.HashRawKey(key);
        return candidateVerifier == blob.Duress.Verifier;
    }

    /// <summary>Has a duress password been set up for this vault?</summary>
    public async Task<bool> HasDuressPasswordAsync() => (await _storage.GetAsync())?.Duress is not null;

    /// <summary>
    /// Sets (or replaces) this vault's duress password. Requires the REAL
    /// master password to be re-entered first — this changes a security
    /// setting, so it shouldn't be settable by anyone who merely finds the
    /// vault open and unlocked, the same reasoning as export re-verifying
    /// the password rather than trusting an already-unlocked session.
    ///
    /// Only a comparison "verifier" is stored for the duress password — a
    /// salted, PBKDF2-hardened hash of it (see Crypto.HashRawKey) — not
    /// the password itself, and the duress password is never used to
    /// encrypt anything. There's no decoy vault in this version (a real
    /// one would let an attacker see cover data on a duress unlock, at
    /// real added complexity); entering it here always means "wipe," not
    /// "show something else instead."
    /// </summary>
    public async Task SetDuressPasswordAsync(string masterPassword, string duressPassword)
    {
        AssertUnlocked();
        if (string.IsNullOrEmpty(duressPassword) || duressPassword.Length < 8)
        {
            throw new ArgumentException("Use a duress password of at least 8 characters.");
        }

        if (!await VerifyMasterPasswordAsync(masterPassword))
        {
            throw new WrongPasswordException();
        }
        if (duressPassword == masterPassword)
        {
            throw new ArgumentException("The duress password must be different from your master password.");
        }

        byte[] duressSalt = Crypto.GenerateSalt();
        byte[] duressKey = Crypto.DeriveKey(duressPassword, duressSalt, Crypto.DefaultPbkdf2Iterations);
        string verifier = Crypto.HashRawKey(duressKey);

        await PersistAsync(duressChange: DuressChange.Set, newDuressValue: new DuressConfig
        {
            Salt = Convert.ToBase64String(duressSalt),
            Iterations = Crypto.DefaultPbkdf2Iterations,
            Verifier = verifier,
        });
    }

    /// <summary>Turns off the duress password. Also requires the real master password.</summary>
    public async Task RemoveDuressPasswordAsync(string masterPassword)
    {
        AssertUnlocked();
        if (!await VerifyMasterPasswordAsync(masterPassword))
        {
            throw new WrongPasswordException();
        }

        await PersistAsync(duressChange: DuressChange.Clear);
    }

    /// <summary>
    /// Re-encrypt the current in-memory data and write it to storage.
    /// <paramref name="newSalt"/>/<paramref name="newIterations"/> only
    /// need to be passed when they're changing (first creation, or the
    /// iteration-count upgrade in UnlockAsync); otherwise whatever's
    /// already on disk is carried forward unchanged — ordinary saves
    /// (adding/editing/deleting an entry) never touch either.
    /// <paramref name="duressChange"/> follows the same
    /// "omit to keep, Clear to remove" pattern as the JS version's
    /// "omit to keep, pass null to clear" — see SetDuressPasswordAsync /
    /// RemoveDuressPasswordAsync.
    /// </summary>
    private async Task PersistAsync(
        byte[]? newSalt = null,
        int? newIterations = null,
        DuressChange duressChange = DuressChange.Keep,
        DuressConfig? newDuressValue = null)
    {
        VaultBlob? existing = await _storage.GetAsync();

        string saltB64 = newSalt is not null
            ? Convert.ToBase64String(newSalt)
            : existing?.Salt ?? throw new InvalidOperationException("Cannot persist without a salt when no existing vault blob exists.");

        int iterations = newIterations
            ?? (existing is not null && existing.Iterations != 0 ? existing.Iterations : LegacyPbkdf2Iterations);

        DuressConfig? duress = duressChange switch
        {
            DuressChange.Set => newDuressValue,
            DuressChange.Clear => null,
            _ => existing?.Duress, // Keep
        };

        (string iv, string ciphertext) = Crypto.EncryptJson(_key!, _data!);

        var blob = new VaultBlob
        {
            Salt = saltB64,
            Iterations = iterations,
            Iv = iv,
            Ciphertext = ciphertext,
            UpdatedAt = NowMs(),
            Duress = duress,
        };

        await _storage.SetAsync(blob);
    }

    private byte[] DeriveKeyFromStoredSalt(VaultBlob blob, string password)
    {
        byte[] salt = Convert.FromBase64String(blob.Salt);
        int iterations = EffectiveIterations(blob.Iterations);
        return Crypto.DeriveKey(password, salt, iterations);
    }

    private static int EffectiveIterations(int stored) => stored != 0 ? stored : LegacyPbkdf2Iterations;

    private static string MatchKey(string title, string username) =>
        $"{(title ?? "").Trim().ToLowerInvariant()}\u0000{(username ?? "").Trim().ToLowerInvariant()}";

    private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}
