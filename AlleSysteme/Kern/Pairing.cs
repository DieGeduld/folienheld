using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Folienheld;

/// Ein gekoppeltes Gerät. `Secret` kennen nur die beiden. `Address` ist die letzte Adresse des Handys im WLAN.
public sealed record Pairing(Guid Id, string Name, byte[] Secret, string? Address = null);

/// Was sich ein Gerät dauerhaft merkt. Zuletzt benutzte Kopplungen stehen vorn.
sealed record Memory(Guid Me, Pairing[] Others);

/// Inhalt des QR-Codes: ein Geheimnis und der öffentliche Schlüssel des Rechners, beide für jeden Code neu.
/// Das Geheimnis beweist dem Rechner, dass das Handy den Code gesehen hat. Der Schlüssel beweist dem Handy, dass es mit dem Rechner
/// spricht, der den Code zeigt: Wer ihn am Beamer abfotografiert, hat den geheimen Teil nicht.
sealed record PairingCode(byte[] Secret, byte[] Public, KeyPair? Key = null)
{
    const string Any = "folienheld://koppeln/", Start = Any + "1/";
    const int SecretSize = 32;

    public static PairingCode New()
    {
        var key = KeyPair.New();
        return new(RandomNumberGenerator.GetBytes(SecretSize), key.Public, key);
    }

    public string Text => Start + Base64Url.EncodeToString([.. Secret, .. Public.AsSpan(1)]);

    /// Ein Code von Folienheld, den erst eine neuere App versteht
    public static bool Newer(string text) => text.StartsWith(Any, StringComparison.Ordinal) && !text.StartsWith(Start, StringComparison.Ordinal);

    /// null: kein Folienheld-Code.
    public static PairingCode? Parse(string text)
    {
        if (!text.StartsWith(Start, StringComparison.Ordinal) || !Base64Url.IsValid(text.AsSpan(Start.Length))) return null;
        var data = Base64Url.DecodeFromChars(text.AsSpan(Start.Length));
        return data.Length == SecretSize + KeyPair.Size - 1 ? new(data[..SecretSize], [4, .. data.AsSpan(SecretSize)]) : null;
    }
}

/// Ein Geheimnis dient immer nur einem Zweck, deshalb leitet sich für jeden ein eigenes ab.
static class Secrets
{
    public const int TagSize = 8;

    static byte[] Derive(byte[] secret, string purpose) => HKDF.Expand(HashAlgorithmName.SHA256, secret, 32, Encoding.UTF8.GetBytes("Folienheld " + purpose));

    public static byte[] Psk(byte[] secret) => Derive(secret, "psk");
    /// Kennung, an der nur das gekoppelte Handy seinen Rechner erkennt. Mit jedem frischen Schlüssel sieht sie anders aus.
    public static byte[] Tag(byte[] secret, byte[] freshKey) => HMACSHA256.HashData(Derive(secret, "tag"), freshKey)[..TagSize];
    /// Aus dem Ergebnis der Kopplung: das dauerhafte Geheimnis und die Zahl zum Vergleichen.
    public static byte[] Lasting(byte[] secret) => Derive(secret, "pairing");
    public static string Number(byte[] secret) => (BinaryPrimitives.ReadUInt32BigEndian(Derive(secret, "number")) % 10_000).ToString("D4");
}
