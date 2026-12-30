using System.Runtime.CompilerServices;
using CoreBluetooth;
using CoreFoundation;
using Foundation;

namespace Folienheld;

/// Bluetooth am Mac: findet Handys und öffnet Leitungen zu ihnen. `Scan` gehört in `Computer.Bluetooth`. Das Gegenstück ist PhoneRadio.
public sealed class ComputerRadio : CBCentralManagerDelegate
{
    static readonly CBUUID Service = CBUUID.FromString(Packets.Service);
    /// Alles mit Bluetooth läuft hier, auch jeder Aufruf von uns. Kam er von anderen Threads, meldete macOS unter Last nach 20 bis 40 s nicht
    /// mehr, dass der Funk wieder etwas annimmt, und die Verbindung stand.
    readonly DispatchQueue queue = new("folienheld.bluetooth");
    readonly CBCentralManager manager;
    readonly Dictionary<string, Line> lines = [];   // je Handy höchstens eine, denn zwei Geräte haben nur eine Funkverbindung miteinander
    readonly SemaphoreSlim turn = new(1);
    TaskCompletionSource<CBPeripheral>? found;

    public Action<string>? Log { get; set; }
    /// Ist Bluetooth ausgeschaltet?
    public bool Off { get; private set; }

    public ComputerRadio() => manager = new(this, queue, new CBCentralInitOptions { ShowPowerAlert = false });

    /// Meldet Handys in Reichweite, jedes immer wieder: Eines, das eben noch „kenne ich nicht“ sagte, hat vielleicht gerade den Code gelesen.
    /// Nur solche, die sich offen anbieten: Bei schlafender App nennt iOS den Dienst weiter, aber verschlüsselt im Anhang
    /// (kCBAdvDataHashedServiceUUIDs). Der Mac verbände sich sonst ständig mit schlafenden Handys, auch fremden.
    /// ponytail: je Runde nur das erste, das sich meldet. Sind viele fremde Handys da, alle einer Runde sammeln.
    public async IAsyncEnumerable<Nearby> Scan([EnumeratorCancellation] CancellationToken ct)
    {
        while (true)
        {
            CBPeripheral? phone = null;
            await turn.WaitAsync(ct);   // immer nur eine Suche, sonst schaltete eine alte beim Aufhören die neue ab
            try
            {
                var first = new TaskCompletionSource<CBPeripheral>(TaskCreationOptions.RunContinuationsAsynchronously);
                queue.DispatchSync(() =>
                {
                    found = first;
                    if (manager.State == CBManagerState.PoweredOn) manager.ScanForPeripherals([Service], new PeripheralScanningOptions { AllowDuplicatesKey = true });   // sonst erführen wir nicht, wenn ein Handy gerade aufwacht
                });
                if (await Task.WhenAny(first.Task, Task.Delay(1000, ct)) == first.Task) phone = first.Task.Result;
            }
            finally
            {
                queue.DispatchSync(() => { if (manager.IsScanning) manager.StopScan(); });
                turn.Release();
            }
            ct.ThrowIfCancellationRequested();
            if (phone is null) continue;
            yield return new(phone.Identifier.AsString(), t => Open(phone, t));
            await Task.Delay(100, ct);
        }
    }

    async Task<Wire> Open(CBPeripheral phone, CancellationToken ct)
    {
        var line = new Line(this, phone);
        while (true)
        {
            Line? old = null;
            queue.DispatchSync(() =>
            {
                if (lines.TryGetValue(line.Id, out old)) return;
                lines[line.Id] = line;
                phone.Delegate = line;
                manager.ConnectPeripheral(phone);
            });
            if (old is null) break;
            if (!old.Closing) throw new IOException("Zu diesem Handy besteht schon eine Leitung");
            await old.Gone.Task.WaitAsync(ct);
        }
        try { await line.Ready.Task.WaitAsync(ct); }   // von selbst gäbe das System nie auf
        catch { line.HangUp(); throw; }
        _ = line.Packets.Pump(line.Limit, line.Write).ContinueWith(_ => line.HangUp(), TaskScheduler.Default);
        return line.Packets.Open(line.Id);
    }

    public override void UpdatedState(CBCentralManager m)
    {
        Log?.Invoke($"Bluetooth: {m.State}, Erlaubnis: {CBManager.Authorization}");
        Off = m.State == CBManagerState.PoweredOff;
        if (m.State != CBManagerState.PoweredOn) foreach (var line in lines.Values.ToArray()) line.End("Bluetooth ist aus");   // eigene Meldungen kommen dann nicht mehr
    }

    public override void DiscoveredPeripheral(CBCentralManager m, CBPeripheral phone, NSDictionary data, NSNumber rssi)
    {
        if (data[CBAdvertisement.DataServiceUUIDsKey] is not null) found?.TrySetResult(phone);
    }
    public override void ConnectedPeripheral(CBCentralManager m, CBPeripheral phone) => phone.DiscoverServices([Service]);
    public override void FailedToConnectPeripheral(CBCentralManager m, CBPeripheral phone, NSError? error) => End(phone, error);
    public override void DisconnectedPeripheral(CBCentralManager m, CBPeripheral phone, NSError? error) => End(phone, error);

    void End(CBPeripheral phone, NSError? error)
    {
        if (lines.TryGetValue(phone.Identifier.AsString(), out var line)) line.End(error?.LocalizedDescription ?? "getrennt");
    }

    /// Eine Leitung zu einem Handy, vom Verbinden bis zum Trennen
    sealed class Line(ComputerRadio radio, CBPeripheral phone) : CBPeripheralDelegate
    {
        static readonly CBUUID FromPhone = CBUUID.FromString(Packets.FromPhone), ToPhone = CBUUID.FromString(Packets.ToPhone);
        public readonly string Id = phone.Identifier.AsString();
        public readonly Packets Packets = new();
        public readonly TaskCompletionSource Ready = new(TaskCreationOptions.RunContinuationsAsynchronously), Gone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public volatile bool Closing;
        CBCharacteristic? fromPhone, toPhone;

        public int Limit()
        {
            var size = 0;
            radio.queue.DispatchSync(() => size = (int)phone.GetMaximumWriteValueLength(CBCharacteristicWriteType.WithoutResponse));
            return size;
        }

        /// false: Der Funk nimmt gerade nichts an, `IsReadyToSendWriteWithoutResponse` meldet sich.
        public bool Write(byte[] data)
        {
            var taken = false;
            radio.queue.DispatchSync(() =>
            {
                taken = phone.CanSendWriteWithoutResponse;
                if (taken) phone.WriteValue(NSData.FromArray(data), toPhone!, CBCharacteristicWriteType.WithoutResponse);
            });
            return taken;
        }

        /// Legt auf. Erst abbestellen, dann trennen: Hält das System die Funkverbindung für anderes offen, merkte das Handy sonst nichts.
        public void HangUp() => radio.queue.DispatchAsync(() =>
        {
            Closing = true;
            if (phone.State != CBPeripheralState.Connected || fromPhone is not { IsNotifying: true }) { Disconnect(); return; }
            phone.SetNotifyValue(false, fromPhone);
            After(300, Disconnect);
        });

        void Disconnect()
        {
            if (Gone.Task.IsCompleted) return;   // sonst träfe es schon die nächste Leitung zu diesem Handy
            radio.manager.CancelPeripheralConnection(phone);
            After(1000, () => End("getrennt"));   // bricht man einen Versuch ab, kommt nicht immer eine Meldung
        }

        void After(int ms, Action action) => radio.queue.DispatchAfter(new(DispatchTime.Now, TimeSpan.FromMilliseconds(ms)), action);

        public void End(string why)
        {
            if (Gone.Task.IsCompleted) return;
            radio.lines.Remove(Id);
            Closing = true;
            Ready.TrySetException(new IOException(why));
            Packets.Close();
            Gone.SetResult();
        }

        public override void DiscoveredService(CBPeripheral p, NSError? error)
        {
            if (p.Services?.FirstOrDefault(s => s.UUID.Equals(Service)) is { } service) p.DiscoverCharacteristics([FromPhone, ToPhone], service);
            else Ready.TrySetException(new IOException(error?.LocalizedDescription ?? "Dienst fehlt"));
        }

        public override void DiscoveredCharacteristics(CBPeripheral p, CBService service, NSError? error)
        {
            fromPhone = service.Characteristics?.FirstOrDefault(c => c.UUID.Equals(FromPhone));
            toPhone = service.Characteristics?.FirstOrDefault(c => c.UUID.Equals(ToPhone));
            if (fromPhone is not null && toPhone is not null) p.SetNotifyValue(true, fromPhone);
            else Ready.TrySetException(new IOException(error?.LocalizedDescription ?? "Merkmale fehlen"));
        }

        public override void UpdatedNotificationState(CBPeripheral p, CBCharacteristic c, NSError? error)
        {
            if (error is not null) Ready.TrySetException(new IOException(error.LocalizedDescription));
            else if (c.IsNotifying) Ready.TrySetResult();
            else Disconnect();
        }

        public override void UpdatedCharacterteristicValue(CBPeripheral p, CBCharacteristic c, NSError? error)
        {
            if (error is null && c.Value is { } data) Packets.Feed(data.ToArray());
        }

        public override void IsReadyToSendWriteWithoutResponse(CBPeripheral p) => Packets.Ready();

        /// Die App am Handy wurde beendet, ihr Dienst ist weg.
        public override void ModifiedServices(CBPeripheral p, CBService[] services)
        {
            if (!services.Any(s => s.UUID.Equals(Service))) return;
            Closing = true;
            Disconnect();
        }
    }
}
