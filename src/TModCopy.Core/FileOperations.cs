using System.ComponentModel;
using System.Diagnostics;

namespace TModCopy.Core;

public sealed class CharacterFileException(string message, Exception? inner = null) : IOException(message, inner);

internal static class FileOperations
{
    internal static bool IsRunning(string name)
    {
        var processes = Process.GetProcessesByName(name);
        try { return processes.Length != 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    internal static void RequireGameClosed(Func<string, bool> running)
    {
        try
        {
            if (running("Terraria") || running("tModLoader"))
                throw new CharacterFileException("检测到 Terraria 或 tModLoader 正在运行。请先退出游戏，等待保存和同步完成后再操作。");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            throw new CharacterFileException("无法确认游戏是否已退出，已停止操作。请检查权限后重试。", ex);
        }
    }

    internal static bool IsSharingViolation(IOException ex) => (ex.HResult & 0xffff) is 32 or 33;

    internal static FileStream OpenSource(string path)
    {
        try { return File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
            throw new CharacterFileException("源角色文件正被占用，请关闭游戏或其他使用该文件的程序后重试。", ex);
        }
    }
}
