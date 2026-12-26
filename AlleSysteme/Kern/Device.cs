using System.Globalization;
using System.Text.Json;

namespace Folienheld;

/// Stand einer Kopplung. Waiting: Der Rechner zeigt den QR-Code, das Handy hat ihn gelesen. Comparing: `Asking` nennt Gerät und Zahl.
public enum PairingStep { None, Waiting, Comparing, Done, Failed }

/// Die Frage bei einer Kopplung: Name des anderen Geräts und die Zahl, die auf beiden gleich sein muss
public sealed record Asking(string Name, string Number)
{
    internal TaskCompletionSource<bool> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// Welche App zu alt ist, um mit der anderen zu reden
public enum Outdated { No, Here, There }

/// Was Handy und Rechner gemeinsam haben: Kopplungen, die laufende Verbindung und der Wechsel zu einer neuen.
/// Aufrufen darf man alles von jedem Thread. Rückrufe kommen meist auf Hintergrund-Threads und sollen nicht blockieren.
public abstract class Device
{
    private protected readonly Lock gate = new();
    readonly Action<byte[]> save;
    Memory memory;
    (Link Link, Pairing Peer)? current;
    Guid? wanted;

    /// `saved` ist, was `save` zuletzt bekam. Darin stehen Geheimnisse: Die App legt es im Schlüsselspeicher des Systems ab.
    /// Solange `save` läuft, steht alles andere. Es darf deshalb nicht auf den Thread der Oberfläche warten.
    private protected Device(string name, byte[]? saved, Action<byte[]> save)
    {
        Name = Clean(name);
        this.save = save;
        try { memory = saved is null ? null! : JsonSerializer.Deserialize(saved, Json.Default.Memory)!; }
        catch (JsonException) { }   // unlesbar: Dann muss man neu koppeln
        memory ??= new(Guid.NewGuid(), []);
    }

    public string Name { get; }
    internal int Version { get; init; } = 1;
    internal int Oldest { get; init; } = 1;

    /// Mit wem gerade eine Verbindung steht, und auf welchem Weg
    public Pairing? Peer => Current?.Peer;
    public Route? PeerRoute => Current?.Link.Wire.Route;
    /// Gekoppelte Geräte, zuletzt benutzte zuerst
    public IReadOnlyList<Pairing> Known { get { lock (gate) return memory.Others; } }
    public PairingStep Step { get; private protected set; }
    public Asking? Asking { get; private protected set; }
    public Outdated Outdated { get; private set; }

    /// Einer der Werte oben ist neu.
    public event Action? Changed;
    /// Eine neue Verbindung steht, auch nach einem Wechsel des Weges. Der Rechner schickt jetzt alles, das Handy bittet um fehlende Bilder.
    public event Action? Joined;
    public event Action<Message>? Received;
    public Action<string>? Log { get; set; }

    /// true, sobald die Nachricht unterwegs ist. Bei Bildern abwarten, bevor das nächste kommt. false: keine Verbindung, nichts wird nachgeholt.
    public Task<bool> Send(Message m) { lock (gate) return current?.Link.Send(m) ?? Task.FromResult(false); }

    public void Forget(Guid id)
    {
        Link? link = null;
        lock (gate)
        {
            Save([.. memory.Others.Where(o => o.Id != id)]);
            if (wanted == id) Want(null);
            if (current?.Peer.Id == id) link = current?.Link;
        }
        if (link is not null) _ = Task.Run(link.Finish);
        Notify();
    }

    /// Zu diesem gekoppelten Gerät wechseln. Kommt es nicht bald, bleibt es beim jetzigen.
    public void Choose(Guid id)
    {
        lock (gate) Want(memory.Others.Any(o => o.Id == id) ? id : null);
        Notify();
    }

    /// Zu diesem Gerät soll es gehen, verbunden ist es noch nicht.
    public Guid? Wanted { get { lock (gate) return wanted; } }

    /// Unter `gate`. Was schon verbunden ist, muss sich niemand wünschen.
    private protected virtual void Want(Guid? id) => wanted = current?.Peer.Id == id ? null : id;

    private protected void GiveUp(Guid id) { lock (gate) if (wanted == id) Want(null); }

    private protected (Link Link, Pairing Peer)? Current { get { lock (gate) return current; } }

    private protected Hello Me(bool busy = false) => new(memory.Me, Name, Version, Oldest, busy);

    private protected bool Fits(Hello other)
    {
        Tell(other.Oldest > Version ? Outdated.Here : other.Version < Oldest ? Outdated.There : Outdated.No);
        return Outdated == Outdated.No;
    }

    private protected void TooOld() => Tell(Outdated.Here);

    void Tell(Outdated now)
    {
        if (now == Outdated) return;
        Outdated = now;
        Notify();
    }

    /// Merkt sich die Kopplung und will mit diesem Gerät verbunden sein, auch wenn gerade ein anderes dran ist.
    private protected void Remember(Hello other, byte[] secret, string? address = null)
    {
        lock (gate)
        {
            Put(new(other.Id, Clean(other.Name), Secrets.Lasting(secret), address));
            Want(other.Id);
        }
    }

    void Put(Pairing p)
    {
        if (memory.Others is not [var first, ..] || first != p) Save([p, .. memory.Others.Where(o => o.Id != p.Id).Take(99)]);
    }

    void Save(Pairing[] others)
    {
        memory = memory with { Others = others };
        Raise(() => save(JsonSerializer.SerializeToUtf8Bytes(memory, Json.Default.Memory)));   // unter `gate`, damit nie ein älterer Stand den neueren überschreibt
    }

    /// Macht `link` zur laufenden Verbindung, bis sie endet. Gab es schon eine, wechselt sie ohne Lücke.
    private protected async Task Adopt(Link link, Pairing peer)
    {
        (Link Link, Pairing Peer)? old;
        lock (gate)
        {
            // Das Geheimnis zählt, wie es jetzt gespeichert ist: Vielleicht wurde gerade eben neu gekoppelt oder vergessen.
            if (memory.Others.FirstOrDefault(o => o.Id == peer.Id) is not { } stored) { link.Close(); return; }
            peer = peer with { Secret = stored.Secret };
            old = current;
            current = (link, peer);
            if (wanted == peer.Id) Want(null);
            Put(peer);
        }
        link.Received += m => Raise(() => Received?.Invoke(m));
        Log?.Invoke($"Verbunden mit {peer.Name} über {link.Wire.Route} ({link.Wire.Address})");
        Notify();
        Raise(Joined);
        var end = await link.Run(old is { } o ? Retire(o.Link, samePeer: o.Peer.Id == peer.Id) : Task.CompletedTask);
        bool last;
        lock (gate)
        {
            last = current?.Link == link;
            if (last) current = null;
        }
        Log?.Invoke($"Verbindung über {link.Wire.Route} zu Ende: {end} {link.Why}");
        if (last) Ended(link.Wire.Route, end);
    }

    /// Beendet die alte Verbindung. Die neue wird erst gelesen, wenn das Ergebnis fertig ist.
    private protected abstract Task Retire(Link old, bool samePeer);

    private protected virtual void Ended(Route route, End end) => Notify();

    private protected virtual void Notify() => Raise(Changed);

    /// Ein Fehler in der Oberfläche soll nicht die Verbindung kosten.
    void Raise(Action? handler)
    {
        try { handler?.Invoke(); }
        catch (Exception e) { Log?.Invoke($"Fehler in der App: {e}"); }
    }

    /// Namen kommen vom anderen Gerät und stehen in unseren Fragen an den Benutzer: keine Zeilenumbrüche, nichts Unsichtbares, nicht endlos.
    private protected static string Clean(string name)
    {
        var text = string.Concat(name.Where(c => char.GetUnicodeCategory(c) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))).Trim();
        return text.Length switch { 0 => "?", > 40 => text[..40], _ => text };
    }
}
