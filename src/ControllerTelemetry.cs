using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Foundation;
using Windows.Storage.Streams;

// A Bluetooth driver may finish a WinRT call after Windows receives Cancel.
// Stop waiting at the deadline and dispose any result that arrives late.
internal static class BluetoothRead
{
    static int draining;
    internal static bool Draining => Volatile.Read(ref draining) != 0;

    internal static async Task<T> WaitAsync<T>(IAsyncOperation<T> operation,
        CancellationToken token, Action<T> discard = null)
    {
        var read = operation.AsTask();
        if (!read.IsCompleted)
        {
            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = token.Register(() => cancelled.TrySetResult(true));
            await Task.WhenAny(read, cancelled.Task);
        }
        if (token.IsCancellationRequested)
        {
            // A driver can also reject cancellation. Keep manual unpairing
            // blocked while a late read still owns Bluetooth resources.
            try { if (!read.IsCompleted) operation.Cancel(); } catch (Exception) { }
            _ = DiscardAsync(read, discard);
            throw new OperationCanceledException(token);
        }
        return await read;
    }

    static async Task DiscardAsync<T>(Task<T> read, Action<T> discard)
    {
        Interlocked.Increment(ref draining);
        try
        {
            var result = await read.ConfigureAwait(false);
            if (discard != null) discard(result);
            else if (result is IDisposable resource) resource.Dispose();
        }
        catch (Exception) { } // The caller has already stopped waiting.
        finally { Interlocked.Decrement(ref draining); }
    }
}

internal static class ControllerTelemetry
{
    internal struct Sample
    {
        public bool Online, Multiple, HasInput;
        public ushort Buttons;
        public float LX, LY, RX, RY, LT, RT;
        public uint Slot;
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
                Slot = slot,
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

    static void ReleaseServices(GattDeviceServicesResult services)
    {
        foreach (var service in services.Services)
        {
            try { service.Dispose(); } catch (Exception) { }
        }
    }

    public static async Task<int?> BatteryAsync(string endpoint, CancellationToken cancellation)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || cancellation.IsCancellationRequested) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        try
        {
            using var device = await BluetoothRead.WaitAsync(BluetoothLEDevice.FromIdAsync(endpoint), token);
            if (device == null || !device.DeviceInformation.Pairing.IsPaired ||
                device.ConnectionStatus != BluetoothConnectionStatus.Connected) return null;

            var services = await BluetoothRead.WaitAsync(device.GetGattServicesForUuidAsync(
                GattServiceUuids.Battery, BluetoothCacheMode.Cached), token, ReleaseServices);
            try
            {
                if (services.Status != GattCommunicationStatus.Success) return null;
                foreach (var service in services.Services)
                {
                    var levels = await BluetoothRead.WaitAsync(service.GetCharacteristicsForUuidAsync(
                        GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Cached), token);
                    if (levels.Status != GattCommunicationStatus.Success) continue;
                    foreach (var level in levels.Characteristics)
                    {
                        var result = await BluetoothRead.WaitAsync(level.ReadValueAsync(BluetoothCacheMode.Uncached), token);
                        if (result.Status != GattCommunicationStatus.Success ||
                            result.Value == null || result.Value.Length != 1) continue;
                        using var reader = DataReader.FromBuffer(result.Value);
                        var percent = reader.ReadByte();
                        if (percent <= 100) return percent;
                    }
                }
            }
            finally { ReleaseServices(services); }
        }
        catch (Exception)
        {
            // A disconnect or denied Bluetooth access can interrupt any WinRT call.
        }
        return null;
    }
}
