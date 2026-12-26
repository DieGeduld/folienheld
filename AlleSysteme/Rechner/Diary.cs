using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace Folienheld;

/// Was seit dem letzten Start passiert ist, auch was niemand abfängt. Bleibt auf dem Rechner und hilft, wenn etwas nicht klappt.
public sealed class Diary : IDisposable
{
    const int Most = 2_000_000;   // Zeichen, danach schweigt es
    readonly Lock gate = new();
    readonly StreamWriter? writer;
    int written;

    public Diary(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            writer = new(new FileStream(Path.Combine(folder, "protokoll.txt"), FileMode.Create, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // ohne Protokoll läuft alles andere trotzdem
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write($"Abgestürzt: {e.ExceptionObject}");
        Write($"Folienheld {Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3)}, {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}");
    }

    /// Ein Fehler in einem Fenster soll nicht mitten im Unterricht die Fernbedienung kosten. Erst aufrufen, wenn die Oberfläche steht.
    public void WatchWindows() => Dispatcher.UIThread.UnhandledException += (_, e) =>
    {
        Write($"Fehler im Fenster: {e.Exception}");
        e.Handled = true;
    };

    public void Write(string text)
    {
        lock (gate)
        {
            if (written > Most) return;
            var line = $"{DateTime.Now:HH:mm:ss.fff} {text}";
            written += line.Length;
            try { writer?.WriteLine(line); }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        }
    }

    public void Dispose() { lock (gate) writer?.Dispose(); }
}
