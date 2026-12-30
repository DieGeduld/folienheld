using CoreBluetooth;
using CoreFoundation;
using Foundation;

namespace Folienheld;

/// Bluetooth am iPhone und iPad: macht das Handy für Rechner auffindbar und reicht jede Leitung an `Phone` weiter.
/// Ohne Kopplung in den Systemeinstellungen, denn verschlüsselt wird darüber, in `Link`.
public sealed class PhoneRadio : CBPeripheralManagerDelegate
{
    static readonly CBUUID Service = CBUUID.FromString(Packets.Service);
    readonly CBMutableCharacteristic fromPhone = new(CBUUID.FromString(Packets.FromPhone), CBCharacteristicProperties.Notify, null, CBAttributePermissions.Readable);
    readonly CBMutableCharacteristic toPhone = new(CBUUID.FromString(Packets.ToPhone), CBCharacteristicProperties.WriteWithoutResponse, null, CBAttributePermissions.Writeable);
    readonly Phone phone;
    readonly DispatchQueue queue = new("folienheld.bluetooth");   // alles mit Bluetooth läuft hier, auch jeder Aufruf von uns, siehe ComputerRadio
    readonly CBPeripheralManager manager;
    readonly Dictionary<string, Packets> lines = [];              // je Rechner höchstens eine
    bool ready;

    /// Ist Bluetooth ausgeschaltet?
    public bool Off { get; private set; }

    public PhoneRadio(Phone phone)
    {
        this.phone = phone;
        manager = new CBPeripheralManager(this, queue);
        phone.Changed += () => queue.DispatchAsync(Advertise);
    }

    void Advertise()
    {
        var wanted = ready && phone.Findable;
        if (wanted == manager.Advertising) return;
        if (wanted) manager.StartAdvertising(new StartAdvertisingOptions { ServicesUUID = [Service] });
        else manager.StopAdvertising();
    }

    public override void StateUpdated(CBPeripheralManager m)
    {
        phone.Log?.Invoke($"Bluetooth: {m.State}, Erlaubnis: {CBManager.Authorization}");
        Off = m.State == CBManagerState.PoweredOff;
        ready = false;
        foreach (var line in lines.Values) line.Close();
        lines.Clear();
        if (m.State != CBManagerState.PoweredOn) return;
        m.RemoveAllServices();
        m.AddService(new CBMutableService(Service, true) { Characteristics = [fromPhone, toPhone] });
    }

    public override void ServiceAdded(CBPeripheralManager m, CBService service, NSError? error)
    {
        if (error is not null) phone.Log?.Invoke($"Bluetooth: {error.LocalizedDescription}");
        ready = error is null;
        Advertise();
    }

    public override void AdvertisingStarted(CBPeripheralManager m, NSError? error)
    {
        if (error is not null) phone.Log?.Invoke($"Bluetooth: nicht auffindbar, {error.LocalizedDescription}");
    }

    public override void CharacteristicSubscribed(CBPeripheralManager m, CBCentral computer, CBCharacteristic characteristic)
    {
        m.SetDesiredConnectionLatency(CBPeripheralManagerConnectionLatency.Low, computer);
        var id = computer.Identifier.AsString();
        if (lines.Remove(id, out var old)) old.Close();
        var line = lines[id] = new();
        _ = phone.Serve(line.Open(id));
        // Trennen kann ein iPhone nicht. Ist `Pump` fertig, hat der Rechner den Abschied und trennt.
        _ = line.Pump(() => Do(() => (int)computer.MaximumUpdateValueLength), data => Do(() => m.UpdateValue(NSData.FromArray(data), fromPhone, [computer])));
    }

    T Do<T>(Func<T> ask)
    {
        T answer = default!;
        queue.DispatchSync(() => answer = ask());
        return answer;
    }

    public override void CharacteristicUnsubscribed(CBPeripheralManager m, CBCentral computer, CBCharacteristic characteristic)
    {
        if (lines.Remove(computer.Identifier.AsString(), out var line)) line.Close();
    }

    public override void WriteRequestsReceived(CBPeripheralManager m, CBATTRequest[] requests)
    {
        foreach (var r in requests)
            if (r.Value is { } data && lines.TryGetValue(r.Central.Identifier.AsString(), out var line)) line.Feed(data.ToArray());
    }

    public override void ReadyToUpdateSubscribers(CBPeripheralManager m)
    {
        foreach (var line in lines.Values) line.Ready();
    }
}
