using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipelines;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Folienheld.Pruefung;

static partial class Checks
{
    /// 6. Kopplung, wie sie sein soll, abgelehnt, wiederholt und nur über Bluetooth
    static async Task PairingFlow()
    {
        const int port = 47910;
        using var end = new CancellationTokenSource();
        Saved p = new(), c = new();
        var phone = NewPhone(p, port, "iPhone\n\nBitte Ja drücken ");
        phone.Start();
        var computer = NewComputer(c, port, end.Token, "Klassenzimmer 12");
        Check("Unbekannter Code wird abgelehnt", !phone.Scan("https://example.org") && phone.Step == PairingStep.None && phone.Outdated == Outdated.No);
        Check("Code einer neueren Version: Die App ist zu alt", !phone.Scan("folienheld://koppeln/2/abc") && phone.Outdated == Outdated.Here);

        computer.Pair();
        await Until(() => computer.Code is not null, 1);
        var first = computer.Code!;
        await Task.Delay(700);   // der Rechner fragt schon, bevor das Handy den Code gelesen hat
        Check("Code gelesen", phone.Scan(first) && phone.Step == PairingStep.Waiting);
        var numbers = await Until(() => phone.Asking is not null && computer.Asking is not null, 5);
        Check("Beide zeigen dieselbe Zahl", numbers < 1500 && phone.Asking?.Number == computer.Asking?.Number && phone.Asking?.Number.Length == 4, $"{numbers:0} ms nach dem Lesen, {phone.Asking?.Number}");
        Check("Namen kommen bereinigt an", phone.Asking?.Name == "Klassenzimmer 12" && computer.Asking?.Name == "iPhoneBitte Ja drücken", computer.Asking?.Name ?? "");
        Check("Vor dem Bestätigen ist nichts gespeichert", p.Data is null && c.Data is null && computer.Code is null);

        computer.Answer(computer.Asking!, false);
        await Until(() => phone.Step == PairingStep.Failed && computer.Code is not null, 3);
        Check("Abgelehnt: nichts gespeichert, neuer Code", p.Data is null && c.Data is null && phone.Step == PairingStep.Failed && computer.Code != first && computer.Code is not null);
        phone.Scan(first);
        await Task.Delay(1500);
        Check("Der alte Code gilt nicht mehr", phone.Step == PairingStep.Waiting && phone.Asking is null && computer.Asking is null);

        phone.Scan(computer.Code!);
        await Until(() => phone.Asking is not null && computer.Asking is not null, 5);
        var question = computer.Asking!;
        phone.Cancel();
        await Until(() => computer.Asking is null && computer.Code is not null, 3);
        Check("Am Handy abgebrochen: Der Rechner merkt es und zeigt einen neuen Code", computer.Code is not null && phone.Step == PairingStep.None && p.Data is null && c.Data is null);

        phone.Scan(computer.Code!);
        await Until(() => phone.Asking is not null && computer.Asking is not null, 5);
        computer.Answer(question, true);
        await Task.Delay(300);
        Check("Ein später Klick auf die alte Frage bestätigt nicht die neue", computer.Asking is not null && c.Data is null && p.Data is null);
        computer.Answer(computer.Asking!, true);
        var connected = await Until(() => Together(phone, computer), 5);
        await Until(() => phone.Step == PairingStep.Done && computer.Step == PairingStep.Done, 3);
        Check("Bestätigt: gekoppelt und gleich verbunden", connected < 1500 && phone.Step == PairingStep.Done && computer.Step == PairingStep.Done && computer.Code is null, $"{connected:0} ms");
        Check("Beide haben dasselbe Geheimnis, das nicht im Code stand", phone.Known is [var a] && computer.Known is [var b] && a.Secret.SequenceEqual(b.Secret) && !a.Secret.SequenceEqual(PairingCode.Parse(first)!.Secret));

        // Noch einmal koppeln: ersetzt, nicht verdoppelt
        computer.Pair();
        await Until(() => computer.Code is not null, 1);
        phone.Scan(computer.Code!);
        await Until(() => computer.Asking is not null && phone.Asking is not null, 5);
        computer.Answer(computer.Asking!, true);
        await Until(() => computer.Step == PairingStep.Done && phone.Step == PairingStep.Done, 3);
        Check("Erneut gekoppelt: ein Eintrag, nicht zwei", phone.Known.Count == 1 && computer.Known.Count == 1 && phone.Known[0].Secret.SequenceEqual(computer.Known[0].Secret));
        await end.CancelAsync();
        await phone.Stop();

        // Neustart beider Apps
        using var again = new CancellationTokenSource();
        phone = NewPhone(p, port);
        phone.Start();
        computer = NewComputer(c, port, again.Token);
        var back = await Until(() => Together(phone, computer), 5);
        Check("Nach einem Neustart verbinden sie sich ohne Kopplung", back < 1500, $"{back:0} ms");
        phone.Forget(phone.Known[0].Id);
        await Until(() => computer.Peer is null, 2);
        await Task.Delay(1000);
        Check("Vergessen: Verbindung weg und bleibt weg", !Together(phone, computer) && phone.Known.Count == 0 && phone.Peer is null);
        await again.CancelAsync();
        await phone.Stop();

        // Ohne WLAN, nur über Bluetooth
        using var third = new CancellationTokenSource();
        (p, c) = (new(), new() { Data = Save(Guid.NewGuid(), new Pairing(Guid.NewGuid(), "altes Handy", Random(32))) });   // danach sucht der Rechner nebenher
        phone = NewPhone(p, port + 1);
        phone.Start();
        var radio = new Radio(phone);
        computer = NewComputer(c, port + 2, third.Token, radio: radio);
        computer.Pair();
        await Until(() => computer.Code is not null, 1);
        phone.Scan(computer.Code!);
        await Until(() => phone.Asking is not null && computer.Asking is not null, 8);
        phone.Cancel();
        var noticed = await Until(() => computer.Asking is null && computer.Code is not null, 5);
        Check("Über Bluetooth am Handy abgebrochen: Der Rechner merkt es gleich", noticed < 500 && computer.Known.Count == 1 && phone.Known.Count == 0, $"{noticed:0} ms");
        phone.Scan(computer.Code!);
        numbers = await Until(() => phone.Asking is not null && computer.Asking is not null, 8);
        var same = phone.Asking?.Number == computer.Asking?.Number;
        var clashes = radio.Clashes;
        await Task.Delay(2200);
        Check("Während man die Zahl vergleicht, funkt die normale Suche nicht dazwischen", radio.Clashes == clashes && computer.Asking is not null, $"{radio.Clashes - clashes} Versuche");
        computer.Answer(computer.Asking!, true);
        connected = await Until(() => Together(phone, computer), 5);
        Check("Koppeln geht auch nur über Bluetooth", same && connected < 1500 && computer.PeerRoute == Route.Bluetooth, $"Zahl nach {numbers:0} ms, verbunden {connected:0} ms nach dem Bestätigen");
        await third.CancelAsync();
        await phone.Stop();
    }

    /// 7. Der Code steht schon 20 s da, bevor ihn jemand liest
    static async Task LateScan()
    {
        const int port = 47920;
        using var end = new CancellationTokenSource();
        var phone = NewPhone(new(), port);
        phone.Start();
        var computer = NewComputer(new(), port, end.Token);
        computer.Pair();
        await Task.Delay(20_000);
        phone.Scan(computer.Code!);
        var numbers = await Until(() => phone.Asking is not null && computer.Asking is not null, 12);
        Check("Code erst nach 20 s gelesen: trotzdem zügig", numbers < 2000, $"{numbers:0} ms");
        await end.CancelAsync();
        await phone.Stop();
    }

    /// 8. Jemand hat den QR-Code am Beamer abfotografiert
    static async Task Attacks()
    {
        const int port = 47930;
        using var end = new CancellationTokenSource();
        Saved p = new(), c = new(), t = new();
        var phone = NewPhone(p, port, "Handy der Lehrkraft");
        phone.Start();
        await Until(() => !Fails(() => new TcpClient("127.0.0.1", port).Dispose()), 3);   // ein Rechner versucht es wieder, diese Prüfung ruft nur einmal an
        var computer = new Computer("Rechner", null, d => c.Data = d, port);   // läuft noch nicht
        computer.Pair();
        await Until(() => computer.Code is not null, 1);
        var photo = PairingCode.Parse(computer.Code!)!;

        // a) Der Angreifer gibt sich dem Handy gegenüber als Rechner aus. Er hat alles aus dem Code, aber nicht den geheimen Schlüssel.
        computer.StopPairing();   // der echte Rechner schweigt
        phone.Scan(photo.Text);
        async Task<string> Pretend(PairingCode code)
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port);
            var wire = Wire.From(client.Client);
            try
            {
                var contact = await Greeting.Ask(wire, [], code, new CancellationTokenSource(2000).Token);
                return contact is null ? "abgewiesen" : "Handschlag gelungen";
            }
            catch (Exception e) { return e.GetType().Name; }
        }
        var guess = await Pretend(photo with { Key = new(photo.Public, _ => Random(32)) });
        var own = await Pretend(photo with { Key = KeyPair.New() });
        Check("Falscher Rechner mit abfotografiertem Code: kommt nicht durch, erfährt nicht einmal den Namen", guess == "AuthenticationTagMismatchException" && own == "abgewiesen", $"{guess}, {own}");
        Check("Das Handy zeigt dabei keine Zahl und wartet weiter", phone.Asking is null && phone.Step == PairingStep.Waiting && p.Data is null);
        phone.Cancel();

        // Derselbe Code, zweimal benutzt: Das Handy lässt sich nur einmal darauf ein.
        var code = PairingCode.New();
        phone.Scan(code.Text);
        using (var client = new TcpClient())
        {
            await client.ConnectAsync(IPAddress.Loopback, port);
            var contact = await Greeting.Ask(Wire.From(client.Client), [], code, default);
            await contact!.Link.Say(new Hello(Guid.NewGuid(), "Rechner", 1, 1));
            await Until(() => phone.Asking is not null, 2);
            Check("Ein Code gilt am Handy nur einmal", phone.Asking?.Number == Secrets.Number(contact.Secret) && await Pretend(code) == "abgewiesen");
        }
        await Until(() => phone.Asking is null, 2);
        phone.Cancel();

        // Ein Handy springt mitten im Koppeln ab. Legte der Rechner nicht auf, bliebe der Funk für den nächsten Versuch belegt.
        using (var listener = new TcpListener(IPAddress.Loopback, port + 3))
        {
            listener.Start();
            var asked = NewComputer(new(), port + 3, end.Token);
            asked.Pair();
            using var socket = await listener.AcceptSocketAsync();
            var shy = await Greeting.Answer(Wire.From(socket), [], PairingCode.Parse(asked.Code!), _ => new(Guid.NewGuid(), "Handy", 1, 1), default);
            await shy!.Link.Decline();
            var hungUp = await Until(() => socket.Poll(0, SelectMode.SelectRead) && socket.Available == 0, 1);
            Check("Handy springt beim Koppeln ab: Der Rechner legt auf und zeigt einen neuen Code", hungUp < 1000 && await Until(() => asked.Code is not null, 1) < 1000, $"{hungUp:0} ms");
            asked.StopPairing();
        }

        // b) Ein fremdes Handy liest denselben Code und ist schneller
        var thief = NewPhone(t, port + 1, "Handy der Lehrkraft");   // nennt sich sogar genauso
        thief.Start();
        using var relay = new Relay(port + 2, port + 1);   // der Rechner erreicht zuerst nur das fremde
        var victim = NewComputer(c, port + 2, end.Token);
        victim.Pair();
        await Until(() => victim.Code is not null, 1);
        var used = victim.Code!;
        phone.Scan(used);
        thief.Scan(used);
        await Until(() => victim.Asking is not null && thief.Asking is not null, 5);
        relay.Target = port;
        await Task.Delay(1000);
        Check("Fremdes Handy war schneller: Das eigene zeigt keine Zahl", victim.Asking is not null && thief.Asking is not null && phone.Asking is null);
        victim.Answer(victim.Asking!, false);
        await Until(() => victim.Code is not null && thief.Step == PairingStep.Failed, 3);
        Check("Nach dem Ablehnen hat niemand etwas gespeichert", p.Data is null && c.Data is null && t.Data is null && victim.Code is not null && victim.Code != used);
        phone.Scan(victim.Code!);
        await Until(() => victim.Asking is not null && phone.Asking is not null, 5);
        Check("Mit dem neuen Code klappt es", victim.Asking?.Number == phone.Asking?.Number && thief.Asking is null);
        victim.Answer(victim.Asking!, true);
        await Until(() => Together(phone, victim), 5);
        Check("Und nur das richtige Handy ist gekoppelt", Together(phone, victim) && t.Data is null && victim.Known.Count == 1);

        // c) Der Angreifer hat den Code von eben und schneidet mit. Danach hilft ihm beides nicht.
        relay.Target = port + 1;
        await phone.Stop();
        await Task.Delay(1500);
        Check("Das fremde Handy kann sich später nicht als das eigene ausgeben", victim.Peer is null);
        await end.CancelAsync();
        await thief.Stop();
    }

    /// 9. App verlassen und zurückkehren, belegter Anschluss
    static async Task Reconnect()
    {
        const int port = 47940;
        using var end = new CancellationTokenSource();
        var (p, c) = Friends();
        var phone = NewPhone(p, port);
        phone.Start();
        var computer = NewComputer(c, port, end.Token);
        var first = await Until(() => Together(phone, computer), 5);
        Check("Verbunden", first < 2000, $"{first:0} ms");
        Check("Beide kennen Namen und Weg", computer.Peer?.Name == "Handy" && phone.Peer?.Name == "Rechner" && computer.PeerRoute == Route.Wlan && computer.Known[0].Address is not null);
        List<double> times = [], notices = [];
        for (var i = 0; i < 20; i++)
        {
            var stopping = phone.Stop();
            notices.Add(await Until(() => computer.Peer is null, 5));
            await stopping;
            await Task.Delay(System.Random.Shared.Next(50, 700));
            phone.Start();
            times.Add(await Until(() => Together(phone, computer), 5));
        }
        times.Sort(); notices.Sort();
        Check("20-mal zurück in die App, immer unter 1 s", times.All(t => t < 1000), $"meist {times[10]:0} ms, höchstens {times[^1]:0} ms");
        Check("Der Rechner merkt das Verlassen sofort", notices.All(t => t < 200), $"höchstens {notices[^1]:0} ms");

        await phone.Stop();
        var blocker = new TcpListener(IPAddress.Any, port);
        blocker.Start();
        phone.Start();
        await Task.Delay(700);
        blocker.Stop();
        var late = await Until(() => Together(phone, computer), 5);
        Check("Anschluss kurz belegt: Handy versucht es weiter", late < 1500, $"{late:0} ms");

        phone.Start();   // ohne Stop: darf die laufende Verbindung nicht kosten
        await Task.Delay(300);
        Check("Doppelter Start schadet nicht", Together(phone, computer));
        await end.CancelAsync();
        var bye = await Until(() => phone.Peer is null, 5);
        Check("Rechner-App beendet: Das Handy merkt es sofort", bye < 200, $"{bye:0} ms");
        await phone.Stop();
    }

    /// 10. Funkloch: Die Leitungen bleiben offen, aber nichts kommt mehr an.
    static async Task Silence()
    {
        const int port = 47950;
        using var end = new CancellationTokenSource();
        var (p, c) = Friends();
        var phone = NewPhone(p, port + 1);
        phone.Start();
        using var relay = new Relay(port, port + 1);
        var computer = NewComputer(c, port, end.Token);
        await Until(() => Together(phone, computer), 5);
        relay.Hole = true;
        var noticed = await Task.WhenAll(Until(() => computer.Peer is null, 8), Until(() => phone.Peer is null, 8));
        // Gezählt wird ab dem letzten Lebenszeichen. Vom Handy kommt nur jede Sekunde eins, der Rechner kann es also schon nach knapp 3 s merken.
        Check("Funkloch auf beiden Seiten nach rund 4 s bemerkt", noticed.All(t => t is > 2500 and < 5300), $"Rechner {noticed[0] / 1000:0.0} s, Handy {noticed[1] / 1000:0.0} s");
        Check("Solange nimmt niemand Befehle an", !await phone.Send(new Next()));
        await Task.Delay(1500);
        relay.Hole = false;
        var again = await Until(() => Together(phone, computer), 5);
        Check("Danach wieder verbunden", again < 3000, $"{again:0} ms");

        // Kurzes Loch: Der Rechner verbindet neu, bevor das Handy etwas merkt. Seine alte Verbindung darf dann nicht im Weg stehen.
        await end.CancelAsync();
        using var second = new CancellationTokenSource();
        await Until(() => phone.Peer is null, 2);
        computer = NewComputer(c, port, second.Token);
        await Until(() => Together(phone, computer), 5);
        relay.Hole = true;
        await second.CancelAsync();   // der Abschied verschwindet im Loch
        await Task.Delay(600);
        relay.Hole = false;
        var stale = phone.Peer is not null;
        using var third = new CancellationTokenSource();
        computer = NewComputer(c, port, third.Token);
        var got = 0;
        computer.Received += m => { if (m is Next) got++; };
        var replaced = await Until(() => computer.Peer is not null, 5);
        await Task.Delay(100);
        _ = phone.Send(new Next());
        await Until(() => got > 0, 2);
        Check("Neue Verbindung ersetzt eine, die das Handy noch für lebendig hält", stale && replaced < 1000 && got == 1, $"{replaced:0} ms, vorher {(stale ? "noch verbunden" : "schon getrennt")}, {got} Befehl");
        await third.CancelAsync();
        await phone.Stop();
    }

    /// 11. Bluetooth springt ein, und zurück ins WLAN geht es ohne Lücke
    static async Task Routes()
    {
        const int port = 47960;
        using var end = new CancellationTokenSource();
        var (p, c) = Friends();
        var phone = NewPhone(p, port + 1);
        phone.Start();
        using var relay = new Relay(port, 0);   // das WLAN trennt die Geräte
        var radio = new Radio(phone);
        var since = Stopwatch.GetTimestamp();
        var computer = NewComputer(c, port, end.Token, radio: radio);
        int gaps = 0, joined = 0;
        var received = new List<int>();
        var longest = TimeSpan.Zero;
        long lastAt = 0;
        computer.Received += m =>
        {
            if (m is not GoTo g) return;
            lock (received) received.Add(g.Slide);
            if (lastAt != 0 && Stopwatch.GetElapsedTime(lastAt) is var pause && pause > longest) longest = pause;
            lastAt = Stopwatch.GetTimestamp();
        };
        var slides = new List<int>();
        phone.Received += m => { if (m is State s) lock (slides) slides.Add(s.Slide); };
        await Until(() => Together(phone, computer), 8);
        var took = Stopwatch.GetElapsedTime(since).TotalSeconds;
        Check("Ohne WLAN springt Bluetooth ein", computer.PeerRoute == Route.Bluetooth && took is > 1.5 and < 3.5, $"nach {took:0.0} s, davon 1,5 s Vorsprung fürs WLAN");

        computer.Changed += () => { if (computer.Peer is null) gaps++; };
        phone.Changed += () => { if (phone.Peer is null) gaps++; };
        computer.Joined += () => joined++;
        relay.Target = port + 1;   // jetzt lässt das WLAN sie durch
        var (n, after) = (0, 0);
        var switched = Stopwatch.GetTimestamp();
        double ms = double.NaN;
        while (after < 200 && Stopwatch.GetElapsedTime(switched).TotalSeconds < 15)
        {
            await phone.Send(new GoTo(++n));
            if (n % 2 == 0) _ = computer.Send(new State(Phase.Showing, Slide: n));   // so viel, wie über Bluetooth auch durchpasst
            if (computer.PeerRoute == Route.Wlan && after++ == 0) ms = Stopwatch.GetElapsedTime(switched).TotalMilliseconds;
            await Task.Delay(4);
        }
        await Until(() => { lock (received) return received.Count >= n; }, 2);
        Check("Zurück im WLAN", computer.PeerRoute == Route.Wlan && phone.PeerRoute == Route.Wlan && joined == 1, $"{ms / 1000:0.0} s, nachdem es ging");
        Check("Ohne Lücke", gaps == 0 && longest.TotalMilliseconds < 400, $"längste Pause {longest.TotalMilliseconds:0} ms");
        lock (received) Check($"Alle {n} Befehle kamen genau einmal und in der richtigen Reihenfolge an", received.SequenceEqual(Enumerable.Range(1, n)), $"{received.Count}");
        lock (slides) Check("Der Stand auf dem Handy springt dabei nie zurück", slides.SequenceEqual(slides.Order()) && slides[^1] == n / 2 * 2);
        await end.CancelAsync();
        await phone.Stop();
    }

    /// 11b. Nur Bluetooth: App verlassen und zurückkehren, und ein Funk, der klemmt
    static async Task RadioOnly()
    {
        const int port = 48050;
        using var end = new CancellationTokenSource();
        var (p, c) = Friends();
        var phone = NewPhone(p, port);
        phone.Start();
        var radio = new Radio(phone);
        var computer = NewComputer(c, port + 1, end.Token, radio: radio);
        await Until(() => Together(phone, computer), 8);
        List<double> times = [];
        for (var i = 0; i < 5; i++)
        {
            await phone.Stop();
            await Task.Delay(System.Random.Shared.Next(300, 900));
            phone.Start();
            times.Add(await Until(() => Together(phone, computer), 20));
        }
        Check("Über Bluetooth 5-mal zurück in die App", times.All(t => t < 1500), $"höchstens {times.Max():0} ms");

        await phone.Stop();
        phone.Start();
        var (awake, _) = (radio.Findable(), phone.Stop());   // noch nicht wieder verbunden
        Check("Auffindbar nur, solange die App offen ist", awake && !radio.Findable());
        phone.Start();
        await Until(() => Together(phone, computer), 5);

        radio.Late = true;
        await phone.Stop();
        await Task.Delay(1000);   // der Rechner ist jetzt mit der schlafenden App verbunden, und die schweigt
        radio.Late = false;
        phone.Start();
        var woke = await Until(() => Together(phone, computer), 20);
        Check("Handy schläft beim Verbinden ein: Der Rechner wartet nicht lange auf Antwort", woke < 4000, $"{woke:0} ms");

        radio.Jam();
        var noticed = await Until(() => computer.Peer is null, 15);
        var back = await Until(() => Together(phone, computer), 15);
        Check("Funk klemmt: Der Rechner trennt und verbindet neu", noticed < 6000 && back < 2500, $"bemerkt nach {noticed / 1000:0.0} s, wieder da nach weiteren {back / 1000:0.0} s");
        await end.CancelAsync();
        await phone.Stop();
    }

    /// 12. Zwei gekoppelte Handys: Der Wechsel des Weges darf nicht beim anderen landen.
    static async Task OtherPhone()
    {
        const int port = 47970;
        using var end = new CancellationTokenSource();
        Guid one = Guid.NewGuid(), two = Guid.NewGuid(), pc = Guid.NewGuid();
        byte[] s1 = Random(32), s2 = Random(32);
        var iphone = NewPhone(new() { Data = Save(one, new Pairing(pc, "Rechner", s1)) }, port + 1, "iPhone");
        var ipad = NewPhone(new() { Data = Save(two, new Pairing(pc, "Rechner", s2)) }, port + 2, "iPad");
        iphone.Start(); ipad.Start();
        using var relay = new Relay(port, 0);
        var computer = NewComputer(new() { Data = Save(pc, new(one, "iPhone", s1), new(two, "iPad", s2)) }, port, end.Token, radio: new(iphone));
        await Until(() => Together(iphone, computer), 8);
        relay.Target = port + 2;   // im WLAN ist nur das iPad
        await Task.Delay(5000);
        Check("Über Bluetooth verbunden: Ein anderes Handy im WLAN drängelt sich nicht vor", computer.Peer?.Name == "iPhone" && ipad.Peer is null);
        computer.Choose(two);
        var chosen = await Until(() => computer.Peer?.Name == "iPad" && ipad.Peer is not null, 5);
        Check("Ausdrücklich gewählt: Wechsel zum anderen Handy", chosen < 1500 && await Until(() => iphone.Peer is null, 1) >= 0, $"{chosen:0} ms");
        await iphone.Stop();
        computer.Choose(one);
        await Task.Delay(1000);
        var kept = computer.Peer?.Name == "iPad";
        computer.Choose(Guid.NewGuid());   // gibt es nicht
        await ipad.Stop();
        await Until(() => computer.Peer is null, 2);
        ipad.Start();
        Check("Ist das gewählte nicht da, bleibt die laufende Verbindung", kept && await Until(() => computer.Peer?.Name == "iPad", 5) < 2000);
        await end.CancelAsync();
        await Task.WhenAll(iphone.Stop(), ipad.Stop());
    }

    /// 13. WLAN, das verbindet und dann abreißt: Danach bleibt es bei Bluetooth, statt hin und her zu springen.
    static async Task BadWlan()
    {
        const int port = 47980;
        using var end = new CancellationTokenSource();
        var (p, c) = Friends();
        var phone = NewPhone(p, port + 1);
        phone.Start();
        using var relay = new Relay(port, port + 1);
        var computer = NewComputer(c, port, end.Token, radio: new(phone));
        await Until(() => Together(phone, computer), 5);
        var before = computer.PeerRoute;
        relay.Hole = true;
        await Until(() => computer.Peer is null, 6);
        var back = await Until(() => Together(phone, computer) && computer.PeerRoute == Route.Bluetooth, 6);
        Check("WLAN reißt ab: gleich weiter über Bluetooth", before == Route.Wlan && back < 2500, $"{back / 1000:0.0} s");
        relay.Hole = false;
        await Task.Delay(8000);   // länger als ein Versuch, der noch ins Leere läuft, samt Pause
        Check("Und dabei bleibt es erst einmal, obwohl das WLAN wieder antwortet", computer.PeerRoute == Route.Bluetooth);
        await end.CancelAsync();
        await phone.Stop();
    }

    /// 14. Ein Handy, zwei Rechner
    static async Task TwoComputers()
    {
        const int port = 47990;
        using CancellationTokenSource endA = new(), endB = new();
        Guid me = Guid.NewGuid(), a = Guid.NewGuid(), b = Guid.NewGuid();
        byte[] sa = Random(32), sb = Random(32);
        var phone = NewPhone(new() { Data = Save(me, new(a, "Schule", sa), new(b, "Zuhause", sb)) }, port);
        phone.Start();
        var school = NewComputer(new() { Data = Save(a, new Pairing(me, "Handy", sa)) }, port, endA.Token, "Schule");
        await Until(() => Together(phone, school), 5);
        var losses = 0;
        phone.Changed += () => { if (phone.Peer?.Name != "Schule") losses++; };
        var diary = new ConcurrentQueue<string>();
        var home = new Computer("Zuhause", Save(b, new Pairing(me, "Handy", sb)), _ => { }, port) { Typed = IPAddress.Loopback, Bluetooth = _ => throw new IOException("Funk aus"), Log = diary.Enqueue };
        _ = home.Run(endB.Token);
        await Task.Delay(5000);   // fragt dabei mehrmals
        Check("Ein zweiter Rechner drängelt sich nicht vor", home.Peer is null && school.Peer is not null && losses == 0);
        Check("Er weiß, dass das Handy woanders ist", home.Elsewhere(me));
        Check("Was ihn aufhält, steht je einmal im Protokoll", diary.Count(l => l.Contains("anderen Rechner")) == 1 && diary.Count(l => l.Contains("Funk aus")) == 1, string.Join(" | ", diary));
        phone.Choose(b);
        var chosen = await Until(() => home.Peer is not null && phone.Peer?.Name == "Zuhause" && school.Peer is null, 5);
        Check("Am Handy gewählt: Wechsel zum anderen Rechner", chosen < 3000, $"{chosen / 1000:0.0} s");
        await endB.CancelAsync();
        var back = await Until(() => Together(phone, school), 5);
        Check("Ist der weg, übernimmt wieder der erste", back < 3000, $"{back / 1000:0.0} s");

        // Mit einem dritten koppeln, während die Verbindung zum ersten steht
        using var endC = new CancellationTokenSource();
        var third = NewComputer(new(), port, endC.Token, "Neu");
        third.Pair();
        await Until(() => third.Code is not null, 1);
        phone.Scan(third.Code!);
        await Until(() => third.Asking is not null && phone.Asking is not null, 5);
        var still = school.Peer is not null;
        third.Answer(third.Asking!, true);
        var taken = await Until(() => third.Peer is not null && phone.Peer?.Name == "Neu", 5);
        Check("Frisch gekoppelt geht vor", still && taken < 1500, $"{taken:0} ms");
        await Task.WhenAll(endA.CancelAsync(), endC.CancelAsync());
        await phone.Stop();
    }

    /// 14a. Der Bluetooth-Dienst von Windows antwortet nicht mehr, gemessen am 28.12.2026: Jeder Aufruf dort blockiert seinen Thread für immer.
    static async Task StuckRadio()
    {
        const int port = 48020;
        using CancellationTokenSource end = new(), stuck = new();
        var (p, c) = Friends();
        var phone = NewPhone(p, port);
        var turn = new SemaphoreSlim(1);
        async IAsyncEnumerable<Nearby> Scan([EnumeratorCancellation] CancellationToken ct)
        {
            await turn.WaitAsync(ct);   // immer nur eine Suche, wie in `Radio`
            stuck.Token.WaitHandle.WaitOne();
            yield break;
        }
        var computer = new Computer("Rechner", c.Data, d => c.Data = d, port) { Typed = IPAddress.Loopback, Bluetooth = Scan };
        _ = computer.Run(end.Token);
        await Task.Delay(2500);   // Bluetooth kommt erst nach 1,5 s dran
        List<double> times = [];
        for (var i = 0; i < 3; i++)
        {
            phone.Start();
            times.Add(await Until(() => Together(phone, computer), 8));
            await phone.Stop();
            await Until(() => computer.Peer is null, 5);
            await Task.Delay(2000);
        }
        Check("Bluetooth hängt: Übers WLAN verbindet er sich weiter", times.All(t => t < 4000), string.Join(", ", times.Select(t => $"{t / 1000:0.0} s")));
        await end.CancelAsync();
        await stuck.CancelAsync();
    }

    /// 14b. Dasselbe nur über Bluetooth: Verbunden mit einem Rechner, muss das Handy für den anderen erst wieder auffindbar werden.
    static async Task TwoByRadio()
    {
        const int port = 48060;
        using CancellationTokenSource endA = new(), endB = new(), endC = new();
        Guid me = Guid.NewGuid(), a = Guid.NewGuid(), b = Guid.NewGuid(), gone = Guid.NewGuid();
        byte[] sa = Random(32), sb = Random(32), sx = Random(32);
        var phone = new Phone("Handy", Save(me, new(a, "Schule", sa), new(b, "Zuhause", sb), new(gone, "Fort", sx)), _ => { }, port) { Patience = TimeSpan.FromSeconds(5) };
        phone.Start();
        var school = NewComputer(new() { Data = Save(a, new Pairing(me, "Handy", sa)) }, port + 1, endA.Token, "Schule", new(phone));
        await Until(() => Together(phone, school), 8);
        var home = NewComputer(new() { Data = Save(b, new Pairing(me, "Handy", sb)) }, port + 1, endB.Token, "Zuhause", new(phone));
        await Task.Delay(2500);
        Check("Nur Bluetooth: Ein zweiter Rechner drängelt sich nicht vor", home.Peer is null && school.Peer is not null);
        phone.Choose(b);
        var there = await Until(() => home.Peer is not null && phone.Peer?.Name == "Zuhause" && school.Peer is null, 10);
        phone.Choose(a);
        var back = await Until(() => school.Peer is not null && phone.Peer?.Name == "Schule" && home.Peer is null, 10);
        Check("Nur Bluetooth: am Handy gewählt, hin und zurück", there < 4000 && back < 4000, $"{there / 1000:0.0} s, {back / 1000:0.0} s");
        Check("Nur Bluetooth: danach nicht mehr auffindbar", !phone.Findable);

        // Der gewählte ist nicht da und taucht erst später auf.
        phone.Choose(gone);
        var open = phone.Findable && phone.Wanted == gone;
        await Until(() => phone.Wanted is null, 8);
        var late = NewComputer(new() { Data = Save(gone, new Pairing(me, "Handy", sx)) }, port + 1, endC.Token, "Fort", new(phone));
        await Task.Delay(2500);
        Check("Nur Bluetooth: Ist der gewählte nicht da, bleibt es beim jetzigen, auch wenn er später kommt", open && !phone.Findable && late.Peer is null && Together(phone, school));

        // Einen neuen koppeln, während die Verbindung zum ersten steht
        var third = NewComputer(new(), port + 1, endC.Token, "Neu", new(phone));
        third.Pair();
        await Until(() => third.Code is not null, 1);
        phone.Scan(third.Code!);
        await Until(() => third.Asking is not null && phone.Asking is not null, 10);
        if (third.Asking is { } question) third.Answer(question, true);
        var taken = await Until(() => third.Peer is not null && phone.Peer?.Name == "Neu", 10);
        Check("Nur Bluetooth: frisch gekoppelt geht vor", taken < 5000, $"{taken / 1000:0.0} s");
        await Task.WhenAll(endA.CancelAsync(), endB.CancelAsync(), endC.CancelAsync());
        await phone.Stop();
    }

    /// 14c. Reißt das WLAN ab, während ein zweiter Rechner in der Nähe ist, bleibt das Handy bei seinem.
    static async Task Hop()
    {
        const int port = 48070;
        using CancellationTokenSource endA = new(), endB = new();
        Guid me = Guid.NewGuid(), a = Guid.NewGuid(), b = Guid.NewGuid();
        byte[] sa = Random(32), sb = Random(32);
        var phone = NewPhone(new() { Data = Save(me, new(a, "Schule", sa), new(b, "Zuhause", sb)) }, port);
        phone.Start();
        using var relay = new Relay(port + 1, port);
        Radio far = new(phone) { Slow = 3000 };
        var school = NewComputer(new() { Data = Save(a, new Pairing(me, "Handy", sa)) }, port + 1, endA.Token, "Schule", far);
        await Until(() => Together(phone, school), 5);
        var home = NewComputer(new() { Data = Save(b, new Pairing(me, "Handy", sb)) }, port + 2, endB.Token, "Zuhause", new(phone));
        await Task.Delay(3000);
        var visits = 0;
        home.Changed += () => { if (home.Peer is not null) visits++; };
        relay.Hole = true;
        await Until(() => phone.Peer is null, 8);
        var back = await Until(() => Together(phone, school) && phone.Peer?.Name == "Schule", 12);
        Check("WLAN reißt ab, zweiter Rechner in der Nähe: Das Handy bleibt bei seinem", back < 8000 && visits == 0, $"nach {back / 1000:0.0} s, der andere war {visits}-mal dran");

        // Kommt der eigene nicht wieder, darf der andere.
        await phone.Stop();
        phone.Start();
        await Until(() => Together(phone, school), 12);
        far.Off = true;
        far.Jam();
        await Until(() => phone.Peer is null, 8);
        var other = await Until(() => phone.Peer?.Name == "Zuhause", 20);
        Check("Kommt der nicht wieder, übernimmt der andere", other < 13_000, $"nach {other / 1000:0.0} s");
        await Task.WhenAll(endA.CancelAsync(), endB.CancelAsync());
        await phone.Stop();
    }

    /// 17. Das Handy ist selbst der Hotspot, also das Standardgateway. Das wird selten gefragt, darf aber die anderen Wege nicht bremsen.
    static async Task Hotspot()
    {
        const int port = 48030;
        using var end = new CancellationTokenSource();
        List<(IPAddress, IPAddress?)> hotspot() => [(IPAddress.Loopback, IPAddress.Loopback)];
        Computer Start(Saved saved, int port)
        {
            var c = new Computer("Rechner", saved.Data, d => saved.Data = d, port) { Networks = hotspot };
            _ = c.Run(end.Token);
            return c;
        }
        async Task Return()
        {
            var (p, c) = Friends();
            var phone = NewPhone(p, port);
            phone.Start();
            var computer = Start(c, port);
            var first = await Until(() => Together(phone, computer), 5);
            Check("Hotspot: ohne Bonjour und ohne Adresse gefunden", first < 3000, $"{first:0} ms");   // horcht das Handy beim ersten Versuch noch nicht, kommt der nächste nach 2,5 s
            await phone.Stop();
            await Task.Delay(17_000);
            phone.Start();
            var back = await Until(() => Together(phone, computer), 12);
            Check("Hotspot: nach langer Pause zurück in der App", back < 2000, $"{back:0} ms");
            await phone.Stop();
        }
        async Task Pairing()
        {
            var phone = NewPhone(new(), port + 1);
            var computer = Start(new(), port + 1);
            computer.Pair();
            await Task.Delay(17_000);
            phone.Start();
            phone.Scan(computer.Code!);
            var numbers = await Until(() => phone.Asking is not null && computer.Asking is not null, 12);
            Check("Hotspot: koppeln, obwohl der Code schon lange dasteht", numbers < 3000, $"{numbers:0} ms");
            await phone.Stop();
        }
        await Task.WhenAll(Return(), Pairing());
        await end.CancelAsync();
    }

    /// 18. So sieht es im normalen WLAN aus: keine eingetippte Adresse, kein Bluetooth, nur die echte Suche. Auf dem Mac meldet der
    /// Systemdienst das Handy, unter Windows antwortet `AnswerBonjour` an seiner Stelle.
    static async Task RealBonjour()
    {
        const int port = 48040;
        if (Finder.Networks().Count == 0) { print("– Bonjour nicht geprüft: Der Rechner ist in keinem Netz."); return; }
        using var answering = new CancellationTokenSource();
        if (OperatingSystem.IsWindows()) _ = AnswerBonjour(answering.Token);
        var what = OperatingSystem.IsWindows() ? "Bonjour-Suche mit nachgebauter Antwort" : "Echte Bonjour-Suche";
        var end = new CancellationTokenSource();
        Saved p = new(), c = new();
        var phone = NewPhone(p, port);
        phone.Start();
        Computer Start()
        {
            var computer = new Computer("Rechner", c.Data, d => c.Data = d, port) { Networks = () => [.. Finder.Networks().Select(n => (n.Address, (IPAddress?)null))] };
            _ = computer.Run(end.Token);
            return computer;
        }
        var computer = Start();
        computer.Pair();
        await Until(() => computer.Code is not null, 1);
        await Task.Delay(1500);
        phone.Scan(computer.Code!);
        var numbers = await Until(() => phone.Asking is not null && computer.Asking is not null, 8);
        if (computer.Asking is { } question) computer.Answer(question, true);
        var connected = await Until(() => Together(phone, computer), 8);
        Check($"{what}: koppeln und verbinden, ohne eine Adresse zu kennen", numbers < 3000 && connected < 1500, $"Zahl nach {numbers:0} ms, verbunden {connected:0} ms nach dem Bestätigen, {computer.Peer?.Address}");

        // Handy mit neuer Adresse: Die gemerkte hilft nicht mehr.
        List<double> times = [];
        for (var i = 0; i < 5; i++)
        {
            await phone.Stop();
            await Until(() => computer.Peer is null, 2);
            await end.CancelAsync();
            end = new();
            var memory = JsonSerializer.Deserialize(c.Data!, Json.Default.Memory)!;
            c.Data = Save(memory.Me, memory.Others[0] with { Address = null });
            computer = Start();
            phone.Start();
            times.Add(await Until(() => Together(phone, computer), 8));
        }
        times.Sort();
        Check($"{what}: 5-mal neu gefunden", times.All(t => t < 3000), $"meist {times[2]:0} ms, höchstens {times[^1]:0} ms");
        await end.CancelAsync();
        await phone.Stop();
        await answering.CancelAsync();
    }

    static async Task AnswerBonjour(CancellationToken ct)
    {
        using var udp = new UdpClient { ExclusiveAddressUse = false };
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);   // Windows sucht selbst über diesen Anschluss
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, 5353));
        foreach (var (address, _) in Finder.Networks()) udp.JoinMulticastGroup(IPAddress.Parse("224.0.0.251"), address);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var asked = await udp.ReceiveAsync(ct);
                if ((asked.Buffer[2] & 0x80) == 0 && asked.Buffer.AsSpan().IndexOf("_folienheld2"u8) > 0) await udp.SendAsync(Reply(asked.RemoteEndPoint.Address), asked.RemoteEndPoint, ct);
            }
            catch (SocketException) { }   // Windows meldet hier, dass der Fragende schon weg ist
        }
    }

    /// 16. Die Apps rufen alles vom Thread der Oberfläche auf. Darauf darf danach nichts mehr laufen, sonst ruckelt sie, oder beide warten
    /// aufeinander: Beim Wechsel in den Hintergrund hält iOS diesen Thread an, bis Stop() fertig ist.
    static async Task SurfaceThread()
    {
        const int port = 48010;
        using var end = new CancellationTokenSource();
        var trap = new Trap();
        T On<T>(Func<T> call)
        {
            SynchronizationContext.SetSynchronizationContext(trap);
            try { return call(); } finally { SynchronizationContext.SetSynchronizationContext(null); }
        }
        var phone = NewPhone(new(), port);
        On(() => { phone.Start(); return 0; });
        var computer = On(() => { var c = NewComputer(new(), port, end.Token, radio: new(phone)); c.Pair(); return c; });
        await Until(() => computer.Code is not null, 1);
        On(() => phone.Scan(computer.Code!));
        await Until(() => phone.Asking is not null && computer.Asking is not null, 5);
        On(() => { computer.Answer(computer.Asking!, true); return 0; });
        await Until(() => Together(phone, computer), 5);
        var sent = On(() => phone.Send(new Next()));
        var ok = Together(phone, computer) && await sent;
        var stopped = On(() => phone.Stop().Wait(2000));
        await Until(() => computer.Peer is null, 2);
        await end.CancelAsync();
        Check("Vom Thread der Oberfläche gestartet, läuft dort nichts weiter", ok && stopped && trap.Posts == 0, $"{trap.Posts} Rückrufe dort");
    }

    sealed class Trap : SynchronizationContext
    {
        public int Posts;
        public override void Post(SendOrPostCallback d, object? state) => Interlocked.Increment(ref Posts);   // angehalten: Hier läuft nichts mehr
    }

    /// 15. Alte und neue App
    static async Task Versions()
    {
        const int port = 48000;
        async Task Try(int phoneVersion, int phoneOldest, int computerVersion, int computerOldest, Outdated onPhone, Outdated onComputer, int at)
        {
            using var end = new CancellationTokenSource();
            var (p, c) = Friends();
            var phone = new Phone("Handy", p.Data, d => p.Data = d, port + at) { Version = phoneVersion, Oldest = phoneOldest };
            phone.Start();
            var computer = new Computer("Rechner", c.Data, d => c.Data = d, port + at) { Typed = IPAddress.Loopback, Version = computerVersion, Oldest = computerOldest };
            _ = computer.Run(end.Token);
            await Until(() => Together(phone, computer) || phone.Outdated != Outdated.No && computer.Outdated != Outdated.No, 4);
            var ok = phone.Outdated == onPhone && computer.Outdated == onComputer && Together(phone, computer) == (onPhone == Outdated.No) && phone.Known.Count == 1 && computer.Known.Count == 1;
            Check($"Handy {phoneVersion} (ab {phoneOldest}), Rechner {computerVersion} (ab {computerOldest}): {(onPhone == Outdated.No ? "passt" : onPhone == Outdated.Here ? "Handy zu alt" : "Rechner zu alt")}", ok, $"{phone.Outdated}, {computer.Outdated}");
            await end.CancelAsync();
            await phone.Stop();
        }
        await Task.WhenAll(Try(1, 1, 3, 1, Outdated.No, Outdated.No, 0), Try(1, 1, 3, 2, Outdated.Here, Outdated.There, 1), Try(3, 2, 1, 1, Outdated.There, Outdated.Here, 2));
    }
}
