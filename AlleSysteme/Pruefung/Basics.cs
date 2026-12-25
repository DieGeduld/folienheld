using System.Diagnostics;
using System.IO.Pipelines;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Folienheld.Pruefung;

static partial class Checks
{
    /// 1. Verschlüsselung gegen die offiziellen Noise-Testdaten (github.com/haskell-cryptography/cacophony) und gegen Apples CryptoKit (gegenprobe.swift)
    static Task Noise()
    {
        // Curve25519 kann .NET nicht. Die gemeinsamen Geheimnisse sind mit CryptoKit ausgerechnet, geprüft wird alles Übrige.
        byte[] e = Bytes("ca35def5ae56cec33dc2036731ab14896bc4c75dbb07a61f879f8e3afa4c7944"), r = Bytes("95ebc60d2b1fa672c1f46a8aa265ef51bfe38e7ccb39ec5be34069f144808843"),
               s = Bytes("6bc3822a2aa7f4e6981d6538692b3cdf3e6df9eea6ed269eb41d93c22757b75a"),
               ee = Bytes("934eec08e1e6aad416990e8efcc5aca54520a3ceb2fb2d8bd54ed2bfe4129e2f"), se = Bytes("fcdc0a32be181cc1336a7d41b7058486164839d50305d030af493b38146cc156"),
               psk = Encoding.ASCII.GetBytes("This is my Austrian perspective!");
        void Official(string pattern, string hash, string[] messages)
        {
            byte[] prologue = Encoding.ASCII.GetBytes("John Galt");
            var known = pattern == "KNpsk2";
            var computer = new Handshake($"Noise_{pattern}_25519_AESGCM_SHA256", prologue, mine: known ? new(s, _ => se) : null);
            var phone = new Handshake($"Noise_{pattern}_25519_AESGCM_SHA256", prologue, theirs: known ? s : null);
            var first = computer.First(new(e, _ => ee), Encoding.UTF8.GetBytes("Ludwig von Mises"));
            var ok = Hex(first) == messages[0] && Encoding.UTF8.GetString(phone.ReadFirst(first, keySize: 32)) == "Ludwig von Mises";
            var second = phone.Second(new(r, other => other.SequenceEqual(e) ? ee : se), psk, Encoding.UTF8.GetBytes("Murray Rothbard"));
            ok &= Hex(second) == messages[1] && Encoding.UTF8.GetString(computer.ReadSecond(psk, second)) == "Murray Rothbard";
            ok &= Hex(computer.Hash) == hash && Hex(phone.Hash) == hash;
            var (toPhone, toComputer, secret) = computer.Split();
            var (toPhone2, toComputer2, secret2) = phone.Split();
            string[] texts = ["F. A. Hayek", "Carl Menger", "Jean-Baptiste Say", "Eugen Böhm von Bawerk"];
            for (var i = 0; i < 4; i++)
            {
                var (seal, open) = i % 2 == 0 ? (toPhone, toPhone2) : (toComputer2, toComputer);
                var locked = seal.Seal(Encoding.Latin1.GetBytes(texts[i]));
                ok &= Hex(locked) == messages[i + 2] && Encoding.Latin1.GetString(open.Open(locked)) == texts[i];
            }
            Check($"Offizielle Noise-Testdaten {pattern}", ok && secret.SequenceEqual(secret2));
        }
        Official("NNpsk2", "dcc300b6aeb3a6876515bb0544fd994f1427bbe1b584ecf9b1e287dcb5051734", [
            "ca35def5ae56cec33dc2036731ab14896bc4c75dbb07a61f879f8e3afa4c7944549b0edeb71a151500be4f4aed135263975b279d5fe21ece264f1ec3adc09285",
            "95ebc60d2b1fa672c1f46a8aa265ef51bfe38e7ccb39ec5be34069f14480884314c03d6656fd93f69704a6afdacfe06a8dde564c658120536e28d2d345bcef",
            "cb3f90eca42daa742e587a4b15d925bbe034272897e2854c38a22e", "34a9d00e66c653b36c0e4f095a7c52d8759673e17dd26054722900",
            "7ea762eb5a4bd9c06005e720c01c2405e2fc01539be29847b6e3ec3c575f0e46e7", "3e42cde21b6a9517beefa279a9672f32ca63f7560f6e0c4a4e62ea75b993b473dccefc228e"]);
        Official("KNpsk2", "43ad70ccf3ff0c9b720881fab3fadf7928ea57604033e5ffcb41465831d009bc", [
            "ca35def5ae56cec33dc2036731ab14896bc4c75dbb07a61f879f8e3afa4c794402ef411f5850429117c94b8c24454d4f0c414a41dd8fc2f45184d6b63ae6bae9",
            "95ebc60d2b1fa672c1f46a8aa265ef51bfe38e7ccb39ec5be34069f144808843c32071f1bdc2fbee5806429ef199550bbb0f70e7d7bd386b3aa5f9a82a996f",
            "3267ca1d065b1d2875f04470e50e6a6f6181dfda71c4c1f57c4a67", "574ed2c58e085cfac3ab0e43e12d47b5f6b1a8c6bdb160ed8a7833",
            "d90a59948cedd999271b1472a85b6d4263cf3a869e97271ce9175d5de62cb2c282", "72dc6939f74c4fc41c90693a545cb939fffb86ed83b1034f34ef92ec4ec62a32d50a1888be"]);

        // Die echten Muster mit P-256, Soll aus gegenprobe.swift
        const string first = "047667fd7333e729200191a1f7b8e07554d675f5da2abef87fa6a9cdd34454929326cb57a6485b493b064b18539263f0c606cc27bc9fe9c8d16080fc22d4e1016a",
                     second = "048bb0a55b041f96b4cffb8ff543080aa69a3b6807041ef1292effc951c6757e07b3dd0680fa31c04df960b0c52a5b3a6e6ed3f7d9a5c96048b8afdd2f2f24313e";
        void Counterpart(string pattern, string one, string two, string hash, string secret, string toPhone1, string toComputer0)
        {
            KeyPair s = Fixed("Rechner dauerhaft"), e = Fixed("Rechner einmalig"), r = Fixed("Handy einmalig");
            var key = SHA256.HashData("gemeinsam"u8);
            var known = pattern == "KNpsk2";
            var computer = new Handshake($"Noise_{pattern}_P256_AESGCM_SHA256", "FH"u8.ToArray(), mine: known ? s : null);
            var phone = new Handshake($"Noise_{pattern}_P256_AESGCM_SHA256", "FH"u8.ToArray(), theirs: known ? s.Public : null);
            var a = computer.First(e, "eins"u8);
            phone.ReadFirst(a);
            var b = phone.Second(r, key, "zwei"u8);
            var ok = Hex(a) == first + one && Hex(b) == second + two && computer.ReadSecond(key, b).AsSpan().SequenceEqual("zwei"u8);
            var (toPhone, toComputer, shared) = computer.Split();
            toPhone.Seal([]);
            ok &= Hex(computer.Hash) == hash && Hex(phone.Hash) == hash && Hex(shared) == secret && Hex(toPhone.Seal("drei"u8)) == toPhone1 && Hex(toComputer.Seal("vier"u8)) == toComputer0;
            Check($"Gegenprobe mit Apples CryptoKit, {pattern} mit P-256", ok);
        }
        Counterpart("NNpsk2", "054ab37f868187fb92214487cb49316c5693a8ec", "890319a7b0a0a80c602a7036df479688ff0cff19",
            "f4a99b61826552709a741c84d58efcd5c766df054326c607213d3a18bd05d334", "1e9c2e1e0ad03edd1cbc84c61a82bbea16c46ae801cbbe0073d86f9d368490f9",
            "c6bac02e362ee17a127be86a2677b0e92c8750ed", "cba5f27bf6c9ab7637326fad1bd21022e9d7bb35");
        Counterpart("KNpsk2", "180434529520d5803345e4094cfed036eecd21cb", "8fd37e419fe8d7c7134fa85047c83abcb15b431f",
            "2f4d7321453d2951c6cb51676223aad831426e23b66e30b943e192ec096d1c4e", "6da048ab0380affcbfc1b36e0ddc834debaea3639cc29c0ef81ea95ce23cadb7",
            "95d598e0e483e4e2812dfa0df4f8e916a4536ffe", "d0db73b68580c59d6a885d85bb673dbee379491f");

        var mine = KeyPair.New();
        var off = KeyPair.New().Public;
        off[64] ^= 1;
        Check("Punkte neben der Kurve werden abgelehnt", Fails(() => mine.Agree(off)) && Fails(() => mine.Agree(new byte[65])) && Fails(() => mine.Agree([4, .. new byte[64]])));
        Check("500 Schlüsselpaare: beide Seiten kommen auf dasselbe", Enumerable.Range(0, 500).All(_ =>
        {
            KeyPair a = KeyPair.New(), b = KeyPair.New();
            return a.Agree(b.Public) is { Length: 32 } x && x.SequenceEqual(b.Agree(a.Public));
        }));

        var code = PairingCode.New();
        var read = PairingCode.Parse(code.Text);
        Check("QR-Code gelesen, ohne den geheimen Schlüssel des Rechners", read is { Key: null } && read.Secret.SequenceEqual(code.Secret) && read.Public.SequenceEqual(code.Public), $"{code.Text.Length} Zeichen");
        Check("Andere QR-Codes abgelehnt", new[] { "", "https://example.org", "folienheld://koppeln/1/", code.Text[..^4], code.Text + "AAAA", "folienheld://koppeln/1/äöü", code.Text.Replace("/1/", "/2/") }.All(t => PairingCode.Parse(t) is null));
        return Task.CompletedTask;

        static KeyPair Fixed(string seed)
        {
            // .NET verlangt zum geheimen auch den öffentlichen Teil, aus gegenprobe.swift
            var q = Bytes(seed switch
            {
                "Rechner dauerhaft" => ServerPublic,
                "Rechner einmalig" => first[2..],
                _ => second[2..]
            });
            return KeyPair.From(ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = SHA256.HashData(Encoding.UTF8.GetBytes(seed)), Q = new() { X = q[..32], Y = q[32..] } }));
        }
    }

    const string ServerPublic = "af0a5991434dc0f62900970bc02cd95ba544bb08a1c9370f1c3c2c3cc5e62afee96830c3e69318f276065d69a062a80dfbb79e9033ff99cb54accf23a017a297";

    static string Hex(byte[] data) => Convert.ToHexStringLower(data);

    /// 2. Nachrichten und Bonjour-Antworten lesen
    static Task Messages()
    {
        Message[] all = [new Hello(Guid.NewGuid(), "Jürgens „iPhone“ 📱", 3, 2, true), new Ready(), new Paired(), new Next(), new Previous(), new GoTo(7), new StartShow(), new EndShow(),
            new Black(true), new Choose("Stunde 3.pptx"), new Laser(0.25, 1), new LaserOff(), new Mark("7b", "Mia Öztürk", -1), new Problem("PowerPoint antwortet nicht"),
            new State(Phase.Showing, "Optik", "d1", 4, 20, 1, 3, true, true)];
        Check("Jede einfache Nachricht kommt unverändert an", all.All(m => m.Equals(Message.Decode(m.Encode()))));
        Check("Auch die mit Listen und Bildern",
            Message.Decode(new NeedImages("d1", [3, 1, 2], 640).Encode()) is NeedImages { Deck: "d1", Slides: [3, 1, 2], Width: 640 }
            && Message.Decode(new State(Phase.Editing, Open: ["a", "b"]).Encode()) is State { Phase: Phase.Editing, Open: ["a", "b"], Slide: 0 }
            && Message.Decode(new Deck("d1", 2, 16 / 9.0, ["eins\nzwei", ""]).Encode()) is Deck { Count: 2, Notes: ["eins\nzwei", ""] }
            && Message.Decode(new SlideImage("d1", 9) { Jpeg = new byte[] { 0xFF, 0xD8, (byte)'{', 0, 1 } }.Encode()) is SlideImage { Slide: 9 } image && image.Jpeg.Span.SequenceEqual((byte[])[0xFF, 0xD8, (byte)'{', 0, 1])
            && Message.Decode(new Classes([new("p", "7b", 1, 2, ["Mia", ""])], new() { ["p"] = new() { ["Mia"] = 2 } }).Encode()) is Classes { Plans: [{ Name: "7b", Seats: ["Mia", ""] }] } c && c.Today["p"]["Mia"] == 2);
        static Message? Json(string text) => Message.Decode(Encoding.UTF8.GetBytes(text));
        Check("Neueres wird übergangen, Fehlendes und Müll abgelehnt",
            Json("""{"art":"zauberstab","kraft":9}""") is null
            && Json("""{"art":"goTo","slide":3,"schwung":{"a":[1,2]}}""") is GoTo { Slide: 3 }
            && Json("""{"art":"state","phase":9}""") is State { Phase: (Phase)9 }
            && new[] { """{"art":"goTo"}""", """{"art":"choose","presentation":null}""", """{"slide":3}""", "", "[]", "null", """{"art":"next" """, "\0\0" }.All(t => Json(t) is null));

        var reply = Reply(IPAddress.Parse("192.168.1.23"));
        Check("Bonjour-Antwort gelesen", Finder.Addresses(reply) is [var found] && found.ToString() == "192.168.1.23");
        Check("Abgeschnittene Antworten stürzen nicht ab", Enumerable.Range(0, reply.Length).All(n => Finder.Addresses(reply[..n]) is null or []));
        var foreign = (byte[])reply.Clone(); foreign[13] = (byte)'x';
        Check("Fremde Dienste werden übergangen", Finder.Addresses(foreign) is null);
        return Task.CompletedTask;
    }

    /// So antwortet ein Handy auf die Bonjour-Suche.
    static byte[] Reply(IPAddress phone) => [0, 0, 0x84, 0, 0, 0, 0, 1, 0, 0, 0, 1,
        12, .. "_folienheld2"u8, 4, .. "_tcp"u8, 5, .. "local"u8, 0, 0, 12, 0, 1, 0, 0, 0, 120, 0, 9, 6, .. "a1b2c3"u8, 0xC0, 12,
        6, .. "iPhone"u8, 5, .. "local"u8, 0, 0, 1, 0x80, 1, 0, 0, 0, 120, 0, 4, .. phone.GetAddressBytes()];

    /// Zwei fertig verschlüsselte Enden. `between` darf jedes Paket vom Rechner zum Handy verändern, verdoppeln, vertauschen oder schlucken.
    static (Link Computer, Link Phone) Connected(Func<byte[], IEnumerable<byte[]>>? between = null)
    {
        Pipe ab = new(), relayed = new(), ba = new();
        byte[] k1 = Random(32), k2 = Random(32);
        _ = Task.Run(async () =>
        {
            var input = ab.Reader.AsStream();
            try
            {
                while (true)
                {
                    var size = new byte[2];
                    await input.ReadExactlyAsync(size);
                    var rest = new byte[size[0] << 8 | size[1]];
                    await input.ReadExactlyAsync(rest);
                    foreach (var frame in between?.Invoke([.. size, .. rest]) ?? [[.. size, .. rest]]) await relayed.Writer.WriteAsync(frame);
                }
            }
            catch (EndOfStreamException) { relayed.Writer.Complete(); }
        });
        return (new(new(ba.Reader.AsStream(), ab.Writer.AsStream(), Route.Wlan, "a"), new(k1), new(k2), computer: true),
                new(new(relayed.Reader.AsStream(), ba.Writer.AsStream(), Route.Wlan, "b"), new(k2), new(k1), computer: false));
    }

    /// 3. Eine Verbindung für sich: Reihenfolge, Manipulation, Ende
    static async Task Links()
    {
        {
            var (computer, phone) = Connected();
            var got = new List<Message>();
            phone.Received += m => { lock (got) got.Add(m); };
            var picture = Random(1_000_000);
            var running = Task.WhenAll(computer.Run(Task.CompletedTask), phone.Run(Task.CompletedTask));
            var sent = computer.Send(new SlideImage("d", 1) { Jpeg = picture });
            for (var i = 1; i <= 50; i++) _ = computer.Send(new GoTo(i));
            Check("1 MB kommt unverändert an, Eiliges überholt es", await sent && await Until(() => { lock (got) return got.Count == 51; }, 3) > 0
                && got[..50].Select(m => ((GoTo)m).Slide).SequenceEqual(Enumerable.Range(1, 50)) && got[50] is SlideImage image && image.Jpeg.Span.SequenceEqual(picture));
            _ = computer.Send(new Next());
            await computer.Finish();
            var ends = await running;
            Check("Nach dem Abschied ist beiden Seiten klar, dass Schluss ist, und das Letzte kam noch an", ends is [End.Farewell, End.Farewell] && got[^1] is Next && !await computer.Send(new Next()));
        }
        // Ein einziges Bit im dritten Paket, an jeder Stelle einmal
        var wrong = 0;
        var frameSize = 2 + 1 + new GoTo(3).Encode().Length + Cipher.Overhead;
        await Task.WhenAll(Enumerable.Range(0, frameSize).Select(async at =>
        {
            var count = 0;
            var (computer, phone) = Connected(frame => { if (++count == 3) frame[at] ^= 1; return [frame]; });
            var got = new List<Message>();
            phone.Received += m => { lock (got) got.Add(m); };
            for (var i = 1; i <= 5; i++) _ = computer.Send(new GoTo(i));
            _ = computer.Run(Task.CompletedTask);
            var end = phone.Run(Task.CompletedTask);
            await Task.WhenAny(end, Task.Delay(at < 2 ? 1500 : 3000));   // eine falsche Länge fällt erst mit dem nächsten Paket auf
            if (!end.IsCompleted || end.Result != End.Broken || !got.SequenceEqual([new GoTo(1), new GoTo(2)])) Interlocked.Increment(ref wrong);
            computer.Close();
        }));
        Check($"Ein verändertes Bit beendet die Verbindung, egal wo ({frameSize} Stellen)", wrong == 0, $"{wrong} unbemerkt");

        async Task<bool> Tampered(Func<int, byte[], IEnumerable<byte[]>> between, int expected)
        {
            var count = 0;
            var (computer, phone) = Connected(frame => between(++count, frame));
            var got = new List<Message>();
            phone.Received += m => { lock (got) got.Add(m); };
            for (var i = 1; i <= 5; i++) _ = computer.Send(new GoTo(i));
            _ = computer.Run(Task.CompletedTask);
            var end = phone.Run(Task.CompletedTask);
            await Task.WhenAny(end, Task.Delay(3000));
            computer.Close();
            return end.IsCompleted && end.Result == End.Broken && got.SequenceEqual(Enumerable.Range(1, expected).Select(i => new GoTo(i)));
        }
        Check("Wiederholtes Paket fällt auf", await Tampered((n, f) => n == 2 ? [f, f] : [f], 2));
        Check("Verschlucktes Paket fällt auf", await Tampered((n, f) => n == 2 ? [] : [f], 1));
        byte[] kept = [];
        Check("Vertauschte Pakete fallen auf", await Tampered((n, f) => { if (n == 2) { kept = f; return []; } return n == 3 ? [f, kept] : [f]; }, 1));
        Check("Eingeschobener Müll fällt auf", await Tampered((n, f) => n == 2 ? [[0, 20, .. new byte[20]], f] : [f], 1) && await Tampered((n, f) => n == 2 ? [[0, 0], f] : [f], 1));

        {
            var (computer, phone) = Connected();
            var lasers = new List<Message>();
            computer.Received += m => { lock (lasers) lasers.Add(m); };
            _ = computer.Run(Task.CompletedTask);
            _ = phone.Run(Task.CompletedTask);
            for (var i = 0; i < 20; i++) { _ = phone.Send(new Laser(i / 20.0, 0.5)); await Task.Delay(10); }
            var off = await Until(() => { lock (lasers) return lasers[^1] is LaserOff; }, 3);   // das Handy lebt noch, schickt aber keine Punkte mehr
            Check("Laserpunkt verschwindet, wenn 1 s lang keiner mehr kommt", off is > 800 and < 1300, $"{off:0} ms");
            _ = phone.Send(new Laser(0.1, 0.1));
            await Until(() => { lock (lasers) return lasers[^1] is Laser; }, 1);
            phone.Close();
            var gone = await Until(() => { lock (lasers) return lasers[^1] is LaserOff; }, 3);
            Check("Und sofort, wenn die Verbindung endet", gone < 300, $"{gone:0} ms");
        }
    }

    /// 4. Langsame Leitung wie über Bluetooth, dabei ein großes Folienbild
    static async Task Lanes()
    {
        var phone = NewPhone(new(), 1);
        var (a, b) = new Radio(phone).Pair();
        byte[] k1 = Random(32), k2 = Random(32);
        Link computer = new(a, new(k1), new(k2), computer: true), handy = new(b, new(k2), new(k1), computer: false);
        var states = new System.Collections.Concurrent.ConcurrentDictionary<int, long>();
        var lasers = new List<(double X, long At)>();
        SlideImage? image = null;
        handy.Received += m => { if (m is State s) states[s.Slide] = Stopwatch.GetTimestamp(); else if (m is SlideImage i) image = i; };
        computer.Received += m => { if (m is Laser l) lock (lasers) lasers.Add((l.X, Stopwatch.GetTimestamp())); };
        var running = Task.WhenAll(computer.Run(Task.CompletedTask), handy.Run(Task.CompletedTask));

        var picture = Random(76_000);
        var since = Stopwatch.GetTimestamp();
        var sending = computer.Send(new SlideImage("d", 1) { Jpeg = picture });
        var sentAt = new Dictionary<int, long>();
        var points = new Dictionary<double, long>();
        for (var i = 1; !sending.IsCompleted && i < 600; i++)
        {
            if (i % 5 == 0) { sentAt[i] = Stopwatch.GetTimestamp(); _ = computer.Send(new State(Phase.Showing, Slide: i)); }
            points[i] = Stopwatch.GetTimestamp();
            _ = handy.Send(new Laser(i, 0));
            await Task.Delay(33);
        }
        await Until(() => image is not null && states.Count == sentAt.Count, 2);
        var took = Stopwatch.GetElapsedTime(since).TotalSeconds;
        Check("Folienbild über die langsame Leitung unverändert", image is not null && image.Jpeg.Span.SequenceEqual(picture), $"76 KB in {took:0.0} s");
        var late = sentAt.Select(s => states.TryGetValue(s.Key, out var at) ? Stopwatch.GetElapsedTime(s.Value, at).TotalMilliseconds : double.PositiveInfinity).Order().ToList();
        Check("Der Stand überholt das Bild", late.Count > 5 && late[^1] < 200, $"meist {late[late.Count / 2]:0} ms, höchstens {late[^1]:0} ms");
        List<double> delays; lock (lasers) delays = [.. lasers.Select(l => Stopwatch.GetElapsedTime(points[l.X], l.At).TotalMilliseconds).Order()];
        Check("Der Laserpointer hängt dabei nicht hinterher", delays.Count > 20 && delays[^1] < 150, $"meist {delays[delays.Count / 2]:0} ms, höchstens {delays[^1]:0} ms");

        lock (lasers) lasers.Clear();
        for (var i = 1; i <= 2000; i++) _ = handy.Send(new Laser(i, 0));
        await Until(() => { lock (lasers) return lasers.Count > 0 && lasers[^1].X == 2000; }, 2);
        lock (lasers) Check("Vom Laserpointer zählt nur der neueste Punkt", lasers is [.., { X: 2000 }] && lasers.Count < 100, $"{lasers.Count} von 2000 Punkten übertragen");
        _ = handy.Send(new Next());
        await handy.Finish();
        Check("Abschied auch über die langsame Leitung", await running is [End.Farewell, End.Farewell]);
    }

    /// 5. Was von fremden Geräten kommt, bevor sie sich ausgewiesen haben
    static async Task Strangers()
    {
        const int port = 47900;
        using var end = new CancellationTokenSource();
        var (p, c) = Friends();
        var phone = NewPhone(p, port);
        phone.Start();
        var computer = NewComputer(c, port, end.Token);
        await Until(() => Together(phone, computer), 5);
        var losses = 0;
        phone.Changed += () => { if (phone.Peer is null) losses++; };

        async Task<byte[]> Talk(byte[] say, string from = "fremd")
        {
            Pipe there = new(), back = new();
            _ = phone.Serve(new(there.Reader.AsStream(), back.Writer.AsStream(), Route.Wlan, from));
            await there.Writer.WriteAsync(say);
            var answer = new MemoryStream();
            try { await back.Reader.AsStream().CopyToAsync(answer, new CancellationTokenSource(300).Token); } catch (OperationCanceledException) { }
            there.Writer.Complete();
            return answer.ToArray();
        }
        // Eine echte erste Nachricht des gekoppelten Rechners mitschneiden
        Pipe tap = new();
        var asking = Greeting.Ask(new(new Pipe().Reader.AsStream(), tap.Writer.AsStream(), Route.Wlan, ""), computer.Known, null, default);
        var recorded = new byte[4 + 2 + KeyPair.Size + Secrets.TagSize + Cipher.Overhead];
        await tap.Reader.AsStream().ReadExactlyAsync(recorded);
        var answer = await Talk(recorded);
        Check("Eine mitgeschnittene Anfrage zu wiederholen bringt nichts", answer.Length > 100 && answer[0] == 1 && losses == 0, "das Handy antwortet verschlüsselt und wartet vergeblich");
        var other = (byte[])recorded.Clone(); other[2] = 9;
        Check("Anderes Format wird benannt", await Talk(other) is [255]);
        Check("Verfälschte Anfragen werden abgewiesen", await Talk([.. recorded[..^1], (byte)(recorded[^1] ^ 1)]) is [0] && await Talk([.. recorded[..3], 1, .. recorded[4..]]) is [0]);
        Pairing stranger = new(Guid.NewGuid(), "x", Random(32));
        Pipe strangers = new();
        _ = Greeting.Ask(new(new Pipe().Reader.AsStream(), strangers.Writer.AsStream(), Route.Wlan, ""), [stranger], null, default);
        await strangers.Reader.AsStream().ReadExactlyAsync(recorded);
        Check("Ein nicht gekoppelter Rechner erfährt nur „kenne ich nicht“", await Talk(recorded) is [0]);
        byte[][] junk = [[], [1, 2, 3], "FH"u8.ToArray(), [.. "FH"u8, 1, 0, 0xFF, 0xFF], [.. "FH"u8, 1, 0, 0, 0], [.. "FH"u8, 1, 0, 0, 65, .. new byte[65]], [.. "FH"u8, 1, 0, 0, 81, 4, .. new byte[80]], .. Enumerable.Range(0, 50).Select(i => Random(i * 3)), "GET / HTTP/1.1\r\n\r\n"u8.ToArray()];
        var answers = await Task.WhenAll(junk.Select((j, i) => Talk(j, $"fremd{i}")));
        Check("Müll bekommt keine oder eine ablehnende Antwort", answers.All(a => a is [] or [0] or [255]));
        Check("Nichts davon stört die laufende Verbindung", losses == 0 && Together(phone, computer));

        // Ein Störer hält viele Leitungen offen. Das Handy muss für andere erreichbar bleiben.
        var open = Enumerable.Range(0, 40).Select(_ => phone.Serve(new(new Pipe().Reader.AsStream(), new Pipe().Writer.AsStream(), Route.Wlan, "störer"))).ToList();
        await Until(() => open.Count(t => t.IsCompleted) == 36, 1);
        var refused = open.Count(t => t.IsCompleted);
        Check("Von einem Störer bleiben höchstens 4 Leitungen offen, andere kommen durch", refused == 36 && (await Talk(recorded, "anderer")) is [0], $"{refused} von 40 abgewiesen");
        await end.CancelAsync();
        await phone.Stop();
        await Until(() => open.All(t => t.IsCompleted), 6);
        Check("Auch die 4 enden von selbst", open.All(t => t.IsCompleted));
    }
}
