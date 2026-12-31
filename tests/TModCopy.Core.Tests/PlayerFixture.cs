using System.Security.Cryptography;
using System.Text;

internal static class PlayerFixture
{
    // Hand-authored 326 header, 20 bytes of metadata, UTF-8 "A星" and a short dummy body.
    // No real player bytes. Independent of the BinaryWriter fixture implementation below.
    public static byte[] FrozenHeaderSample() => HeaderSample("0441E6989F");

    // The declared three-byte name ends halfway through 星, leaving the body intact.
    public static byte[] TruncatedNameSample() => HeaderSample("0341E698");

    public static byte[] MissingBodySample() => HeaderSample("0141", "");
    public static byte[] InvalidLengthSample() => HeaderSample("FFFFFFFF07");

    private static byte[] HeaderSample(string nameField, string body = "00000000000000000001020304")
    {
        var header = Convert.FromHexString("46010000" + "72656C6F67696303" + "01000000" + "0000000000000000" +
            nameField + body);
        using var aes = Aes.Create();
        aes.Key = Encoding.Unicode.GetBytes("h3y_gUyZ");
        return aes.EncryptCbc(header, aes.Key);
    }

    public static void WriteSyntheticPlayer(string path, string name, byte[] tail, int version = 279, byte fileType = 3)
    {
        using var aes = Aes.Create();
        var key = Encoding.Unicode.GetBytes("h3y_gUyZ");
        using var output = File.Create(path);
        using var crypto = new CryptoStream(output, aes.CreateEncryptor(key, key), CryptoStreamMode.Write);
        using var writer = new BinaryWriter(crypto);
        writer.Write(version);
        if (version >= 135)
        {
            writer.Write("relogic"u8);
            writer.Write(fileType);
            writer.Write(27u);
            writer.Write(1UL);
        }
        writer.Write(name);
        writer.Write((byte)0);
        writer.Write(123456789L);
        writer.Write(tail);
    }
}
