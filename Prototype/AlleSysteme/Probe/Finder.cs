using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Probe;

public static class Finder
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
    /// Endet kurz nach der ersten Antwort. `Error` nennt den Grund, falls das System das Fragen verbietet.
    public static async Task<(List<IPAddress> Found, string? Error)> Browse(TimeSpan wait, CancellationToken ct = default)
    {
        var found = new HashSet<IPAddress>();
        string? error = null;
        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct);
        end.CancelAfter(wait);
        await Task.WhenAll(Networks().Select(async network =>
        {
            using var udp = new UdpClient(new IPEndPoint(network.Address, 0));
            async Task Ask()   // immer wieder: Rundrufe gehen im WLAN leicht verloren
            {
                while (true) { await udp.SendAsync(Query, Everyone, end.Token); await Task.Delay(300, end.Token); }
            }
            async Task Listen()
            {
                while (true)
                {
                    var answer = await udp.ReceiveAsync(end.Token);
                    if (Addresses(answer.Buffer) is not { } addresses) continue;
                    lock (found) { found.UnionWith(addresses); found.Add(answer.RemoteEndPoint.Address); }
                    end.CancelAfter(150);
                }
            }
            try
            {
                udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, network.Address.GetAddressBytes());
                await await Task.WhenAny(Ask(), Listen());
            }
            catch (OperationCanceledException) { }   // Zeit um
            catch (SocketException e) { error = e.Message; }
        }));
        return ([.. found], error);
    }

    static readonly IPEndPoint Everyone = new(IPAddress.Parse("224.0.0.251"), 5353);
    // Frage nach _fh-probe._tcp.local, Typ PTR, Klasse IN mit Bitte um direkte Antwort (RFC 6762, 5.4)
    static readonly byte[] Query = [0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 9, .. "_fh-probe"u8, 4, .. "_tcp"u8, 5, .. "local"u8, 0, 0, 12, 0x80, 1];

    /// Alle IPv4-Adressen aus einer Antwort, die unseren Dienst nennt; sonst null.
    public static List<IPAddress>? Addresses(byte[] p)
    {
        try
        {
            if ((p[2] & 0x80) == 0 || p.AsSpan().IndexOf("_fh-probe"u8) < 0) return null;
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
