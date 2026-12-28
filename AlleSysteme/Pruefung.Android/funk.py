"""Spielt den Bluetooth-Teil eines Rechners im simulierten Funk des Android-Emulators. So lässt sich Handy.Android/Radio.cs ohne echtes Handy prüfen.

Jede TCP-Verbindung hierher ist ein Versuch, das Handy zu erreichen. Klappt er, kommt ein Byte 1 und die größte Paketlänge, danach gehen in beide
Richtungen Pakete mit ihrer Länge davor (2 Byte, wie überall im Netz das höhere zuerst). Sonst ist die Verbindung gleich wieder zu.
Braucht Googles Paket „bumble“, siehe android.sh. Aufruf: funk.py <Anschluss>
"""
import asyncio
import sys

from bumble.core import UUID
from bumble.device import Device, Peer
from bumble.transport import open_transport

SERVICE, FROM_PHONE, TO_PHONE = (UUID(f"AB759FB{n}-C844-40C3-813E-8D784E02478E") for n in (1, 2, 3))


async def main(port):
    async with await open_transport("android-netsim") as (source, sink):
        device = Device.with_hci("Rechner", "F0:F1:F2:F3:F4:F5", source, sink)
        await device.power_on()
        turn = asyncio.Lock()

        async def find():
            """Die Adresse eines Handys mit offener App"""
            seen = asyncio.get_running_loop().create_future()

            def heard(advertisement):
                offered = advertisement.data.get_all(0x07) + advertisement.data.get_all(0x06)   # Listen von 128 Bit langen Kennungen
                if not seen.done() and any(SERVICE in each for each in offered):
                    seen.set_result(advertisement.address)

            device.on("advertisement", heard)
            await device.start_scanning(filter_duplicates=False)
            try:
                return await asyncio.wait_for(seen, 2)
            finally:
                await device.stop_scanning()
                device.remove_listener("advertisement", heard)

        async def serve(reader, writer):
            connection = None
            try:
                async with turn:
                    connection = await device.connect(await find(), timeout=5)
                    peer = Peer(connection)
                    size = await peer.request_mtu(517)
                    service, = await peer.discover_service(SERVICE)
                    marks = {mark.uuid: mark for mark in await service.discover_characteristics()}
                    connection.on("disconnection", lambda _: writer.close())
                    await marks[FROM_PHONE].discover_descriptors()
                    await marks[FROM_PHONE].subscribe(lambda data: writer.write(len(data).to_bytes(2, "big") + data))
                    writer.write(b"\1" + (size - 3).to_bytes(2, "big"))
                while True:
                    length = int.from_bytes(await reader.readexactly(2), "big")
                    await marks[TO_PHONE].write_value(await reader.readexactly(length), with_response=False)
            except (asyncio.TimeoutError, asyncio.IncompleteReadError, ConnectionError):
                pass
            except Exception as error:
                print(f"{type(error).__name__}: {error}", flush=True)
            finally:
                writer.close()
                if connection:
                    try:
                        await connection.disconnect()
                    except Exception:
                        pass   # schon getrennt

        server = await asyncio.start_server(serve, "127.0.0.1", port)
        print("bereit", flush=True)
        async with server:
            await server.serve_forever()


asyncio.run(main(int(sys.argv[1])))
