// BurnLocker.Core/FileVaultStorage.cs
//
// The real, disk-backed IVaultStorage the app actually uses — one JSON
// file, one vault. Default location: %LOCALAPPDATA%\BurnLocker\vault.json
// (Windows' own convention for per-user, non-roaming app data — there's no
// reason for this to roam between machines given the project has no sync
// at all, by design).
//
// This is also where the "wipe only ever touches the vault's own data,
// nothing else this app, this machine, or any other app stores" guarantee
// actually lives, on this platform — RemoveAsync() deletes exactly the one
// file this class owns and nothing else. If you're reviewing this file for
// that guarantee, that's the whole of it: no directory recursion, no glob,
// one File.Delete on one known path.

using System.Text.Json;

namespace BurnLocker.Core;

public class FileVaultStorage : IVaultStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly string _filePath;

    public FileVaultStorage(string? filePath = null)
    {
        _filePath = filePath ?? DefaultPath();
    }

    /// <summary>%LOCALAPPDATA%\BurnLocker\vault.json — see the file-level comment above.</summary>
    public static string DefaultPath()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "BurnLocker", "vault.json");
    }

    public async Task<VaultBlob?> GetAsync()
    {
        if (!File.Exists(_filePath))
        {
            return null;
        }

        string json = await File.ReadAllTextAsync(_filePath);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        return JsonSerializer.Deserialize<VaultBlob>(json, JsonOptions);
    }

    public async Task SetAsync(VaultBlob blob)
    {
        string? directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory); // no-op if it already exists
        }

        string json = JsonSerializer.Serialize(blob, JsonOptions);

        // Write to a temp file then move into place, so a crash or power
        // loss mid-write can never leave a half-written, corrupted vault
        // file behind — the existing file is only ever replaced by a
        // complete, fully-flushed one. This has no equivalent need in the
        // JS version, since chrome.storage.local / localStorage already
        // handle this kind of atomicity themselves; writing a real file by
        // hand means BurnLocker has to do it explicitly.
        string tempPath = _filePath + ".tmp";
        await File.WriteAllTextAsync(tempPath, json);
        File.Move(tempPath, _filePath, overwrite: true);
    }

    public Task RemoveAsync()
    {
        // The whole guarantee, in one line: delete exactly this file, and
        // only if it exists. Nothing recursive, nothing pattern-matched,
        // nothing that could reach outside this one path.
        if (File.Exists(_filePath))
        {
            File.Delete(_filePath);
        }

        return Task.CompletedTask;
    }
}
