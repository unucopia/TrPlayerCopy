using System.Security.Cryptography;
using System.Text;

namespace TModCopy.Core;

public static class PlayerFileFormat
{
    public const int HighestVerifiedVersion = 326;
    public const int MaxFileBytes = 64 * 1024 * 1024;
    private static InvalidDataException Invalid(string reason, Exception? inner = null, bool damaged = false) =>
        new(reason, inner) { Data = { ["TModCopy"] = reason, [nameof(IsDamaged)] = damaged } };
    internal static bool IsDamaged(InvalidDataException error) => error.Data[nameof(IsDamaged)] is true;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly byte[] EncryptionKey = Encoding.Unicode.GetBytes("h3y_gUyZ");

    public static string ReadPlayerName(byte[] encryptedData) => ReadNameField(Decrypt(encryptedData)).Name;

    public static byte[] ReadFile(string path)
    {
        using var file = FileOperations.OpenSource(path);
        // Check length on the same handle, before allocating the buffer.
        var length = file.Length;
        CheckSize(length);
        var bytes = new byte[(int)length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static void CheckSize(long length)
    {
        if (length > MaxFileBytes)
            throw Invalid(".plr 文件超过 64 MiB，已停止读取或写入。");
    }

    public static byte[] RewritePlayerName(byte[] encryptedData, string newName)
    {
        newName = CharacterName.Validate(newName);
        var data = Decrypt(encryptedData);
        var field = ReadNameField(data);
        using var output = new MemoryStream(data.Length + 64);
        using var writer = new BinaryWriter(output, Utf8, leaveOpen: true);
        writer.Write(data, 0, field.Start);
        writer.Write(newName);
        writer.Write(data, field.End, data.Length - field.End);
        writer.Flush();

        using var aes = Aes.Create();
        aes.Key = EncryptionKey;
        var rewritten = aes.EncryptCbc(output.GetBuffer().AsSpan(0, (int)output.Length), EncryptionKey);
        VerifyPlayerName(rewritten, newName);
        return rewritten;
    }

    internal static void VerifyPlayerName(byte[] data, string expected)
    {
        if (!string.Equals(ReadPlayerName(data), expected, StringComparison.Ordinal))
            throw Invalid("角色改名后校验失败，未写入任何文件。");
    }

    private static byte[] Decrypt(byte[] encryptedData)
    {
        ArgumentNullException.ThrowIfNull(encryptedData);
        CheckSize(encryptedData.Length);
        try
        {
            using var aes = Aes.Create();
            aes.Key = EncryptionKey;
            return aes.DecryptCbc(encryptedData, EncryptionKey);
        }
        catch (CryptographicException ex)
        {
            throw Invalid("无法读取 .plr，请检查角色文件是否完整。", ex, damaged: true);
        }
    }

    private static (int Start, int End, string Name) ReadNameField(byte[] data)
    {
        using var stream = new MemoryStream(data, writable: false);
        using var reader = new BinaryReader(stream, Utf8);
        try
        {
            var version = reader.ReadInt32();
            if (version <= 0)
                throw Invalid(".plr 版本号无效。");
            if (version > HighestVerifiedVersion)
                throw Invalid($".plr 版本 {version} 超过已验证的最高版本 {HighestVerifiedVersion}，已停止操作。");

            // Since release 135: 7-byte signature, player type, revision and file flags.
            if (version >= 135)
            {
                if (!reader.ReadBytes(7).AsSpan().SequenceEqual("relogic"u8) || reader.ReadByte() != 3)
                    throw Invalid("无法识别 .plr 角色文件头，已停止操作。", damaged: true);
                reader.ReadUInt32();
                reader.ReadUInt64();
            }

            var start = (int)stream.Position;
            var byteCount = reader.Read7BitEncodedInt();
            var offset = (int)stream.Position;
            if (byteCount <= 0 || byteCount >= data.Length - offset)
                throw Invalid(".plr 角色名长度无效或缺少角色数据。", damaged: true);
            // Decode the entire field as one unit. BinaryReader.ReadString can drop a partial final UTF-8 sequence.
            var name = Utf8.GetString(data, offset, byteCount);
            if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl))
                throw Invalid(".plr 角色名或角色数据无效。", damaged: true);
            return (start, offset + byteCount, name);
        }
        catch (Exception ex) when (ex is IOException or FormatException or DecoderFallbackException)
        {
            throw Invalid(".plr 文件损坏或角色名格式无效。", ex, damaged: true);
        }
    }
}
