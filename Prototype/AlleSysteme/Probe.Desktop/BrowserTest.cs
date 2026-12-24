using System.Net;
using System.Text;

namespace Probe.Desktop;

/// Kleine Webseite: Damit prüft jedes Handy ohne installierte App, ob das WLAN Geräte zueinander lässt.
/// Nur auf dem Mac, denn Windows blockiert eingehende Verbindungen ohne Adminrechte.
static class BrowserTest
{
    public const int Port = 47801;
    const string Page = """
        <!doctype html><html lang="de"><meta charset="utf-8"><meta name="viewport" content="width=device-width">
        <title>Folienheld-Probe</title><body style="font:20px system-ui;margin:2em">
        <h1>Klappt!</h1><p>Dieses Handy erreicht den Rechner.</p><p id="e">Laufzeit wird gemessen …</p>
        <script>
        (async () => {
          const t = [];
          for (let i = 0; i < 30; i++) { const a = performance.now(); await fetch('/ping', { cache: 'no-store' }); t.push(performance.now() - a); }
          t.sort((a, b) => a - b);
          const m = Math.round(t[15]), w = Math.round(t[28]);
          document.getElementById('e').textContent = `Laufzeit: meist ${m} ms, selten über ${w} ms.`;
          fetch(`/fertig?meist=${m}&selten=${w}`);
        })();
        </script></body></html>
        """;

    public static void Start(Action<string> log)
    {
        var http = new HttpListener { Prefixes = { $"http://*:{Port}/" } };
        try { http.Start(); }
        catch (Exception e) when (e is HttpListenerException or System.Net.Sockets.SocketException) { log($"Browser-Test nicht möglich: {e.Message}"); return; }
        _ = Serve(http, log);
    }

    static async Task Serve(HttpListener http, Action<string> log)
    {
        while (true)
        {
            var context = await http.GetContextAsync();
            try
            {
                var path = context.Request.Url?.AbsolutePath;
                if (path == "/fertig" && int.TryParse(context.Request.QueryString["meist"], out var usual) && int.TryParse(context.Request.QueryString["selten"], out var rare))
                    log($"Browser-Test: {context.Request.RemoteEndPoint.Address} erreicht den Rechner, meist {usual} ms, selten über {rare} ms");
                var body = path == "/" ? Encoding.UTF8.GetBytes(Page) : [];
                context.Response.ContentType = "text/html; charset=utf-8";
                context.Response.ContentLength64 = body.Length;
                await context.Response.OutputStream.WriteAsync(body);
                context.Response.Close();
            }
            catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException) { }   // Browser hat abgebrochen
        }
    }
}
