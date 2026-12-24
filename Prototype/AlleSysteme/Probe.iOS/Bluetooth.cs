using CoreBluetooth;
using CoreFoundation;
using Foundation;
using UIKit;

namespace Probe.iOS;

/// Zweiter Weg neben dem WLAN: Das iPhone bietet sich über Bluetooth LE an. Der Rechner bestellt das Merkmal, über das es sendet, und
/// schreibt in das andere. Ohne Kopplung und unverschlüsselt, wie die ganze Probe: nur für Testfolien.
sealed class Bluetooth : CBPeripheralManagerDelegate
{
    /// Dieselben Kennungen stehen in Windows/funk.ps1.
    static readonly CBUUID Service = CBUUID.FromString("69D7B7A1-71A1-4936-A86C-DB2846F3F130");
    readonly CBMutableCharacteristic fromPhone = new(CBUUID.FromString("69D7B7A2-71A1-4936-A86C-DB2846F3F130"), CBCharacteristicProperties.Notify, null, CBAttributePermissions.Readable);
    readonly CBMutableCharacteristic toPhone = new(CBUUID.FromString("69D7B7A3-71A1-4936-A86C-DB2846F3F130"), CBCharacteristicProperties.WriteWithoutResponse, null, CBAttributePermissions.Writeable);
    readonly PhoneLink link;
    readonly CBPeripheralManager manager;
    NSUuid? computer;
    Packets? packets;

    public Bluetooth(PhoneLink link)
    {
        this.link = link;
        manager = new CBPeripheralManager(this, new DispatchQueue("bluetooth"));
        UIApplication.Notifications.ObserveWillEnterForeground((_, _) => Advertise());   // im Hintergrund hört iOS damit auf
    }

    void Advertise()
    {
        if (manager.State != CBManagerState.PoweredOn) return;
        manager.StopAdvertising();
        manager.StartAdvertising(new StartAdvertisingOptions { ServicesUUID = [Service] });
    }

    public override void StateUpdated(CBPeripheralManager m)
    {
        if (m.State == CBManagerState.PoweredOn)
        {
            m.RemoveAllServices();
            m.AddService(new CBMutableService(Service, true) { Characteristics = [fromPhone, toPhone] });
            return;
        }
        packets?.Close();
        link.Note("Bluetooth: " + m.State switch { CBManagerState.PoweredOff => "aus", CBManagerState.Unauthorized => "nicht erlaubt", CBManagerState.Unsupported => "gibt es hier nicht", _ => "noch nicht bereit" });
    }

    public override void ServiceAdded(CBPeripheralManager m, CBService service, NSError? error)
    {
        if (error is null) Advertise();
        else link.Note($"Bluetooth: {error.LocalizedDescription}");
    }

    public override void AdvertisingStarted(CBPeripheralManager m, NSError? error) =>
        link.Note("Bluetooth: " + (error is null ? "bereit" : error.LocalizedDescription));

    public override void CharacteristicSubscribed(CBPeripheralManager m, CBCentral central, CBCharacteristic characteristic)
    {
        m.SetDesiredConnectionLatency(CBPeripheralManagerConnectionLatency.Low, central);
        packets?.Close();
        computer = central.Identifier;
        var p = packets = new Packets();
        _ = p.Pump(() => (int)central.MaximumUpdateValueLength, data => m.UpdateValue(NSData.FromArray(data), fromPhone, [central]));
        _ = link.Serve(new Connection(p.Input, p.Output, TimeSpan.FromSeconds(1)));
    }

    public override void CharacteristicUnsubscribed(CBPeripheralManager m, CBCentral central, CBCharacteristic characteristic)
    {
        if (central.Identifier.Equals(computer)) packets?.Close();
    }

    public override void WriteRequestsReceived(CBPeripheralManager m, CBATTRequest[] requests)
    {
        foreach (var r in requests) if (r.Value is { } value && r.Central.Identifier.Equals(computer)) packets?.Feed(value.ToArray());
    }

    public override void ReadyToUpdateSubscribers(CBPeripheralManager m) => packets?.Ready();
}
