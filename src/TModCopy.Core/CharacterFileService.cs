using System.Security.Cryptography;

namespace TModCopy.Core;

public sealed record CharacterFilePair(string BaseName, string? PlrPath, string? TplrPath)
{
    public string? PlayerName { get; init; }
    internal string? SourceDirectory { get; init; }
    internal string? PlayerHash { get; init; }
    internal string? ModHash { get; init; }
    public Exception? ReadError { get; internal init; }
    public bool HasPlayerFile => !string.IsNullOrEmpty(PlrPath);
    public bool HasModFile => !string.IsNullOrEmpty(TplrPath);
    public bool CanDelete => (HasPlayerFile || HasModFile) && (!HasPlayerFile || PlayerHash is not null)
        && (!HasModFile || ModHash is not null)
        && (ReadError is null || ReadError is InvalidDataException error && PlayerFileFormat.IsDamaged(error));
    public IEnumerable<string> Files => new[] { PlrPath, TplrPath }.OfType<string>();
}

public sealed record CopyResult(
    string NewBaseName,
    string NewPlrPath,
    string? NewTplrPath,
    bool TplrCopied);

public sealed class CharacterFileService
{
    public const string TrashFolder = ".TModCopy-Trash";
    private readonly Func<string, bool> _running;

    public CharacterFileService() : this(FileOperations.IsRunning) { }
    internal CharacterFileService(Func<string, bool> running) => _running = running;

    public IReadOnlyList<CharacterFilePair> Scan(string directory) => Scan(directory, null);

    private static IReadOnlyList<CharacterFilePair> Scan(string directory, string? onlyBase)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new ArgumentException("请先选择角色目录。", nameof(directory));

        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException($"角色目录不存在：{directory}");

        var pairs = new Dictionary<string, (string? Plr, string? Tplr)>(StringComparer.OrdinalIgnoreCase);

        directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        foreach (var path in Directory.EnumerateFiles(directory, "*.*", SearchOption.TopDirectoryOnly))
        {
            var extension = Path.GetExtension(path);
            if (!extension.Equals(".plr", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".tplr", StringComparison.OrdinalIgnoreCase))
                continue;

            var baseName = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(baseName) || (onlyBase is not null && !Same(baseName, onlyBase)))
                continue;

            if (!pairs.TryGetValue(baseName, out var current))
                current = (null, null);

            if (Same(extension, ".plr") ? current.Plr is not null : current.Tplr is not null)
                throw new CharacterFileException("目录中有仅大小写不同的同名角色文件，请先处理重复文件。");
            current = extension.Equals(".plr", StringComparison.OrdinalIgnoreCase)
                ? (path, current.Tplr)
                : (current.Plr, path);
            pairs[baseName] = current;
        }

        return pairs
            .OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .Select(item => Snapshot(directory, item.Key, item.Value.Plr, item.Value.Tplr))
            .ToArray();
    }

    private static CharacterFilePair Snapshot(string directory, string name, string? plr, string? tplr)
    {
        var pair = new CharacterFilePair(name, plr, tplr) { SourceDirectory = directory };
        try
        {
            if (pair.Files.Any(p => File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint)))
                throw new CharacterFileException("角色文件是链接，已取消操作。");
            if (plr is not null)
            {
                var bytes = PlayerFileFormat.ReadFile(plr);
                try { pair = pair with { PlayerName = PlayerFileFormat.ReadPlayerName(bytes) }; }
                catch (InvalidDataException ex) when (PlayerFileFormat.IsDamaged(ex))
                {
                    // Only a format failure permits recovery. Still fingerprint both files before allowing a move.
                    pair = pair with { ReadError = ex };
                }
                pair = pair with { PlayerHash = Hash(bytes) };
            }
            if (tplr is not null)
            {
                using var file = FileOperations.OpenSource(tplr);
                pair = pair with { ModHash = Convert.ToHexString(SHA256.HashData(file)) };
            }
            return pair;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            // A damaged or locked save should not hide other characters in the folder.
            return pair with { ReadError = ex };
        }
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static CharacterFileException Changed() => new("当前目录或角色文件已变化，请刷新列表后重新确认。");

    private CharacterFilePair Resolve(CharacterFilePair selected, string? activeDirectory = null, bool forDeletion = false)
    {
        FileOperations.RequireGameClosed(_running);
        ArgumentNullException.ThrowIfNull(selected);
        var directory = activeDirectory ?? selected.SourceDirectory ?? throw Changed();
        var current = Scan(directory, selected.BaseName).SingleOrDefault();
        // The old paths are comparison data only. Never open a companion supplied by the caller.
        if (current is null || !Same(current.SourceDirectory, selected.SourceDirectory) ||
            !Same(current.PlrPath, selected.PlrPath) || !Same(current.TplrPath, selected.TplrPath))
            throw Changed();
        if (current.ReadError is { } error && (!forDeletion || !current.CanDelete)) throw error;
        if ((selected.ReadError is null) != (current.ReadError is null) || current.PlayerHash != selected.PlayerHash ||
            current.ModHash != selected.ModHash || current.PlayerName != selected.PlayerName)
            throw Changed();
        // Verify the derived path but keep the actual filename spelling shown in the confirmation dialog.
        if (current.PlrPath is not null && current.HasModFile &&
            !Same(Path.ChangeExtension(current.PlrPath, ".tplr"), current.TplrPath))
            throw Changed();
        return current;
    }

    public CopyResult CopyCharacter(CharacterFilePair character, string newName, string? activeDirectory = null)
    {
        var current = Resolve(character, activeDirectory);
        EnsurePlayerSource(current.PlrPath);
        return CopyFilesToDirectory(current.PlrPath!, current.TplrPath, current.SourceDirectory!, ValidateCharacterName(newName), current);
    }

    public CopyResult TransferCharacter(CharacterFilePair character, string destinationDirectory, string? activeDirectory = null)
    {
        var current = Resolve(character, activeDirectory);
        EnsurePlayerSource(current.PlrPath);
        return CopyFilesToDirectory(current.PlrPath!, null, destinationDirectory, null, current);
    }

    // A fresh scan limits deletion to the exact group the user confirmed in this folder.
    public string DeleteCharacter(CharacterFilePair selected, string activeDirectory)
    {
        var current = Resolve(selected, activeDirectory, forDeletion: true);
        var files = current.Files.ToArray();

        var trash = Directory.CreateDirectory(Path.Combine(Path.GetFullPath(activeDirectory), TrashFolder));
        if (trash.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new CharacterFileException("回收目录是链接，已取消删除。");

        var target = trash.CreateSubdirectory($"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}").FullName;
        var moved = new Stack<(string Source, string Destination)>();
        try
        {
            foreach (var file in files)
            {
                var destination = Path.Combine(target, Path.GetFileName(file));
                File.Move(file, destination);
                moved.Push((file, destination));
            }
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                foreach (var file in moved)
                    File.Move(file.Destination, file.Source);
            }
            catch (Exception restoreError) when (restoreError is IOException or UnauthorizedAccessException)
            {
                throw new CharacterFileException($"未能完整还原，请检查当前目录及回收目录：{target}", restoreError);
            }
            // Never recursively remove a directory that might contain recoverable files.
            try { Directory.Delete(target); }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException) { }
            throw new CharacterFileException("删除未完成，已保留原文件。请关闭占用文件的程序后重试。", ex);
        }
    }

    public CopyResult ImportCharacter(
        string plrPath,
        string? tplrPath,
        string destinationDirectory,
        string? newName = null)
    {
        FileOperations.RequireGameClosed(_running);
        EnsurePlayerSource(plrPath);
        if (string.IsNullOrWhiteSpace(tplrPath))
            tplrPath = null;
        if (tplrPath is not null)
        {
            if (!File.Exists(tplrPath))
                throw new FileNotFoundException("找不到选择的 .tplr 文件。", tplrPath);
            if (!Path.GetExtension(tplrPath).Equals(".tplr", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("附加文件必须是 .tplr 文件。", nameof(tplrPath));
        }

        return CopyFilesToDirectory(plrPath, tplrPath, destinationDirectory,
            string.IsNullOrWhiteSpace(newName) ? null : ValidateCharacterName(newName));
    }

    private CopyResult CopyFilesToDirectory(
        string plrPath,
        string? tplrPath,
        string destinationDirectory,
        string? newName,
        CharacterFilePair? snapshot = null)
    {
        if (!Directory.Exists(destinationDirectory))
            throw new DirectoryNotFoundException($"目标角色目录不存在：{destinationDirectory}");

        var safeName = newName ?? Path.GetFileNameWithoutExtension(plrPath);
        if (string.IsNullOrWhiteSpace(safeName))
            throw new ArgumentException("请为角色文件指定新名字。");
        var newPlrPath = Path.Combine(destinationDirectory, safeName + ".plr");
        var companionPath = Path.Combine(destinationDirectory, safeName + ".tplr");
        var newTplrPath = tplrPath is null ? null : companionPath;

        if (File.Exists(newPlrPath) || File.Exists(companionPath))
            throw new CharacterFileException($"目标目录中已有“{safeName}”的角色文件，未覆盖任何文件。");

        var sourceBytes = PlayerFileFormat.ReadFile(plrPath);
        if (snapshot is not null && Hash(sourceBytes) != snapshot.PlayerHash) throw Changed();
        using var modFile = tplrPath is null ? null : FileOperations.OpenSource(tplrPath);
        if (modFile is not null && snapshot is not null)
        {
            if (Convert.ToHexString(SHA256.HashData(modFile)) != snapshot.ModHash) throw Changed();
            modFile.Position = 0;
        }
        var playerName = newName ?? PlayerFileFormat.ReadPlayerName(sourceBytes);
        if (Scan(destinationDirectory).Any(entry => string.Equals(entry.PlayerName, playerName, StringComparison.OrdinalIgnoreCase)))
            throw new CharacterFileException($"目标目录中已有游戏内名字为“{playerName}”的角色，请使用其他名字。");

        var token = Guid.NewGuid().ToString("N");
        var temporaryPlrPath = newPlrPath + "." + token + ".tmp";
        var temporaryTplrPath = newTplrPath is null ? null : newTplrPath + "." + token + ".tmp";
        var movedPlr = false;
        var movedTplr = false;

        try
        {
            var copiedBytes = newName is null ? sourceBytes : PlayerFileFormat.RewritePlayerName(sourceBytes, newName);
            File.WriteAllBytes(temporaryPlrPath, copiedBytes);

            // Publish the player last so it only becomes visible after its mod data is in place.
            if (modFile is not null && temporaryTplrPath is not null && newTplrPath is not null)
            {
                using (var output = File.Open(temporaryTplrPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    modFile.CopyTo(output);
                File.Move(temporaryTplrPath, newTplrPath);
                movedTplr = true;
            }
            else if (File.Exists(companionPath))
                throw new CharacterFileException("目标目录中出现了同名 .tplr，请刷新后重试。");

            File.Move(temporaryPlrPath, newPlrPath);
            movedPlr = true;
            return new CopyResult(safeName, newPlrPath, newTplrPath, movedTplr);
        }
        catch
        {
            TryDelete(temporaryPlrPath);
            if (temporaryTplrPath is not null)
                TryDelete(temporaryTplrPath);
            if (movedPlr)
                TryDelete(newPlrPath);
            if (movedTplr && newTplrPath is not null)
                TryDelete(newTplrPath);
            throw;
        }
    }

    private static void EnsurePlayerSource(string? plrPath)
    {
        if (string.IsNullOrWhiteSpace(plrPath) || !File.Exists(plrPath))
            throw new InvalidOperationException("选中的角色缺少 .plr 文件，无法继续操作。");
        if (!Path.GetExtension(plrPath).Equals(".plr", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("角色本体必须是 .plr 文件。", nameof(plrPath));
    }

    public static string ValidateCharacterName(string? newName) => CharacterName.Validate(newName);

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Cleanup is best effort; the original exception is more useful to the caller.
        }
    }
}
