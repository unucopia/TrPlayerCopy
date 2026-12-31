using System.Text.Json;

namespace TModCopy.App;

internal sealed record DirectorySettings(string TModLoader, string Vanilla, bool ShowVanilla);

internal sealed class SettingsStore(string portableDirectory, string localDirectory)
{
    internal static string LocalDirectory
    {
        get
        {
            // The Windows known folder can differ from the current process's redirected LOCALAPPDATA.
            var local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (string.IsNullOrEmpty(local) || !Path.IsPathFullyQualified(local))
                local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(local, "TModCopy");
        }
    }
    internal static SettingsStore Default => new(AppContext.BaseDirectory, LocalDirectory);
    private readonly string _portable = Path.Combine(portableDirectory, "directories.json");
    private readonly string _local = Path.Combine(localDirectory, "directories.json");

    public DirectorySettings Load()
    {
        DirectorySettings? latest = null;
        var newest = DateTime.MinValue;
        foreach (var path in new[] { _portable, _local })
        {
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > 1024 * 1024 || (latest is not null && file.LastWriteTimeUtc <= newest)) continue;
                if (JsonSerializer.Deserialize<DirectorySettings>(File.ReadAllText(path))
                    is { TModLoader: not null, Vanilla: not null } saved)
                {
                    latest = saved;
                    newest = file.LastWriteTimeUtc;
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                // A corrupt or inaccessible candidate must not hide a working copy.
            }
        }
        if (latest is not null) return latest;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Terraria");
        return new(Path.Combine(root, "tModLoader", "Players"), Path.Combine(root, "Players"), false);
    }

    public void Save(DirectorySettings settings)
    {
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        try { WriteAtomic(_portable, json); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            WriteAtomic(_local, json);
        }
    }

    private static void WriteAtomic(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, json);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
