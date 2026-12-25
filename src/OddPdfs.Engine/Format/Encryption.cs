using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace OddPdfs.Engine.Format;

/// <summary>
/// Locks a file with a password: AES with 256 bits, as in PDF 2.0. Unlocking is done by PDFium, which knows all the old ways too.
/// </summary>
public sealed class Encryption
{
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    public PdfDict Dict { get; }

    /// <param name="user">Opens the file.</param>
    /// <param name="owner">Opens it with all rights. Without one, nobody has more rights than others.</param>
    /// <param name="permissions">The bits of the standard. All of them by default.</param>
    public Encryption(string user, string? owner = null, int permissions = -4)
    {
        byte[] userPassword = Prepare(user), ownerPassword = Prepare(owner ?? user);
        byte[] userSalts = RandomNumberGenerator.GetBytes(16), ownerSalts = RandomNumberGenerator.GetBytes(16);
        byte[] u = [.. Hash(userPassword, userSalts.AsSpan(0, 8), []), .. userSalts];
        byte[] ue = Wrap(Hash(userPassword, userSalts.AsSpan(8, 8), []));
        byte[] o = [.. Hash(ownerPassword, ownerSalts.AsSpan(0, 8), u), .. ownerSalts];
        byte[] oe = Wrap(Hash(ownerPassword, ownerSalts.AsSpan(8, 8), u));
        var rights = RandomNumberGenerator.GetBytes(16);
        BinaryPrimitives.WriteInt32LittleEndian(rights, permissions);
        rights.AsSpan(4, 4).Fill(0xFF);
        "Tadb"u8.CopyTo(rights.AsSpan(8));
        using var aes = Aes.Create();
        aes.Key = _key;
        Dict = new PdfDict
        {
            ["Filter"] = new PdfName("Standard"),
            ["V"] = 5L,
            ["R"] = 6L,
            ["Length"] = 256L,
            ["P"] = (long)permissions,
            ["U"] = new PdfString(u, true),
            ["UE"] = new PdfString(ue, true),
            ["O"] = new PdfString(o, true),
            ["OE"] = new PdfString(oe, true),
            ["Perms"] = new PdfString(aes.EncryptEcb(rights, PaddingMode.None), true),
            ["CF"] = new PdfDict { ["StdCF"] = new PdfDict { ["AuthEvent"] = new PdfName("DocOpen"), ["CFM"] = new PdfName("AESV3"), ["Length"] = 32L } },
            ["StmF"] = new PdfName("StdCF"),
            ["StrF"] = new PdfName("StdCF")
        };
    }

    private byte[] Wrap(byte[] with)
    {
        using var aes = Aes.Create();
        aes.Key = with;
        return aes.EncryptCbc(_key, new byte[16], PaddingMode.None);
    }

    private static byte[] Prepare(string password)
    {
        var bytes = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormKC));
        return bytes.Length > 127 ? bytes[..127] : bytes;
    }

    /// <summary>Algorithm 2.B of ISO 32000-2.</summary>
    private static byte[] Hash(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> user)
    {
        byte[] k = SHA256.HashData([.. password, .. salt, .. user]);
        using var aes = Aes.Create();
        for (int round = 0; ; round++)
        {
            byte[] once = [.. password, .. k, .. user];
            var many = new byte[once.Length * 64];
            for (int i = 0; i < 64; i++)
                once.CopyTo(many, i * once.Length);
            aes.Key = k[..16];
            var e = aes.EncryptCbc(many, k.AsSpan(16, 16), PaddingMode.None);
            int kind = e.AsSpan(0, 16).ToArray().Sum(b => b) % 3;
            k = kind switch { 0 => SHA256.HashData(e), 1 => SHA384.HashData(e), _ => SHA512.HashData(e) };
            if (round >= 63 && e[^1] <= round - 31)
                return k[..32];
        }
    }

    /// <summary>With this version every object has the same key.</summary>
    public ForObject For(int number) => new(_key);

    public sealed class ForObject(byte[] key)
    {
        public byte[] Encrypt(byte[] data)
        {
            using var aes = Aes.Create();
            aes.Key = key;
            var start = RandomNumberGenerator.GetBytes(16);
            return [.. start, .. aes.EncryptCbc(data, start, PaddingMode.PKCS7)];
        }
    }
}
