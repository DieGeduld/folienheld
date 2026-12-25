using AppKit;
using Folienheld.Pruefung;
using Foundation;

// PruefungMac <Gerätekennung> <Datei für die Kopplung> <Teile …>, siehe geraet.sh
NSApplication.Init();
Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
// Ohne das bremst macOS eine App ohne Fenster nach einer Weile aus.
var awake = NSProcessInfo.ProcessInfo.BeginActivity(NSActivityOptions.UserInitiated | NSActivityOptions.LatencyCritical, "Messung läuft");
_ = Task.Run(async () => Environment.Exit(await Checks.RunDevices(Console.WriteLine, args[0], args[1], args[2..]) == 0 ? 0 : 1));
NSApplication.SharedApplication.Run();
GC.KeepAlive(awake);
