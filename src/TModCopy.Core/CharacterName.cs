using System.Text;

namespace TModCopy.Core;

public static class CharacterName
{
    public const int MaxLength = 20;

    public static string Validate(string? input)
    {
        if (input?.Any(char.IsControl) == true)
            throw new CharacterNameException("角色名不能包含控制字符。");
        var name = input?.Trim() ?? string.Empty;
        if (name.Length == 0)
            throw new CharacterNameException("角色名不能为空。");

        var count = 0;
        for (var i = 0; i < name.Length;)
        {
            if (!Rune.TryGetRuneAt(name, i, out var rune))
                throw new CharacterNameException("角色名含有不完整的 Unicode 字符，请重新输入。");
            i += rune.Utf16SequenceLength;
            if (++count > MaxLength)
                throw new CharacterNameException($"角色名最多 {MaxLength} 个字符。");
        }
        if (name.EndsWith('.'))
            throw new CharacterNameException("角色名不能以英文句点结尾。");
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new CharacterNameException("角色名包含 Windows 文件名不允许的字符。");

        var device = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (device is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            (device.Length == 4 && device[..3] is "COM" or "LPT" && device[3] is >= '1' and <= '9' or '¹' or '²' or '³'))
            throw new CharacterNameException("角色名不能使用 Windows 保留设备名。");
        return name;
    }
}

public sealed class CharacterNameException(string message) : ArgumentException(message);
