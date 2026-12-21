using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using Windows.Devices.Bluetooth.Advertisement;

// Optional passive radio check. No connections, saved results or nearby device names.
internal static class PadSignal
{
    static int Main(string[] args)
    {
        int seconds = 7;
        if (args.Length > 1 || (args.Length == 1 &&
            (!int.TryParse(args[0], out seconds) || seconds < 1 || seconds > 60)))
        {
            Console.Error.WriteLine("Usage: PadSignal.exe [1-60 seconds]");
            return 2;
        }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "XboxBluetoothReconnect", "Controller.id");
        string id;
        try { id = File.ReadAllText(path).Trim(); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Could not read the saved controller. Open Xbox Bluetooth Reconnect and try again.");
            return 2;
        }
        const string address = @"(?:[a-f0-9]{2}:){5}[a-f0-9]{2}";
        var match = Regex.Match(id, @"\ABluetoothLE#BluetoothLE" + address + "-(" + address + @")\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success)
        {
            Console.Error.WriteLine("Install Xbox Bluetooth Reconnect first.");
            return 2;
        }

        var remote = Convert.ToUInt64(match.Groups[1].Value.Replace(":", ""), 16);
        BluetoothLEAdvertisementWatcher watcher = null;
        try
        {
            watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Passive };
            var guard = new object();
            int matched = 0, peak = -130;
            watcher.Received += (_, e) =>
            {
                if (e.BluetoothAddress != remote) return;
                lock (guard)
                {
                    matched++;
                    peak = Math.Max(peak, e.RawSignalStrengthInDBm);
                }
            };
            watcher.Start();
            Console.WriteLine($"Listening for the saved controller for {seconds} seconds.");
            Thread.Sleep(1000 * seconds);
            if (watcher.Status != BluetoothLEAdvertisementWatcherStatus.Started)
            {
                Console.Error.WriteLine("Scan unavailable. Check the Bluetooth radio.");
                return 1;
            }
            lock (guard) Console.WriteLine(matched > 0
                ? $"Matching advertisements: {matched}. Peak signal: {peak} dBm."
                : "No matching advertisements. A connected controller can be silent.");
            return 0;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("Windows could not scan for Bluetooth advertisements.");
            return 1;
        }
        finally
        {
            try { watcher?.Stop(); } catch (Exception) { }
        }
    }
}
