using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Enumeration;

// Only called after the user explicitly confirms a repair in the dashboard.
internal static class PairingRepair
{
    private const string Name = "Xbox Wireless Controller";
    private const string Mac = @"(?:[0-9a-f]{2}:){5}[0-9a-f]{2}";
    private const string Retry = "Unpaired. Hold Pair until it flashes, then retry.";
    private const string Check = "Check pairing in Windows Bluetooth settings.";
    private static int running;

    private static bool Matches(DeviceInformation device, string endpoint) =>
        device != null && string.Equals(device.Id, endpoint, StringComparison.OrdinalIgnoreCase)
        && device.Name == Name;

    private static async Task<DeviceInformation> Lookup(string endpoint, CancellationToken token) =>
        await DeviceInformation.CreateFromIdAsync(endpoint, Array.Empty<string>(),
            DeviceInformationKind.AssociationEndpoint).AsTask(token);

    // Windows may still return the old paired endpoint while removing its device nodes.
    private static async Task<DeviceInformation> WaitForState(string endpoint, bool paired)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            do
            {
                DeviceInformation device = null;
                try { device = await Lookup(endpoint, timeout.Token); }
                catch (Exception e) when (e.HResult == unchecked((int)0x80070490))
                {
                    // The endpoint can briefly disappear as Windows rebuilds it.
                }
                if (Matches(device, endpoint) && device.Pairing.IsPaired == paired &&
                    (paired || device.Pairing.CanPair)) return device;
                await Task.Delay(350, timeout.Token);
            } while (!timeout.IsCancellationRequested);
        }
        catch (OperationCanceledException) { }
        return null;
    }

    public static async Task<string> RunAsync(string endpoint, Action<string> report)
    {
        var match = Regex.Match(endpoint ?? "", @"\ABluetoothLE#BluetoothLE" + Mac +
            "-(" + Mac + @")\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success) return "Check the saved Bluetooth controller.";
        var remote = Convert.ToUInt64(match.Groups[1].Value.Replace(":", ""), 16);
        if (remote == 0 || remote == 0xffffffffffffUL) return "Invalid controller address.";
        if (Interlocked.Exchange(ref running, 1) != 0) return "Repair is already running.";

        BluetoothLEAdvertisementWatcher watcher = null;
        string fallback = "Check Bluetooth and try again.";
        try
        {
            var seen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
            watcher.Received += (_, e) =>
            {
                if (e.BluetoothAddress != remote) return;
                if (e.AdvertisementType == BluetoothLEAdvertisementType.ConnectableUndirected ||
                    (e.AdvertisementType == BluetoothLEAdvertisementType.ScanResponse &&
                     e.Advertisement.LocalName == Name)) seen.TrySetResult(true);
            };
            watcher.Stopped += (_, __) => seen.TrySetResult(false);
            report?.Invoke("Hold Pair until the light flashes fast");
            watcher.Start();
            if (await Task.WhenAny(seen.Task, Task.Delay(40000)) != seen.Task) return "No signal. Hold Pair and retry.";
            if (!await seen.Task) return fallback;

            report?.Invoke("Checking the saved Xbox controller");
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
            {
                var device = await Lookup(endpoint, timeout.Token);
                if (!Matches(device, endpoint)) return "Could not verify this Xbox controller.";
                if (device.Pairing.IsPaired)
                {
                    report?.Invoke("Refreshing the saved pairing");
                    device = await Lookup(endpoint, timeout.Token);
                    if (!Matches(device, endpoint) || !device.Pairing.IsPaired ||
                        watcher.Status != BluetoothLEAdvertisementWatcherStatus.Started)
                        return "Controller changed. Please retry.";
                    fallback = Check;
                    var removal = await device.Pairing.UnpairAsync();
                    if (removal.Status != DeviceUnpairingResultStatus.Unpaired &&
                        removal.Status != DeviceUnpairingResultStatus.AlreadyUnpaired) return Check;
                }
            }

            fallback = Retry;
            await Task.Delay(1500);
            var target = await WaitForState(endpoint, false);
            if (target == null) return Retry;
            report?.Invoke("Pairing the Xbox controller");
            var custom = target.Pairing.Custom;
            void Confirm(DeviceInformationCustomPairing sender, DevicePairingRequestedEventArgs e)
            {
                if (e.PairingKind == DevicePairingKinds.ConfirmOnly &&
                    Matches(e.DeviceInformation, endpoint)) e.Accept();
            }
            custom.PairingRequested += Confirm;
            try
            {
                var result = await custom.PairAsync(DevicePairingKinds.ConfirmOnly);
                if (result.Status != DevicePairingResultStatus.Paired &&
                    result.Status != DevicePairingResultStatus.AlreadyPaired) return Retry;
            }
            finally { custom.PairingRequested -= Confirm; }

            fallback = Check;
            report?.Invoke("Verifying the new pairing");
            return await WaitForState(endpoint, true) != null ? "Paired. Move a stick to test input." : Check;
        }
        catch (Exception) { return fallback; }
        finally
        {
            try { watcher?.Stop(); } catch (Exception) { }
            Interlocked.Exchange(ref running, 0);
        }
    }
}
