using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

internal static class ControllerTelemetry
{
    internal struct Sample
    {
        public bool Online, Multiple, HasInput;
        public ushort Buttons;
        public float LX, LY, RX, RY, LT, RT;
        public uint Packet;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct State
    {
        public uint Packet;
        public ushort Buttons;
        public byte LT, RT;
        public short LX, LY, RX, RY;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint index, out State state);

    private static float Axis(short value) => value / (value < 0 ? 32768f : 32767f);

    public static Sample Read()
    {
        Sample sample = default;
        for (uint slot = 0; slot < 4; slot++)
        {
            if (XInputGetState(slot, out var s) != 0) continue;
            // XInput slots don't identify the Bluetooth endpoint.
            if (sample.Online) return new Sample { Multiple = true };

            sample = new Sample
            {
                Online = true,
                Packet = s.Packet,
                Buttons = s.Buttons,
                LX = Axis(s.LX), LY = Axis(s.LY),
                RX = Axis(s.RX), RY = Axis(s.RY),
                LT = s.LT / 255f, RT = s.RT / 255f,
                // Apply the XInput dead zones only to activity detection.
                HasInput = s.Buttons != 0 || s.LT > 30 || s.RT > 30 ||
                    (long)s.LX * s.LX + (long)s.LY * s.LY > 7849 * 7849 ||
                    (long)s.RX * s.RX + (long)s.RY * s.RY > 8689 * 8689
            };
        }
        return sample;
    }

    public static async Task<int?> BatteryAsync(string endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint)) return null;
        try
        {
            using var device = await BluetoothLEDevice.FromIdAsync(endpoint);
            if (device == null || !device.DeviceInformation.Pairing.IsPaired ||
                device.ConnectionStatus != BluetoothConnectionStatus.Connected) return null;

            var services = await device.GetGattServicesForUuidAsync(
                GattServiceUuids.Battery, BluetoothCacheMode.Cached);
            if (services.Status != GattCommunicationStatus.Success) return null;
            try
            {
                foreach (var service in services.Services)
                {
                    var levels = await service.GetCharacteristicsForUuidAsync(
                        GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Cached);
                    if (levels.Status != GattCommunicationStatus.Success) continue;
                    foreach (var level in levels.Characteristics)
                    {
                        var result = await level.ReadValueAsync(BluetoothCacheMode.Uncached);
                        if (result.Status != GattCommunicationStatus.Success ||
                            result.Value == null || result.Value.Length != 1) continue;
                        using var reader = DataReader.FromBuffer(result.Value);
                        var percent = reader.ReadByte();
                        if (percent <= 100) return percent;
                    }
                }
            }
            finally
            {
                foreach (var service in services.Services) service.Dispose();
            }
        }
        catch (Exception)
        {
            // A disconnect or denied Bluetooth access can interrupt any WinRT call.
        }
        return null;
    }
}
