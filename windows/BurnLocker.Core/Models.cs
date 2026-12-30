// BurnLocker.Core/Models.cs
//
// Plain data shapes shared by Vault.cs. These mirror the JSON objects
// core/vault.js reads and writes — same field names (camelCase on the
// wire, via Crypto.cs's JsonSerializerOptions), same meaning — just typed,
// since C# doesn't have JS's "just pass a plain object around" style.

namespace BurnLocker.Core;

/// <summary>One saved login. Same shape as an entry in the JS vault.</summary>
public class Entry
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string Url { get; set; } = "";
    public string Notes { get; set; } = "";

    /// <summary>Unix milliseconds — matches JS's Date.now(), used for import's "which is newer" comparison.</summary>
    public long UpdatedAt { get; set; }
}

/// <summary>The decrypted vault contents — what's actually encrypted/decrypted as one JSON blob.</summary>
public class VaultData
{
    public List<Entry> Entries { get; set; } = new();
}

/// <summary>
/// The duress password's stored verifier config. Only a salted PBKDF2
/// hash of the duress password is kept (see Crypto.HashRawKey) — never
/// the password itself, and it's never used to encrypt anything.
/// </summary>
public class DuressConfig
{
    public string Salt { get; set; } = "";
    public int Iterations { get; set; }
    public string Verifier { get; set; } = "";
}

/// <summary>
/// The encrypted, on-disk envelope for the whole vault — one JSON object,
/// one file. This is the direct equivalent of the JS version's single
/// `vaultBlob` entry in chrome.storage.local / localStorage, just written
/// to a real file instead (see FileVaultStorage).
/// </summary>
public class VaultBlob
{
    public string Salt { get; set; } = "";
    public int Iterations { get; set; }
    public string Iv { get; set; } = "";
    public string Ciphertext { get; set; } = "";
    public long UpdatedAt { get; set; }
    public DuressConfig? Duress { get; set; }
}

/// <summary>
/// A portable, encrypted export file — what Export/Import move between
/// platforms. The literal "burn-locker-export" format tag is shared
/// verbatim with the JS version's exportEntries()/importEntries(): it's
/// what lets a file exported from the extension or webapp be imported here,
/// and the reverse.
/// </summary>
public class ExportFile
{
    public string Format { get; set; } = "burn-locker-export";
    public int Version { get; set; } = 1;
    public string Salt { get; set; } = "";
    public int Iterations { get; set; }
    public string Iv { get; set; } = "";
    public string Ciphertext { get; set; } = "";
    public long ExportedAt { get; set; }
}

/// <summary>Counts returned by Vault.ImportEntries — added / updated / left alone.</summary>
public record ImportResult(int Added, int Updated, int Skipped);

/// <summary>
/// Thrown wherever the JS version throws WrongPasswordError: a master
/// password (or duress password, or import password) that failed to
/// decrypt. Named with the .NET "Exception" suffix convention rather than
/// the JS "Error" one — same meaning, just following each language's own
/// naming convention.
/// </summary>
public class WrongPasswordException : Exception
{
    public WrongPasswordException() : base("Incorrect master password") { }
}
