using System.Collections.Concurrent;
using System.Diagnostics;
using System.Dynamic;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Folienheld;

/// Was PowerPoint gerade zeigt. `Position` ist die Nummer in der Datei, ausgeblendete Folien zählen mit; 0 heißt außerhalb der Show.
/// `Saved` ist der Zeitpunkt des letzten Speicherns, null während der Show. `Blocked`: warum sich nichts steuern lässt, für den Benutzer.
public sealed record Glance(Phase Phase, string Title = "", string File = "", string? Saved = null, int Total = 0, int Position = 0,
                            int Step = 0, int Steps = 0, bool Black = false, string? Blocked = null, string[]? Open = null);

/// Das PowerPoint am Rechner, wie `Show` es braucht: unter Windows `PowerPoint`, am Mac `MacPowerPoint`. Nichts davon startet es.
public interface IPowerPoint
{
    Task<Glance> Look();
    /// Führt einen Befehl vom Handy aus. `GoTo` nennt hier schon die Nummer in der Datei. Geht es nicht, steht der Grund für den Benutzer im Fehler.
    /// Ist PowerPoint beschäftigt, versucht es das `patience` lang. Danach darf der Befehl nicht mehr wirken.
    Task Perform(Message command, TimeSpan patience);
    /// Welche Folien ausgeblendet sind, das Seitenverhältnis, der Zeitpunkt des letzten Speicherns wie in `Glance` und ob seither etwas geändert wurde
    Task<(Slides Slides, double Aspect, string Saved, bool Changed)> Read(string file);
    Task<string> Notes(string file, int position);
    /// Eine Folie als JPEG, `width` Bildpunkte breit
    Task<byte[]> Picture(string file, int position, int width, double aspect);
    /// Was gleich nach dem Lesen geschehen soll, damit es später nicht die Show aufhält
    Task Prepare(string file) => Task.CompletedTask;
}

/// Führt alles nacheinander auf einem eigenen Thread aus, damit ein hängendes PowerPoint nie die Oberfläche blockiert.
sealed class Worker
{
    readonly BlockingCollection<Action> work = [];

    public Worker()
    {
        var thread = new Thread(() => { foreach (var action in work.GetConsumingEnumerable()) action(); }) { IsBackground = true, Name = "PowerPoint" };
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public Task<T> Run<T>(Func<T> action)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        work.Add(() =>
        {
            try { done.SetResult(action()); }
            catch (Exception e) { done.SetException(e); }
        });
        return done.Task;
    }
}

/// Steuert das laufende PowerPoint unter Windows über seine COM-Schnittstelle. Spät gebunden: ohne Paket von Microsoft und ohne feste Version.
/// Wie sich PowerPoint dabei verhält, ist an einem echten gemessen: Prototype/AlleSysteme/Windows, die drei Skripte zu PowerPoint.
public sealed class PowerPoint : IPowerPoint
{
    const int Black = 3, Running = 1, Ended = 5;   // PpSlideShowState
    const int Placeholder = 14, Body = 2;          // MsoShapeType, PpPlaceholderType
    static readonly TimeSpan Retry = TimeSpan.FromMilliseconds(60);

    readonly Worker worker = new();
    readonly Func<bool, object?> attach;
    bool idle;
    string? chosen, activeThen;   // vom Handy gewählte Präsentation; wechselt jemand danach das Fenster in PowerPoint, gilt wieder das aktive

    /// `attach` liefert das laufende PowerPoint oder null. Starten darf es keins. true: Zuletzt war darin nichts offen. Dann zählt nur eins mit
    /// sichtbarem Fenster, denn ein unsichtbares beendet sich gerade, und jeder neue Verweis hielte es davon ab.
    public PowerPoint(Func<bool, object?> attach) => this.attach = attach;

    public Task<Glance> Look() => Do(app =>
    {
        if (app is null) return new(Phase.NoPowerPoint);
        int open = app.Presentations.Count, shows = app.SlideShowWindows.Count;
        idle = open == 0 || shows == 0 && app.Windows.Count == 0;
        if (idle) return new Glance(Phase.NoPresentation, Blocked: app.ProtectedViewWindows.Count > 0 ? "Die Präsentation ist in der geschützten Ansicht. Klicke in PowerPoint auf „Bearbeitung aktivieren“." : null);
        var names = new string[open];
        for (var i = 0; i < open; i++) names[i] = app.Presentations.Item(i + 1).Name;
        var deck = Current(app);
        string title = deck.Name, file = deck.FullName;
        int total = deck.Slides.Count;
        if (shows == 0) return new Glance(Phase.Editing, title, file, LastSaved(deck), total, Open: names);
        var view = app.SlideShowWindows.Item(1).View;
        int state = view.State;
        // Nach der letzten Folie zeigt PowerPoint ein schwarzes Bild, zu dem es keine Folie gibt.
        if (state == Ended) return new Glance(Phase.Showing, title, file, null, total, total, Open: names);
        return new Glance(Phase.Showing, title, file, null, total, view.Slide.SlideIndex, view.GetClickIndex(), view.GetClickCount(), state == Black, Open: names);
    });

    /// Vorrang: laufende Show, dann die gewählte, dann die aktive Präsentation.
    dynamic Current(dynamic app)
    {
        if (app.SlideShowWindows.Count > 0) return app.SlideShowWindows.Item(1).Presentation;
        var active = app.ActivePresentation;
        if (chosen is not null && active.Name != activeThen) chosen = null;
        if (chosen is not null)
            for (var i = 1; i <= app.Presentations.Count; i++)
                if (app.Presentations.Item(i).Name == chosen) return app.Presentations.Item(i);
        return active;
    }

    /// Nicht das Datum der Datei: Bei Präsentationen auf OneDrive nennt PowerPoint statt des Pfads eine Internetadresse. "" heißt nie gespeichert.
    static string LastSaved(dynamic deck)
    {
        try { return ((DateTime)deck.BuiltInDocumentProperties.Item("Last Save Time").Value).ToString("O", CultureInfo.InvariantCulture); }
        catch (Exception e) when (!Busy(e)) { return ""; }
    }

    public Task Perform(Message command, TimeSpan patience) => Do(app =>
    {
        if (app is null) throw new InvalidOperationException("PowerPoint läuft nicht.");
        if (app.Presentations.Count == 0) throw new InvalidOperationException("Keine Präsentation geöffnet.");
        if (command is Choose choice) (chosen, activeThen) = (choice.Presentation, app.ActivePresentation.Name);
        else if (app.SlideShowWindows.Count == 0)
        {
            if (command is not StartShow) throw new InvalidOperationException("Keine Bildschirmpräsentation läuft.");
            Current(app).SlideShowSettings.Run();
        }
        else
        {
            var view = app.SlideShowWindows.Item(1).View;
            switch (command)
            {
                case Next: view.Next(); break;
                case Previous: view.Previous(); break;
                case GoTo to: view.GotoSlide(to.Slide); break;
                case Black black: view.State = black.On ? Black : Running; break;
                case EndShow: view.Exit(); break;
            }
        }
        return true;
    }, patience);

    /// Rund 1 ms je Folie
    public Task<(Slides Slides, double Aspect, string Saved, bool Changed)> Read(string file) => Do(app =>
    {
        var deck = Find(app, file);
        var hidden = new bool[(int)deck.Slides.Count];
        for (var i = 0; i < hidden.Length; i++) hidden[i] = deck.Slides.Item(i + 1).SlideShowTransition.Hidden != 0;
        return (new Slides(hidden), (double)deck.PageSetup.SlideWidth / (double)deck.PageSetup.SlideHeight, (string)LastSaved(deck), (int)deck.Saved == 0);
    }, TimeSpan.FromSeconds(3));

    public Task<string> Notes(string file, int position) => Do(app =>
    {
        var slide = Find(app, file).Slides.Item(position);
        if (slide.HasNotesPage == 0) return "";   // sonst legte PowerPoint die Seite dafür an
        var text = "";
        var shapes = slide.NotesPage.Shapes;
        for (var i = 1; i <= shapes.Count; i++)
        {
            var shape = shapes.Item(i);
            if (shape.Type == Placeholder && shape.PlaceholderFormat.Type == Body) text += (string)shape.TextFrame.TextRange.Text;
        }
        return Lines(text);
    }, TimeSpan.FromSeconds(3));

    /// PowerPoint trennt Absätze und Zeilen mit eigenen Zeichen.
    internal static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\v', '\n').Trim();

    /// Höchstens 0,1 s, und die laufende Show merkt nichts davon
    public Task<byte[]> Picture(string file, int position, int width, double aspect) => Do(app =>
    {
        var path = Path.Combine(Path.GetTempPath(), $"folienheld-{Guid.NewGuid():N}.jpg");
        try
        {
            Find(app, file).Slides.Item(position).Export(path, "JPG", width, (int)Math.Round(width / aspect));
            return File.ReadAllBytes(path);
        }
        finally { File.Delete(path); }
    }, TimeSpan.FromSeconds(10));

    static dynamic Find(dynamic? app, string file)
    {
        if (app is not null)
            for (var i = 1; i <= app.Presentations.Count; i++)
                if (app.Presentations.Item(i).FullName == file) return app.Presentations.Item(i);
        throw new InvalidOperationException("Die Präsentation ist nicht mehr offen.");
    }

    /// Führt `action` auf dem eigenen Thread mit dem laufenden PowerPoint aus (null: Es läuft keins). Ist es beschäftigt, versucht es das `patience` lang.
    async Task<T> Do<T>(Func<dynamic?, T> action, TimeSpan patience = default)
    {
        var since = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                return await worker.Run(() =>
                {
                    using var touched = new Touched();
                    return action(touched.Add(attach(idle)));
                });
            }
            catch (Exception e) when (Busy(e))
            {
                if (Stopwatch.GetElapsedTime(since) > patience) throw new TimeoutException(Dialog, e);
                await Task.Delay(Retry);
            }
        }
    }

    internal const string Dialog = "PowerPoint ist gerade beschäftigt. Ist am Rechner ein Dialog offen?";

    /// PowerPoint nimmt gerade nichts an, etwa weil ein Dialog offen ist: RPC_E_CALL_REJECTED, RPC_E_SERVERCALL_RETRYLATER.
    static bool Busy(Exception e) => (uint)e.HResult is 0x80010001 or 0x8001010A;

    /// Alles, was ein Durchgang von PowerPoint angefasst hat. Hinterher muss es frei sein: Hielten wir auch nur einen Verweis, liefe PowerPoint
    /// nach dem Schließen unsichtbar weiter.
    sealed class Touched : IDisposable
    {
        readonly List<object> objects = [];

        /// Verpackt Objekte, damit auch alles erfasst ist, was sie ihrerseits liefern. Zahlen und Texte bleiben, wie sie sind.
        public object? Add(object? value)
        {
            if (value is null or string or ValueType) return value;
            objects.Add(value);
            return new Part(value, this);
        }

        public void Dispose()
        {
            if (!OperatingSystem.IsWindows()) return;
            for (var i = objects.Count - 1; i >= 0; i--) if (Marshal.IsComObject(objects[i])) Marshal.ReleaseComObject(objects[i]);
        }
    }

    sealed class Part(object target, Touched touched) : DynamicObject
    {
        object? Call(string name, BindingFlags how, params object?[]? args)
        {
            try { return touched.Add(target.GetType().InvokeMember(name, how | BindingFlags.Public | BindingFlags.Instance, null, target, args, CultureInfo.InvariantCulture)); }
            catch (TargetInvocationException e) when (e.InnerException is { } inner) { throw inner; }   // je nach Fehler verpackt .NET ihn oder nicht
        }

        public override bool TryGetMember(GetMemberBinder member, out object? result)
        {
            result = Call(member.Name, BindingFlags.GetProperty);
            return true;
        }

        public override bool TrySetMember(SetMemberBinder member, object? value)
        {
            Call(member.Name, BindingFlags.SetProperty, value);
            return true;
        }

        public override bool TryInvokeMember(InvokeMemberBinder member, object?[]? args, out object? result)
        {
            result = Call(member.Name, BindingFlags.InvokeMethod | BindingFlags.GetProperty, args);   // `Item` ist mal Methode, mal Eigenschaft
            return true;
        }
    }
}

/// Welche Folien ausgeblendet sind. PowerPoint zählt sie mit, das Handy kennt nur sichtbare. Beide zählen ab 1.
public sealed record Slides(bool[] Hidden)
{
    public int Count => Hidden.Count(h => !h);

    /// Nummer am Handy. Eine ausgeblendete Folie bekommt die der letzten sichtbaren davor.
    public int Visible(int position) => Math.Max(1, Hidden.Take(position).Count(h => !h));

    /// Nummer in der Datei, null wenn es die Folie nicht gibt
    public int? Position(int visible) =>
        Enumerable.Range(1, Hidden.Length).Where(p => !Hidden[p - 1]).Select(p => (int?)p).ElementAtOrDefault(visible - 1);
}
