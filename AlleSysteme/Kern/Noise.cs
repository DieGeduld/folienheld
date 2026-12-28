using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Folienheld;

/// Ein Schlüsselpaar für den Schlüsseltausch. `Agree` berechnet mit dem öffentlichen Schlüssel der Gegenseite das gemeinsame Geheimnis.
sealed record KeyPair(byte[] Public, Func<byte[], byte[]> Agree)
{
    /// Länge eines öffentlichen P-256-Schlüssels: 4, X, Y (X9.63, unkomprimiert)
    public const int Size = 65;

    public static KeyPair New() => From(ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256));

    public static KeyPair From(ECDiffieHellman key)
    {
        var q = key.ExportParameters(false).Q;
        return new([4, .. q.X!, .. q.Y!], other =>
        {
            if (other.Length != Size || other[0] != 4) throw new CryptographicException("kein P-256-Schlüssel");
            // Punkte neben der Kurve lehnt das System beim Einlesen ab, die Prüfung stellt das für jedes System sicher.
            using var theirs = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = other[1..33], Y = other[33..] } });
            return key.DeriveRawSecretAgreement(theirs.PublicKey);
        });
    }
}

/// AES-256-GCM mit fortlaufender Nummer. Jede Nummer gilt einmal, deshalb fällt auf, wenn etwas fehlt, doppelt kommt oder vertauscht ist.
sealed class Cipher(byte[] key)
{
    public const int Overhead = 16;
    readonly AesGcm aes = new(key, Overhead);
    ulong number;

    public byte[] Seal(ReadOnlySpan<byte> plain, ReadOnlySpan<byte> context = default)
    {
        if (plain.IsEmpty) plain = Array.Empty<byte>();   // Zeigt „leer“ nirgendwohin, beendet Android die ganze App.
        var locked = new byte[plain.Length + Overhead];
        aes.Encrypt(Nonce(), plain, locked.AsSpan(0, plain.Length), locked.AsSpan(plain.Length), context);
        return locked;
    }

    /// Wirft CryptographicException, sobald ein einziges Bit nicht stimmt.
    public byte[] Open(ReadOnlySpan<byte> locked, ReadOnlySpan<byte> context = default)
    {
        if (locked.Length < Overhead) throw new CryptographicException("zu kurz");
        var plain = new byte[locked.Length - Overhead];
        aes.Decrypt(Nonce(), locked[..^Overhead], locked[^Overhead..], plain, context);
        return plain;
    }

    byte[] Nonce()
    {
        var nonce = new byte[12];
        BinaryPrimitives.WriteUInt64BigEndian(nonce.AsSpan(4), number++);
        return nonce;
    }
}

/// Handschlag nach Noise (noiseprotocol.org, Revision 34) mit AES-256-GCM und SHA-256, in zwei Mustern:
///   NNpsk2:  Rechner „e“, Handy „e, ee, psk“       für gekoppelte Geräte
///   KNpsk2:  Rechner „e“, Handy „e, ee, se, psk“   zum Koppeln, der QR-Code nennt vorab den Schlüssel `s` des Rechners
/// `mine` ist `s` beim Rechner, `theirs` dessen öffentlicher Teil beim Handy.
sealed class Handshake
{
    readonly KeyPair? mine;
    readonly byte[]? theirs;
    byte[] hash, chain;
    Cipher cipher = null!;
    KeyPair own = null!;
    byte[] other = null!;

    public byte[] Hash => hash;

    public Handshake(string name, byte[] prologue, KeyPair? mine = null, byte[]? theirs = null)
    {
        (this.mine, this.theirs) = (mine, theirs);
        var n = Encoding.ASCII.GetBytes(name);
        hash = chain = n.Length <= 32 ? [.. n, .. new byte[32 - n.Length]] : SHA256.HashData(n);
        MixHash(prologue);
        if ((mine?.Public ?? theirs) is { } known) MixHash(known);
    }

    /// Rechner: erste Nachricht. Ihr Inhalt ist gegen Veränderung geschützt, aber lesbar.
    public byte[] First(KeyPair e, ReadOnlySpan<byte> content)
    {
        own = e;
        MixEphemeral(e.Public);
        return [.. e.Public, .. Seal(content)];
    }

    /// Handy: liest die erste Nachricht.
    public byte[] ReadFirst(byte[] message, int keySize = KeyPair.Size)
    {
        MixEphemeral(other = message[..keySize]);
        return Open(message.AsSpan(keySize));
    }

    /// Handy: zweite Nachricht. Lesen kann sie nur, wer `psk` kennt, beim Koppeln nur der Rechner mit `s`.
    public byte[] Second(KeyPair e, byte[] psk, ReadOnlySpan<byte> content)
    {
        MixEphemeral(e.Public);
        MixKey(e.Agree(other));
        if (theirs is not null) MixKey(e.Agree(theirs));
        MixPsk(psk);
        return [.. e.Public, .. Seal(content)];
    }

    /// Rechner: liest die zweite Nachricht. Gelingt es, kennt das Handy `psk`.
    public byte[] ReadSecond(byte[] psk, byte[] message)
    {
        MixEphemeral(other = message[..own.Public.Length]);
        MixKey(own.Agree(other));
        if (mine is not null) MixKey(mine.Agree(other));
        MixPsk(psk);
        return Open(message.AsSpan(other.Length));
    }

    /// Die Schlüssel für alles Weitere und ein Geheimnis, das nur diese beiden kennen.
    public (Cipher ToPhone, Cipher ToComputer, byte[] Secret) Split()
    {
        var k = Expand([], 3);
        return (new(k[..32]), new(k[32..64]), k[64..]);
    }

    void MixHash(ReadOnlySpan<byte> data) => hash = SHA256.HashData([.. hash, .. data]);

    void MixKey(byte[] secret)
    {
        var k = Expand(secret, 2);
        (chain, cipher) = (k[..32], new(k[32..]));
    }

    void MixEphemeral(byte[] key)
    {
        MixHash(key);
        MixKey(key);   // nur in den Mustern mit psk (Abschnitt 9.2)
    }

    void MixPsk(byte[] psk)
    {
        var k = Expand(psk, 3);
        chain = k[..32];
        MixHash(k.AsSpan(32, 32));
        cipher = new(k[64..]);
    }

    byte[] Expand(byte[] secret, int count) => HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, count * 32, chain);

    byte[] Seal(ReadOnlySpan<byte> content)
    {
        var locked = cipher.Seal(content, hash);
        MixHash(locked);
        return locked;
    }

    byte[] Open(ReadOnlySpan<byte> locked)
    {
        var content = cipher.Open(locked, hash);
        MixHash(locked);
        return content;
    }
}
