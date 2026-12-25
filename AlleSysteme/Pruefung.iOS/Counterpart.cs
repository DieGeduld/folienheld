using System.Diagnostics;
using System.Security.Cryptography;
using Folienheld;
using ObjCRuntime;
using UIKit;

/// Das Handy beim Test mit echten Geräten. Es tut nur, was der Mac verlangt; gemessen wird fast alles dort (Pruefung.Mac), mit einer Uhr.
sealed class Counterpart
{
    static readonly string Folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    readonly Phone phone;
    readonly PhoneRadio radio;
    TaskCompletionSource<int> answer = new();
    string from = "Start";
    long since = Stopwatch.GetTimestamp();
    string? number;
    double numberAfter;

    /// how: Anschluss, Code oder „ohne“, dann wahlweise „frisch“ (alles vergessen) und „abbrechen“ (sobald die Zahl erscheint)
    public Counterpart(string[] how)
    {
        var (saved, log) = (Path.Combine(Folder, "kopplung.json"), Path.Combine(Folder, "protokoll.txt"));
        if (how.Contains("frisch")) { File.Delete(saved); File.Delete(log); }
        phone = new Phone("iPhone", File.Exists(saved) ? File.ReadAllBytes(saved) : null, d => File.WriteAllBytes(saved, d), int.Parse(how[0]))
        {
            Log = text => { lock (log) File.AppendAllText(log, $"{DateTime.Now:HH:mm:ss.fff} {text}\n"); }
        };
        phone.Received += Receive;
        phone.Joined += () => Say($"da|{from}|{Stopwatch.GetElapsedTime(since).TotalMilliseconds:0}|{number}|{numberAfter:0}");
        phone.Changed += () =>
        {
            if (phone.Asking is not { } asking || number == asking.Number) return;
            (number, numberAfter) = (asking.Number, Stopwatch.GetElapsedTime(since).TotalMilliseconds);
            if (how.Contains("abbrechen")) _ = Task.Delay(1000).ContinueWith(_ => phone.Cancel());
        };
        phone.Start();
        radio = new PhoneRadio(phone);
        if (how[1] != "ohne") phone.Scan(how[1]);

        UIApplication.SharedApplication.IdleTimerDisabled = true;   // sonst sperrt sich das Handy mitten im Test
        UIApplication.Notifications.ObserveDidEnterBackground(async (_, _) =>
        {
            var task = UIApplication.SharedApplication.BeginBackgroundTask(null);   // so lange friert iOS die App noch nicht ein
            await phone.Stop();
            UIApplication.SharedApplication.EndBackgroundTask(task);
        });
        UIApplication.Notifications.ObserveWillEnterForeground((_, _) =>
        {
            (from, since) = ("Rückkehr", Stopwatch.GetTimestamp());
            phone.Start();
        });
    }

    void Say(string text) => _ = phone.Send(new Choose(text));

    void Receive(Message m)
    {
        switch (m)
        {
            case State { Title: "echo" } s: _ = phone.Send(new Laser(s.Slide / 1e6, 0)); break;
            case State { Title: "antwort" } s: answer.TrySetResult(s.Slide); break;
            case SlideImage i: Say($"bild|{i.Slide}|{Convert.ToHexString(SHA256.HashData(i.Jpeg.Span))}"); break;
            case Problem p: _ = Task.Run(() => Obey(p.Text.Split(' '))); break;
        }
    }

    async Task Obey(string[] order)
    {
        switch (order[0])
        {
            case "befehle":   // Anzahl, Abstand in ms
                for (var i = 1; i <= int.Parse(order[1]); i++) { await phone.Send(new GoTo(i)); await Task.Delay(int.Parse(order[2])); }
                break;
            case "selten":    // Anzahl: nach je 1 bis 2 s Ruhe ein Befehl, gemessen bis zur Antwort des Rechners
                List<string> times = [];
                for (var i = 1; i <= int.Parse(order[1]); i++)
                {
                    await Task.Delay(Random.Shared.Next(1000, 2000));
                    answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    var at = Stopwatch.GetTimestamp();
                    await phone.Send(new GoTo(i));
                    if (await Task.WhenAny(answer.Task, Task.Delay(3000)) == answer.Task) times.Add($"{Stopwatch.GetElapsedTime(at).TotalMilliseconds:0}");
                }
                Say("selten|" + string.Join(' ', times));
                break;
            case "flut":      // 2000 Laserpunkte auf einmal: Nur wenige dürfen ankommen, der letzte sicher
                for (var i = 1; i <= 2000; i++) _ = phone.Send(new Laser(i / 1e6, 1));
                break;
            case "raus":      // wie ein Wisch nach oben; der Mac öffnet die App danach wieder
                UIApplication.SharedApplication.InvokeOnMainThread(() => UIApplication.SharedApplication.PerformSelector(new Selector("suspend")));
                break;
        }
    }
}
