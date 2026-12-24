using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Probe;

/// Handy-Seite: wartet auf den Rechner. So herum, weil Windows ohne Adminrechte keine eingehenden Verbindungen zulässt.
public sealed class PhoneLink(string name, int port = PhoneLink.Port)
{
    public const int Port = 47800;
    TcpListener? listener;

    public bool Running => listener is not null;
    public Connection? Current { get; private set; }
    /// Beide kommen auf einem Hintergrund-Thread an.
    public event Action<Connection?>? Changed;
    public event Action<string>? Failed;
    public void Note(string text) => Failed?.Invoke(text);

    /// Auch beim Zurückkehren in die App: iOS nimmt einer schlafenden App den wartenden Anschluss weg.
    public void Start()
    {
        Stop("neu gestartet");
        var l = listener = new TcpListener(IPAddress.Any, port);   // ponytail: nur IPv4; IPv6 ergänzen, falls ein Schulnetz nur das bietet
        _ = Listen(l);
        if (Bonjour.Advertise(port) is var error and not 0) Failed?.Invoke($"Bonjour-Anmeldung: Fehler {error}");
    }

    public void Stop(string why)
    {
        listener?.Dispose();
        listener = null;
        Current?.Close(why);
    }

    /// Wartet auf den Rechner, bis Stop() kommt. Ist der Anschluss belegt oder nimmt ihn das System weg, versucht er es weiter.
    async Task Listen(TcpListener l)
    {
        while (listener == l)
        {
            try
            {
                l.Start();
                while (true) _ = Serve(await l.AcceptSocketAsync());
            }
            catch (Exception e)
            {
                if (listener != l) return;   // absichtlich gestoppt
                Failed?.Invoke($"Anschluss {port}: {e.Message}, neuer Versuch …");
                l.Stop();
                await Task.Delay(500);
            }
        }
    }

    async Task Serve(Socket socket) => await Serve(new Connection(socket));

    /// Bedient einen Rechner, der sich gleich anmeldet, auch einen über Bluetooth.
    public async Task Serve(Connection connection)
    {
        using var c = connection;
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { if (!await c.Answer(name, patience.Token)) return; }
        catch (Exception) { return; }   // Abbruch oder fremdes Programm
        Current?.Close("durch neue Verbindung ersetzt");   // der Rechner meldet sich neu: die alte Verbindung ist tot
        Current = c;
        Changed?.Invoke(c);
        await c.Run();
        if (Current == c) { Current = null; Changed?.Invoke(null); }
    }
}

/// Macht das Handy im WLAN auffindbar. Über den Systemdienst, denn eigene Multicast-Pakete verlangen auf iOS eine Sondergenehmigung.
/// Auf Android übernimmt das später der NsdManager.
static class Bonjour
{
    public const string Service = "_fh-probe";
    static nint registration;

    public static int Advertise(int port)
    {
        if (!OperatingSystem.IsIOS() && !OperatingSystem.IsMacOS()) return 0;
        if (registration != 0) DNSServiceRefDeallocate(registration);
        registration = 0;
        return DNSServiceRegister(out registration, 0, 0, null, Service + "._tcp", null, null, BinaryPrimitives.ReverseEndianness((ushort)port), 0, 0, 0, 0);
    }

    [DllImport("/usr/lib/libSystem.dylib", CharSet = CharSet.Ansi)]
    static extern int DNSServiceRegister(out nint registration, uint flags, uint network, string? name, string type, string? domain, string? host,
                                         ushort bigEndianPort, ushort textLength, nint text, nint callback, nint context);
    [DllImport("/usr/lib/libSystem.dylib")]
    static extern void DNSServiceRefDeallocate(nint registration);
}
