using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Folienheld;

/// Ein Gegenüber, das seinen Schlüssel bewiesen hat, und wie es sich vorstellt. `Peer` fehlt beim Koppeln, `Secret` kennen nur diese beiden.
sealed record Contact(Link Link, Hello Hello, Pairing? Peer, byte[] Secret);

/// Die ersten beiden Nachrichten, bevor die Verschlüsselung steht:
///   Rechner → Handy: „FH“, Format, Anlass, Länge (2 Byte), Noise 1. Inhalt: je bekanntem Handy eine Kennung, beim Koppeln nichts.
///   Handy → Rechner: Nummer der passenden Kennung (beim Koppeln 1), Länge (2 Byte), Noise 2. Inhalt: Hello.
///                    Oder nur 0 „kenne ich nicht“, oder 255 „anderes Format“. Beides ist unbewiesen, deshalb löscht niemand darauf etwas.
///   Rechner → Handy: Hello, schon über `Link`. Erst damit ist auch dem Handy bewiesen, dass der Rechner jetzt da ist und niemand eine
///                    alte Nachricht wiederholt. Der Rechner schickt es nur einem Handy, dem ersten.
static class Greeting
{
    const byte Format = 1, Known = 0, Pairing = 1, Unknown = 0, OtherFormat = 255;
    const int MaxPeers = 100, MaxSize = 2048;

    static string Pattern(bool pairing) => $"Noise_{(pairing ? "KN" : "NN")}psk2_P256_AESGCM_SHA256";

    /// Rechner: fragt ein Handy, bis zur zweiten Nachricht. null: Es kennt uns nicht.
    public static async Task<Contact?> Ask(Wire wire, IReadOnlyList<Pairing> known, PairingCode? code, CancellationToken ct)
    {
        byte[] head = [(byte)'F', (byte)'H', Format, code is null ? Known : Pairing];
        var noise = new Handshake(Pattern(code is not null), head, mine: code?.Key);
        var fresh = KeyPair.New();
        await wire.Output.WriteAsync((byte[])[.. head, .. Sized(noise.First(fresh, [.. known.Take(MaxPeers).SelectMany(p => Secrets.Tag(p.Secret, fresh.Public))]))], ct);
        int answer = (await Read(wire, 1, ct))[0];
        if (answer == Unknown) return null;
        if (answer == OtherFormat) throw new InvalidDataException("anderes Format");
        var peer = code is null ? known[answer - 1] : null;
        var hello = Message.Decode(noise.ReadSecond(Secrets.Psk(peer?.Secret ?? code!.Secret), await ReadSized(wire, ct))) as Hello ?? throw new InvalidDataException("kein Hello");
        var (toPhone, toComputer, secret) = noise.Split();
        return new(new(wire, toPhone, toComputer, computer: true), hello, peer, secret);
    }

    /// Handy: beantwortet die Frage eines Rechners und wartet auf sein Hello. null: unbekannt oder etwas ganz anderes.
    public static async Task<Contact?> Answer(Wire wire, IReadOnlyList<Pairing> known, PairingCode? code, Func<Pairing?, Hello> me, CancellationToken ct)
    {
        var head = await Read(wire, 4, ct);
        if (head[0] != 'F' || head[1] != 'H') return null;
        var first = await ReadSized(wire, ct);
        async Task<Contact?> Refuse(byte why)
        {
            await wire.Output.WriteAsync((byte[])[why], ct);
            return null;
        }
        if (head[2] != Format) return await Refuse(OtherFormat);

        var pairing = head[3] == Pairing;
        if (pairing && code is null) return await Refuse(Unknown);
        var noise = new Handshake(Pattern(pairing), head, theirs: pairing ? code!.Public : null);
        Pairing? peer = null;
        byte number = 1;
        try
        {
            var tags = noise.ReadFirst(first);   // beim Koppeln misslingt das, wenn der Rechner nicht der aus dem QR-Code ist
            if (!pairing)
            {
                var asking = first[..KeyPair.Size];
                (peer, number) = (from p in known let tag = Secrets.Tag(p.Secret, asking)
                                  from i in Enumerable.Range(0, Math.Min(tags.Length / Secrets.TagSize, MaxPeers))
                                  where CryptographicOperations.FixedTimeEquals(tag, tags.AsSpan(i * Secrets.TagSize, Secrets.TagSize))
                                  select (p, (byte)(i + 1))).FirstOrDefault();
                if (peer is null) return await Refuse(Unknown);
            }
        }
        catch (CryptographicException) { return await Refuse(Unknown); }
        await wire.Output.WriteAsync((byte[])[number, .. Sized(noise.Second(KeyPair.New(), Secrets.Psk(peer?.Secret ?? code!.Secret), me(peer).Encode()))], ct);
        var (toPhone, toComputer, secret) = noise.Split();
        var link = new Link(wire, toComputer, toPhone, computer: false);
        return new(link, await link.Hear(ct) as Hello ?? throw new InvalidDataException("kein Hello"), peer, secret);
    }

    static byte[] Sized(byte[] content) => [(byte)(content.Length >> 8), (byte)content.Length, .. content];

    static async Task<byte[]> ReadSized(Wire wire, CancellationToken ct)
    {
        int size = BinaryPrimitives.ReadUInt16BigEndian(await Read(wire, 2, ct));
        return size <= MaxSize ? await Read(wire, size, ct) : throw new InvalidDataException("zu groß");
    }

    static async Task<byte[]> Read(Wire wire, int size, CancellationToken ct)
    {
        var data = new byte[size];
        await wire.Input.ReadExactlyAsync(data, ct);
        return data;
    }
}
