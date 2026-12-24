namespace Probe.Desktop;

/// Protokoll als Textdatei. Auf Windows neben dem Programm, damit es bei einem Start vom USB-Stick auch dort liegt.
sealed class Log
{
    readonly object gate = new();
    public string File { get; }
    public event Action<string>? Added;

    public Log(string? file)
    {
        var name = $"Folienheld-Probe {DateTime.Now:yyyy-MM-dd HH-mm-ss}.txt";
        var own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Folienheld-Probe");
        File = file ?? Path.Combine(OperatingSystem.IsWindows() ? Path.GetDirectoryName(Environment.ProcessPath)! : own, name);
        try { Prepare(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { File = Path.Combine(own, name); Prepare(); }   // schreibgeschützt
    }

    void Prepare()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(File))!);
        System.IO.File.WriteAllText(File, "");
    }

    public void Add(string text)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff}  {text}";
        lock (gate) System.IO.File.AppendAllText(File, line + Environment.NewLine);
        Added?.Invoke(line);
    }
}
