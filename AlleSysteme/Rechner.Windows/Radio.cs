using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;

namespace Folienheld;

/// Bluetooth unter Windows: findet Handys und öffnet Leitungen zu ihnen. `Scan` gehört in `Computer.Bluetooth`. Am Mac macht das ComputerRadio,
/// das Gegenstück ist PhoneRadio. Reihenfolge und Eigenheiten sind mit einem echten iPhone gemessen: Prototype/AlleSysteme/Windows/funk.ps1.
sealed class Radio
{
    static readonly Guid Service = new(Packets.Service), FromPhone = new(Packets.FromPhone), ToPhone = new(Packets.ToPhone);
    readonly SemaphoreSlim turn = new(1);
    readonly ConcurrentDictionary<string, Line> lines = [];   // je Handy höchstens eine, denn zwei Geräte haben nur eine Funkverbindung miteinander
    readonly Lock gate = new();
    BluetoothLEDevice? kept;

    /// War Bluetooth bei der letzten Suche ausgeschaltet?
    public bool Off { get; private set; }

    /// Meldet Handys in Reichweite, jedes immer wieder: Eines, das eben noch „kenne ich nicht“ sagte, hat vielleicht gerade den Code gelesen.
    /// Ist Bluetooth aus oder keins da, meldet es niemanden.
    public async IAsyncEnumerable<Nearby> Scan([EnumeratorCancellation] CancellationToken ct)
    {
        while (true)
        {
            BluetoothLEAdvertisementReceivedEventArgs? phone = null;
            await turn.WaitAsync(ct);   // immer nur eine Suche
            try
            {
                Off = await SwitchedOff(ct);   // Ist es aus, wirft `Start` unten, aber nicht immer dasselbe.
                var first = new TaskCompletionSource<BluetoothLEAdvertisementReceivedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
                var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
                watcher.AdvertisementFilter.Advertisement.ServiceUuids.Add(Service);   // trifft nur Handys mit offener App, wie am Mac
                watcher.Received += (_, seen) => first.TrySetResult(seen);
                watcher.Start();
                try { if (await Task.WhenAny(first.Task, Task.Delay(1000, ct)) == first.Task) phone = first.Task.Result; }
                finally { watcher.Stop(); }
            }
            finally { turn.Release(); }
            ct.ThrowIfCancellationRequested();
            if (phone is null) continue;
            var (address, kind) = (phone.BluetoothAddress, phone.BluetoothAddressType);
            yield return new(address.ToString("X12"), t => Open(address, kind, t));
            await Task.Delay(100, ct);
        }
    }

    /// Nicht jedes Windows gibt darüber Auskunft. Dann gilt es als eingeschaltet, wie bei einem PC ohne Bluetooth. Die Suche soll darauf nie lange warten.
    static async Task<bool> SwitchedOff(CancellationToken ct)
    {
        try
        {
            var all = (await Windows.Devices.Radios.Radio.GetRadiosAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(1), ct)).Where(r => r.Kind == RadioKind.Bluetooth).ToArray();
            return all.Length > 0 && all.All(r => r.State is RadioState.Off or RadioState.Disabled);
        }
        catch (Exception e) when (e is not OperationCanceledException) { return false; }
    }

    async Task<Wire> Open(ulong address, BluetoothAddressType kind, CancellationToken ct)
    {
        var line = new Line(this, address.ToString("X12"));
        while (!lines.TryAdd(line.Id, line))
        {
            if (!lines.TryGetValue(line.Id, out var old)) continue;
            if (!old.Closing) throw new IOException("Zu diesem Handy besteht schon eine Leitung");
            await old.Gone.Task.WaitAsync(ct);
        }
        try { await line.Connect(address, kind, ct); }
        catch
        {
            await line.HangUp();
            throw;
        }
        _ = line.Packets.Pump(line.Limit, line.Write).ContinueWith(_ => line.HangUp(), TaskScheduler.Default);
        return line.Packets.Open(line.Id);
    }

    /// Hält das zuletzt benutzte Handy noch eine Minute fest: Sonst legt Windows nach einigen Sekunden auf, und das nächste Verbinden dauert
    /// über 3 s statt 1 s.
    void Keep(BluetoothLEDevice? device)
    {
        lock (gate)
        {
            if (kept != device) kept?.Dispose();
            kept = device;
        }
        if (device is not null) _ = Task.Delay(TimeSpan.FromMinutes(1)).ContinueWith(_ => { lock (gate) if (kept == device) { kept.Dispose(); kept = null; } }, TaskScheduler.Default);
    }

    /// Eine Leitung zu einem Handy, vom Verbinden bis zum Trennen
    sealed class Line(Radio radio, string id)
    {
        public readonly string Id = id;
        public readonly Packets Packets = new();
        public readonly TaskCompletionSource Gone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public volatile bool Closing;
        BluetoothLEDevice? device;
        GattDeviceService? service;
        GattCharacteristic? fromPhone, toPhone;
        IDisposable? speed;
        bool subscribed;
        int busy;

        /// Kürzer als `ct` geht nicht immer: Windows bricht einen begonnenen Schritt oft erst nach Sekunden ab. Dann läuft er allein zu Ende.
        public async Task Connect(ulong address, BluetoothAddressType kind, CancellationToken ct)
        {
            device = await BluetoothLEDevice.FromBluetoothAddressAsync(address, kind).AsTask().WaitAsync(ct) ?? throw new IOException("Handy nicht erreichbar");
            var quick = Hurry(device);
            var found = await device.GetGattServicesForUuidAsync(Service, BluetoothCacheMode.Uncached).AsTask().WaitAsync(ct);
            service = found.Services.FirstOrDefault() ?? throw new IOException($"Dienst fehlt ({found.Status})");
            if (!quick) Hurry(device);   // vorher bestand vielleicht noch keine Verbindung
            var all = (await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask().WaitAsync(ct)).Characteristics;
            toPhone = all.FirstOrDefault(c => c.Uuid == ToPhone);
            fromPhone = all.FirstOrDefault(c => c.Uuid == FromPhone);
            if (fromPhone is null || toPhone is null) throw new IOException("Merkmale fehlen");
            device.ConnectionStatusChanged += Changed;
            fromPhone.ValueChanged += Heard;
            var status = await fromPhone.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask().WaitAsync(ct);
            subscribed = true;
            if (status != GattCommunicationStatus.Success) throw new IOException($"Anmeldung abgelehnt ({status})");
        }

        void Changed(BluetoothLEDevice phone, object _) { if (phone.ConnectionStatus == BluetoothConnectionStatus.Disconnected) Packets.Close(); }
        void Heard(GattCharacteristic _, GattValueChangedEventArgs e) => Packets.Feed(e.CharacteristicValue.ToArray());

        /// Funkkontakt alle 15 ms statt 30 bis 60, das kann erst Windows 11.
        bool Hurry(BluetoothLEDevice device)
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return true;
            speed?.Dispose();
            var wish = device.RequestPreferredConnectionParameters(BluetoothLEPreferredConnectionParameters.ThroughputOptimized);
            speed = wish;
            return wish.Status == BluetoothLEPreferredConnectionParametersRequestStatus.Success;
        }

        public int Limit() => service!.Session.MaxPduSize - 3;

        /// false: Das letzte Paket ist noch nicht weg, danach meldet sich `Packets.Ready`.
        public bool Write(byte[] data)
        {
            if (Interlocked.Exchange(ref busy, 1) != 0) return false;
            _ = Send(data);
            return true;
        }

        async Task Send(byte[] data)
        {
            try { if (await toPhone!.WriteValueAsync(data.AsBuffer(), GattWriteOption.WriteWithoutResponse) != GattCommunicationStatus.Success) Packets.Close(); }
            catch (Exception) { Packets.Close(); }   // Handy weg oder Bluetooth aus
            busy = 0;
            Packets.Ready();
        }

        /// Legt auf. Erst abbestellen, damit das Handy es sofort merkt.
        public async Task HangUp()
        {
            Closing = true;
            try { if (subscribed) await fromPhone!.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.None).AsTask().WaitAsync(TimeSpan.FromSeconds(1)); }
            catch (Exception) { }   // ist schon weg
            try
            {
                // Sonst hielten sich diese Leitung und das Gerät von Windows gegenseitig fest, und nach jedem Verbinden bliebe Speicher liegen.
                if (fromPhone is not null) fromPhone.ValueChanged -= Heard;
                if (device is not null) device.ConnectionStatusChanged -= Changed;
                speed?.Dispose();
                service?.Dispose();
                radio.Keep(device);
            }
            finally   // sonst gälte das Handy für immer als verbunden
            {
                Packets.Close();
                radio.lines.TryRemove(Id, out _);
                Gone.TrySetResult();
            }
        }
    }
}
