using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Folienheld;

/// Sucht Handys im WLAN.
static class Finder
{
    /// Eigene IPv4-Adressen mit dem Standardgateway des jeweiligen Netzes.
    public static List<(IPAddress Address, IPAddress? Gateway)> Networks() =>
        (from n in NetworkInterface.GetAllNetworkInterfaces()
         where n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
         let p = n.GetIPProperties()
         from a in p.UnicastAddresses
         where a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254.")
         select (a.Address, Gateway(p))).Distinct().ToList();

    static IPAddress? Gateway(IPInterfaceProperties p)
    {
        try { return p.GatewayAddresses.Select(g => g.Address).FirstOrDefault(g => g.AddressFamily == AddressFamily.InterNetwork && !g.Equals(IPAddress.Any)); }
        catch (PlatformNotSupportedException) { return null; }   // auf dem Handy nicht nötig
    }

    /// Bonjour-Suche von einem beliebigen Port aus: Antworten kommen direkt an diesen Port zurück.
    /// So braucht Windows keine Freigabe für eingehende Verbindungen (AllowUnicastResponseToMulticast ist dort Standard).
    /// Fragt `wait` lang immer wieder, denn Rundrufe gehen im WLAN leicht verloren, und meldet jede Adresse, die antwortet.
    public static Task Browse(IEnumerable<IPAddress> networks, TimeSpan wait, Action<IPAddress> seen, CancellationToken ct) => Task.WhenAll(networks.Select(async network =>
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct);
        end.CancelAfter(wait);
        try
        {
            using var udp = new UdpClient(new IPEndPoint(network, 0));
            udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, network.GetAddressBytes());
            async Task Ask()
            {
                while (true) { await udp.SendAsync(Query, Everyone, end.Token); await Task.Delay(300, end.Token); }
            }
            async Task Listen()
            {
                while (true)
                {
                    var answer = await udp.ReceiveAsync(end.Token);
                    if (Addresses(answer.Buffer) is { } addresses) foreach (var a in addresses.Append(answer.RemoteEndPoint.Address).Distinct()) seen(a);
                }
            }
            await await Task.WhenAny(Ask(), Listen());
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException) { }   // Zeit um. Oder Netz weg, Suche verboten: Es gibt noch andere Wege
    }));

    static readonly IPEndPoint Everyone = new(IPAddress.Parse("224.0.0.251"), 5353);
    // Frage nach _folienheld2._tcp.local, Typ PTR, Klasse IN mit Bitte um direkte Antwort (RFC 6762, 5.4)
    static readonly byte[] Query = [0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 12, .. "_folienheld2"u8, 4, .. "_tcp"u8, 5, .. "local"u8, 0, 0, 12, 0x80, 1];

    /// Alle IPv4-Adressen aus einer Antwort, die unseren Dienst nennt; sonst null.
    public static List<IPAddress>? Addresses(byte[] p)
    {
        try
        {
            if ((p[2] & 0x80) == 0 || p.AsSpan().IndexOf("_folienheld2"u8) < 0) return null;
            int at = 12;
            void SkipName()
            {
                while (p[at] != 0)
                {
                    if (p[at] >= 0xC0) { at += 2; return; }   // Verweis auf einen früheren Namen
                    at += p[at] + 1;
                }
                at++;
            }
            int Number(int i) => BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(i));
            var result = new List<IPAddress>();
            for (int q = Number(4); q > 0; q--) { SkipName(); at += 4; }
            for (int r = Number(6) + Number(8) + Number(10); r > 0; r--)
            {
                SkipName();
                int type = Number(at), length = Number(at + 8);
                at += 10;
                if (type == 1 && length == 4) result.Add(new IPAddress(p.AsSpan(at, 4)));
                at += length;
            }
            return result;
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException) { return null; }   // kaputtes Paket
    }
}
