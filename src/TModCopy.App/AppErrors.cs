using TModCopy.Core;

namespace TModCopy.App;

internal static class AppErrors
{
    internal static bool IsExpected(Exception ex) => ex is ArgumentException or InvalidDataException or IOException
        or UnauthorizedAccessException or InvalidOperationException or NotSupportedException;

    internal static string Describe(Exception ex) => ex switch
    {
        CharacterFileException or CharacterNameException => ex.Message,
        InvalidDataException when ex.Data["TModCopy"] is string reason => reason,
        InvalidDataException => "无法识别角色文件，请检查版本和文件完整性。",
        UnauthorizedAccessException => "没有读写权限，请检查文件夹权限和文件的只读属性。",
        DirectoryNotFoundException => "请选择有效的 Players 目录。",
        FileNotFoundException => "找不到角色文件，请刷新列表后重试。",
        PathTooLongException => "文件路径过长，请缩短路径或角色名。",
        IOException io when (io.HResult & 0xffff) is 32 or 33 => "角色文件正被占用，请关闭占用文件的程序后重试。",
        IOException => "无法读写角色文件，请检查文件占用、目标目录和磁盘空间。",
        ArgumentException or NotSupportedException => "请检查角色名、文件类型和目录路径。",
        _ => "无法完成操作，请刷新列表后重试。"
    };

    internal static bool WriteLog(Exception ex, string localDirectory)
    {
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(localDirectory, "logs"));
            var file = Path.Combine(folder.FullName, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log");
            File.WriteAllText(file, $"{DateTimeOffset.Now:O}{Environment.NewLine}{ex}");
            return true;
        }
        catch { return false; } // Reporting a fatal error must not recurse if the disk is unavailable.
    }

    internal static void Report(Exception ex)
    {
        var logged = WriteLog(ex, SettingsStore.LocalDirectory);
        MessageBox.Show("程序遇到异常，请检查文件状态并重新启动。" +
            (logged ? "\n错误日志已保存到 %LOCALAPPDATA%\\TModCopy\\logs。" : "\n无法保存错误日志。"),
            "角色复制工具", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
