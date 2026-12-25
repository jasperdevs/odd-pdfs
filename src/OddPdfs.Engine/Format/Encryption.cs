using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace OddPdfs.Engine.Format;

/// <summary>
/// The lock of a file. New ones are AES with 256 bits, as in PDF 2.0. One that a file has already is kept as it is, whichever
/// of the standard kinds it is, so that every password it has goes on working.
/// </summary>
public sealed class Encryption
{
    private enum Way { None, Rc4, Aes128, Aes256 }

    private readonly byte[] _key;
    private readonly Way _strings = Way.Aes256, _streams = Way.Aes256, _attachments = Way.Aes256;
    private readonly bool _locksMetadata = true;

    public PdfDict Dict { get; }

    /// <summary>The older kinds only open together with the first number of the file.</summary>
    public byte[]? Id { get; }

    /// <param name="user">Opens the file.</param>
    /// <param name="owner">Opens it with all rights. Without one, nobody has more rights than others.</param>
    /// <param name="permissions">The bits of the standard. All of them by default.</param>
    public Encryption(string user, string? owner = null, int permissions = -4)
    {
        _key = RandomNumberGenerator.GetBytes(32);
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

    private Encryption(PdfDict dict, byte[] id, byte[] key, Way strings, Way streams, Way attachments, bool locksMetadata) =>
        (Dict, Id, _key, _strings, _streams, _attachments, _locksMetadata) = (dict, id, key, strings, streams, attachments, locksMetadata);

    /// <summary>The lock that a file has, opened with one of its passwords.</summary>
    /// <param name="dict">With everything in it, and no references.</param>
    /// <returns>Null when the password is wrong, or it is a kind that is not known here.</returns>
    public static Encryption? Open(PdfDict dict, byte[] id, string? password)
    {
        int version = (int)PdfValues.Number(dict.Get("V")), revision = (int)PdfValues.Number(dict.Get("R"));
        if (!dict.IsName("Filter", "Standard") || version is not (1 or 2 or 4 or 5) || dict.Get("O") is not PdfString { Bytes.Length: >= 32 } o || dict.Get("U") is not PdfString { Bytes.Length: >= 32 } u)
            return null;
        bool locksMetadata = dict.Get("EncryptMetadata") is not false;
        var (strings, streams, length) = (Way.Rc4, Way.Rc4, version == 1 ? 5 : (int)PdfValues.Number(dict.Get("Length"), 40) / 8);
        var attachments = streams;
        if (version >= 4)
        {
            var kinds = dict.Get("CF") as PdfDict;
            Way? Of(string key)
            {
                if ((dict.Get(key) as PdfName)?.Value is not { } name || name == "Identity")
                    return Way.None;
                return ((kinds?.Get(name) as PdfDict)?.Get("CFM") as PdfName)?.Value switch { "V2" => (Way?)Way.Rc4, "AESV2" => Way.Aes128, "AESV3" => Way.Aes256, "None" => Way.None, _ => null };
            }

            if (Of("StrF") is not { } forStrings || Of("StmF") is not { } forStreams)
                return null;
            (strings, streams) = (forStrings, forStreams);
            // Some lock only what is attached.
            bool hasOwn = dict.Get("EFF") is PdfName;
            if ((hasOwn ? Of("EFF") : forStreams) is not { } forAttachments)
                return null;
            attachments = forAttachments;
            // Written in bits or in bytes, or left out.
            double said = PdfValues.Number(((dict.Get(streams == Way.None && hasOwn ? "EFF" : "StmF") as PdfName)?.Value is { } own ? kinds?.Get(own) as PdfDict : null)?.Get("Length"));
            if (said == 0)
                said = PdfValues.Number(dict.Get("Length"), 128);
            length = (int)(said <= 32 ? said : said / 8);
        }

        if (version < 5 && length is < 5 or > 16 || version == 5 != (strings == Way.Aes256 || streams == Way.Aes256 || attachments == Way.Aes256))
            return null;
        foreach (var bytes in (byte[][])[Encoding.UTF8.GetBytes(password ?? ""), Encoding.Latin1.GetBytes(password ?? ""), Prepare(password ?? "")])
        {
            var key = version == 5 ? NewKey(dict, revision, o.Bytes, u.Bytes, bytes)
                : OldKey(revision, length, o.Bytes, u.Bytes, (int)(long)PdfValues.Number(dict.Get("P")), id, locksMetadata, Pad(bytes))
                ?? OldKey(revision, length, o.Bytes, u.Bytes, (int)(long)PdfValues.Number(dict.Get("P")), id, locksMetadata, UserPassword(revision, length, o.Bytes, Pad(bytes)));
            if (key is not null)
                return new Encryption(dict, id, key, strings, streams, attachments, locksMetadata);
        }

        return null;
    }

    private static byte[]? NewKey(PdfDict dict, int revision, byte[] o, byte[] u, byte[] password)
    {
        if (o.Length < 48 || u.Length < 48 || dict.Get("OE") is not PdfString { Bytes.Length: >= 32 } oe || dict.Get("UE") is not PdfString { Bytes.Length: >= 32 } ue)
            return null;
        if (password.Length > 127)
            password = password[..127];
        byte[] HashOf(ReadOnlySpan<byte> salt, ReadOnlySpan<byte> user) => revision >= 6 ? Hash(password, salt, user) : SHA256.HashData([.. password, .. salt, .. user]);
        byte[] Unwrap(byte[] key, byte[] with)
        {
            using var aes = Aes.Create();
            aes.Key = with;
            return aes.DecryptCbc(key.AsSpan(0, 32), new byte[16], PaddingMode.None);
        }

        var all = u.AsSpan(0, 48);
        if (HashOf(o.AsSpan(32, 8), all).AsSpan().SequenceEqual(o.AsSpan(0, 32)))
            return Unwrap(oe.Bytes, HashOf(o.AsSpan(40, 8), all));
        return HashOf(u.AsSpan(32, 8), []).AsSpan().SequenceEqual(u.AsSpan(0, 32)) ? Unwrap(ue.Bytes, HashOf(u.AsSpan(40, 8), [])) : null;
    }

    private static ReadOnlySpan<byte> Filling =>
        [0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08, 0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A];

    private static byte[] Pad(byte[] password) => [.. ((byte[])[.. password, .. Filling]).AsSpan(0, 32)];

    /// <summary>Algorithms 2, 4 and 5 of the standard: the key, or null when the password is wrong.</summary>
    private static byte[]? OldKey(int revision, int length, byte[] o, byte[] u, int permissions, byte[] id, bool locksMetadata, byte[] padded)
    {
        var bits = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bits, permissions);
        byte[] key = MD5.HashData([.. padded, .. o.AsSpan(0, 32), .. bits, .. id, .. revision >= 4 && !locksMetadata ? (byte[])[255, 255, 255, 255] : []]);
        for (int i = 0; revision >= 3 && i < 50; i++)
            key = MD5.HashData(key.AsSpan(0, length));
        key = key[..length];
        if (revision < 3)
            return Rc4(key, [.. Filling]).AsSpan().SequenceEqual(u.AsSpan(0, 32)) ? key : null;
        byte[] check = MD5.HashData([.. Filling, .. id]);
        for (int i = 0; i < 20; i++)
            check = Rc4([.. key.Select(b => (byte)(b ^ i))], check);
        return check.AsSpan().SequenceEqual(u.AsSpan(0, 16)) ? key : null;
    }

    /// <summary>Algorithm 7: the password of the owner opens that of everybody else.</summary>
    private static byte[] UserPassword(int revision, int length, byte[] o, byte[] padded)
    {
        byte[] key = MD5.HashData(padded);
        for (int i = 0; revision >= 3 && i < 50; i++)
            key = MD5.HashData(key);
        key = key[..length];
        byte[] user = o[..32];
        for (int i = revision >= 3 ? 19 : 0; i >= 0; i--)
            user = Rc4([.. key.Select(b => (byte)(b ^ i))], user);
        return user;
    }

    /// <summary>Forward and back are the same.</summary>
    private static byte[] Rc4(byte[] key, byte[] data)
    {
        Span<byte> state = stackalloc byte[256];
        for (int i = 0; i < 256; i++)
            state[i] = (byte)i;
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = j + state[i] + key[i % key.Length] & 255;
            (state[i], state[j]) = (state[j], state[i]);
        }

        var result = new byte[data.Length];
        for (int k = 0, i = 0, j = 0; k < data.Length; k++)
        {
            i = i + 1 & 255;
            j = j + state[i] & 255;
            (state[i], state[j]) = (state[j], state[i]);
            result[k] = (byte)(data[k] ^ state[state[i] + state[j] & 255]);
        }

        return result;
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

    /// <summary>In the older kinds every object has a key of its own.</summary>
    public ForObject For(int number, int generation = 0) => new(this, number, generation);

    public sealed class ForObject(Encryption all, int number, int generation)
    {
        public byte[] Encrypt(byte[] text) => Do(all._strings, text, true);

        /// <param name="about">What the file says about the stream, because some are never locked.</param>
        public byte[] Encrypt(byte[] data, PdfDict about) => IsOpen(about) ? data : Do(WayOf(about), data, true);
        public byte[] Decrypt(byte[] data, PdfDict about) => IsOpen(about) ? data : Do(WayOf(about), data, false);

        /// <summary>The value with all its strings opened. Streams open themselves when they are read.</summary>
        public object? Decrypt(object? value) => value switch
        {
            PdfString text => new PdfString(Do(all._strings, text.Bytes, false), text.Hex),
            PdfArray array => new PdfArray(array.Select(Decrypt)),
            PdfDict dict => Open(dict),
            PdfStream stream => stream.Opened(Open(stream.Dict), data => Decrypt(data, stream.Dict)),
            _ => value
        };

        private PdfDict Open(PdfDict dict)
        {
            var open = new PdfDict();
            foreach (var (key, value) in dict)
                open[key] = IsSignature(dict, key) ? value : Decrypt(value);
            return open;
        }

        private Way WayOf(PdfDict about) => about.IsName("Type", "EmbeddedFile") || !about.ContainsKey("Type") && about.ContainsKey("Params") ? all._attachments : all._streams;

        private bool IsOpen(PdfDict about) =>
            about.IsName("Type", "XRef") || !all._locksMetadata && about.IsName("Type", "Metadata")
            || about.IsName("Filter", "Crypt") || about.Get("Filter") is PdfArray filters && filters.Any(filter => filter is PdfName { Value: "Crypt" });

        private byte[] Do(Way way, byte[] data, bool forward)
        {
            if (way == Way.None)
                return data;
            byte[] key = all._key;
            if (way != Way.Aes256)
            {
                byte[] about = [(byte)number, (byte)(number >> 8), (byte)(number >> 16), (byte)generation, (byte)(generation >> 8)];
                key = MD5.HashData([.. key, .. about, .. way == Way.Aes128 ? "sAlT"u8 : []])[..Math.Min(16, key.Length + 5)];
                if (way == Way.Rc4)
                    return Rc4(key, data);
            }

            using var aes = Aes.Create();
            aes.Key = key;
            if (forward)
            {
                var start = RandomNumberGenerator.GetBytes(16);
                return [.. start, .. aes.EncryptCbc(data, start, PaddingMode.PKCS7)];
            }

            // Some programs forget to fill up the end.
            int whole = (data.Length - 16) / 16 * 16;
            if (whole <= 0)
                return [];
            var open = aes.DecryptCbc(data.AsSpan(16, whole), data.AsSpan(0, 16), PaddingMode.None);
            return open[^1] is >= 1 and <= 16 and var more ? open[..^more] : open;
        }
    }

    /// <summary>What a digital signature consists of is never locked.</summary>
    internal static bool IsSignature(PdfDict dict, string key) => key == "Contents" && dict.ContainsKey("ByteRange");
}
