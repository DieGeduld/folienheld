using System.Collections.Concurrent;
using Android.App;
using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.Content;
using Android.OS;
using Android.Runtime;
using Java.Util;

namespace Folienheld;

/// Bluetooth unter Android: macht das Handy für Rechner auffindbar und reicht jede Leitung an `Phone` weiter. Am iPhone macht das PhoneRadio.
/// Ohne Kopplung in den Systemeinstellungen, denn verschlüsselt wird darüber, in `Link`.
sealed class Radio : BluetoothGattServerCallback
{
    static readonly UUID Service = UUID.FromString(Packets.Service)!, FromPhone = UUID.FromString(Packets.FromPhone)!, ToPhone = UUID.FromString(Packets.ToPhone)!;
    /// Darin bestellt der Rechner, was das Handy sendet. Bei Apple legt das System es an, hier die App.
    static readonly UUID Order = UUID.FromString("00002902-0000-1000-8000-00805f9b34fb")!;

    readonly Phone phone;
    readonly BluetoothManager bluetooth = (BluetoothManager)Application.Context.GetSystemService(Context.BluetoothService)!;
    readonly BluetoothGattCharacteristic fromPhone = new(FromPhone, GattProperty.Notify, 0);
    readonly Lock gate = new();
    readonly ConcurrentDictionary<string, Line> lines = [];   // je Rechner höchstens eine
    readonly ConcurrentDictionary<string, int> sizes = [];    // wie groß ein Paket zu diesem Rechner sein darf
    readonly Failure failure;
    BluetoothGattServer? server;
    BluetoothLeAdvertiser? visible;   // null: gerade nicht auffindbar
    bool ready;

    /// Eine Leitung zu einem Rechner
    sealed class Line(BluetoothDevice computer)
    {
        public readonly BluetoothDevice Computer = computer;
        public readonly Packets Packets = new();
        public int Busy;
    }

    public Radio(Phone phone)
    {
        (this.phone, failure) = (phone, new(this));
        fromPhone.AddDescriptor(new(Order, GattDescriptorPermission.Read | GattDescriptorPermission.Write));
        phone.Changed += Advertise;
        Application.Context.RegisterReceiver(new Switch(this), new(BluetoothAdapter.ActionStateChanged));
    }

    /// Erst mit der Erlaubnis aufrufen. Darf mehrmals kommen.
    public void Open()
    {
        lock (gate)
        {
            if (server is not null || bluetooth.Adapter is not { IsEnabled: true }) return;
            server = bluetooth.OpenGattServer(Application.Context, this);
            var service = new BluetoothGattService(Service, GattServiceType.Primary);
            service.AddCharacteristic(fromPhone);
            service.AddCharacteristic(new(ToPhone, GattProperty.WriteNoResponse, GattPermission.Write));
            if (server?.AddService(service) != true) phone.Log?.Invoke("Bluetooth: Dienst nicht angemeldet");
        }
    }

    /// Bluetooth ist aus.
    void Close()
    {
        lock (gate)
        {
            (ready, visible) = (false, null);
            foreach (var line in lines.Values) line.Packets.Close();
            lines.Clear();
            sizes.Clear();
            server?.Close();
            server = null;
        }
    }

    void Advertise()
    {
        lock (gate)
        {
            var wanted = ready && phone.Findable;
            if (wanted == visible is not null) return;
            if (!wanted)
            {
                visible!.StopAdvertising(failure);
                visible = null;
                return;
            }
            visible = bluetooth.Adapter?.BluetoothLeAdvertiser;   // null: Manche billigen Geräte können das nicht.
            if (visible is null) { phone.Log?.Invoke("Bluetooth: Das Gerät kann sich nicht bemerkbar machen"); return; }
            var how = new AdvertiseSettings.Builder().SetAdvertiseMode(AdvertiseMode.LowLatency)!.SetTxPowerLevel(AdvertiseTx.PowerHigh)!.SetConnectable(true)!.Build();
            var what = new AdvertiseData.Builder().AddServiceUuid(new ParcelUuid(Service))!.Build();   // ohne den Namen des Geräts, denn der verrät oft den Besitzer
            visible.StartAdvertising(how, what, failure);
        }
    }

    public override void OnServiceAdded([GeneratedEnum] GattStatus status, BluetoothGattService? service)
    {
        if (status != GattStatus.Success) phone.Log?.Invoke($"Bluetooth: Dienst nicht angemeldet, {status}");
        ready = status == GattStatus.Success;
        Advertise();
    }

    /// Kommt für jedes Gerät, das mit dem Handy verbunden ist, auch für Uhren und Kopfhörer.
    public override void OnConnectionStateChange(BluetoothDevice? device, [GeneratedEnum] ProfileState status, [GeneratedEnum] ProfileState now)
    {
        if (now != ProfileState.Disconnected || device?.Address is not { } id) return;
        sizes.TryRemove(id, out _);
        Drop(id);
    }

    public override void OnMtuChanged(BluetoothDevice? device, int mtu) => sizes[device!.Address!] = mtu;

    public override void OnDescriptorWriteRequest(BluetoothDevice? device, int request, BluetoothGattDescriptor? descriptor, bool prepared, bool answer, int offset, byte[]? value)
    {
        if (answer) Reply(device, request, offset, value);
        Drop(device!.Address!);
        if (value is [1, ..]) Begin(device);
    }

    public override void OnDescriptorReadRequest(BluetoothDevice? device, int request, int offset, BluetoothGattDescriptor? descriptor) =>
        Reply(device, request, offset, [(byte)(lines.ContainsKey(device!.Address!) ? 1 : 0), 0]);

    void Reply(BluetoothDevice? device, int request, int offset, byte[]? value) => server?.SendResponse(device!, request, GattStatus.Success, offset, value ?? []);

    public override void OnCharacteristicWriteRequest(BluetoothDevice? device, int request, BluetoothGattCharacteristic? characteristic, bool prepared, bool answer, int offset, byte[]? value)
    {
        if (answer) Reply(device, request, offset, value);
        if (value is not null && lines.TryGetValue(device!.Address!, out var line)) line.Packets.Feed(value);
    }

    void Begin(BluetoothDevice computer)
    {
        var id = computer.Address!;
        var line = lines[id] = new(computer);
        _ = phone.Serve(line.Packets.Open(id));
        // Wie am iPhone trennt der Rechner, sobald er den Abschied hat.
        _ = line.Packets.Pump(() => sizes.GetValueOrDefault(id, 23) - 3, data => Send(line, data));
    }

    void Drop(string id) { if (lines.TryRemove(id, out var line)) line.Packets.Close(); }

    /// false: Das letzte Paket ist noch nicht weg, danach meldet sich `Packets.Ready`. Zwei zugleich verwürfe Android.
    bool Send(Line line, byte[] data)
    {
        if (Interlocked.Exchange(ref line.Busy, 1) != 0) return false;
        var sent = false;
        try
        {
            lock (gate)   // Vor Android 13 liegt der Inhalt im Merkmal selbst, und das gibt es für alle Rechner nur einmal.
                sent = server is not null && (OperatingSystem.IsAndroidVersionAtLeast(33)
                    ? server.NotifyCharacteristicChanged(line.Computer, fromPhone, false, data) == (int)CurrentBluetoothStatusCodes.Success
                    : fromPhone.SetValue(data) && server.NotifyCharacteristicChanged(line.Computer, fromPhone, false));
        }
        finally { if (!sent) line.Busy = 0; }
        return sent;
    }

    public override void OnNotificationSent(BluetoothDevice? device, [GeneratedEnum] GattStatus status)
    {
        if (!lines.TryGetValue(device!.Address!, out var line)) return;
        line.Busy = 0;
        line.Packets.Ready();
    }

    sealed class Failure(Radio radio) : AdvertiseCallback
    {
        public override void OnStartFailure([GeneratedEnum] AdvertiseFailure error)
        {
            radio.phone.Log?.Invoke($"Bluetooth: nicht auffindbar, {error}");
            lock (radio.gate) radio.visible = null;   // Beim nächsten `Changed` versucht es das Handy wieder.
        }
    }

    /// Bluetooth wird ein- oder ausgeschaltet.
    sealed class Switch(Radio radio) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            var now = (Android.Bluetooth.State)(intent?.GetIntExtra(BluetoothAdapter.ExtraState, 0) ?? 0);
            if (now == Android.Bluetooth.State.On) radio.Open();
            else if (now is Android.Bluetooth.State.TurningOff or Android.Bluetooth.State.Off) radio.Close();
        }
    }
}
