using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

internal static class ControllerSetup
{
    private const string Title = "Xbox Bluetooth Reconnect";
    private const string Name = "Xbox Wireless Controller";
    private const string Mac = @"(?:[0-9a-f]{2}:){5}[0-9a-f]{2}";
    private static readonly Regex Endpoint = new Regex(
        @"\ABluetoothLE#BluetoothLE" + Mac + "-" + Mac + @"\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Resolve(string configPath, bool silent)
    {
        try
        {
            // A missing controller, including one that is switched off, is never
            // grounds for replacing an existing choice with a different device.
            if (File.Exists(configPath))
            {
                string saved = File.ReadAllText(configPath);
                if (Endpoint.IsMatch(saved)) return saved;
                if (!silent) MessageBox.Show("Controller.id is invalid. Restore the saved file or move it aside to choose again.", Title);
                return null;
            }

            while (true)
            {
                var candidates = Discover();
                if (candidates?.Count != 1 && silent) return null;
                string selected;
                if (candidates?.Count == 1) selected = candidates[0];
                else
                {
                    int index = Prompt(candidates);
                    if (index == -1) return null;
                    if (index == -2) continue;
                    selected = candidates[index];
                }
                Save(configPath, selected);
                return selected;
            }
        }
        catch (Exception)
        {
            if (!silent) MessageBox.Show("Could not read or save Controller.id. Check the app folder and try again.", Title);
            return null;
        }
    }

    private static List<string> Discover()
    {
        // Main runs on an STA before the message pump starts. Keep all WinRT
        // operations and device access on an MTA worker and return plain IDs.
        using var cancel = new CancellationTokenSource();
        var token = cancel.Token;
        var worker = Task.Factory.StartNew(() =>
        {
            var selector = BluetoothLEDevice.GetDeviceSelectorFromPairingState(true);
            var devices = DeviceInformation.FindAllAsync(selector, Array.Empty<string>(),
                DeviceInformationKind.AssociationEndpoint).AsTask(token).GetAwaiter().GetResult();
            var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var device in devices)
                if (device.Name == Name && device.Pairing.IsPaired && Endpoint.IsMatch(device.Id))
                    matches.Add(device.Id);
            var ids = new List<string>(matches);
            ids.Sort(StringComparer.OrdinalIgnoreCase);
            return ids;
        }, token, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        try
        {
            if (worker.Wait(TimeSpan.FromSeconds(12))) return worker.Result;
            cancel.Cancel();
        }
        catch (AggregateException) { }
        return null;
    }

    private static void Save(string path, string endpoint)
    {
        // Same-directory Move publishes the complete file and never replaces
        // an ID created by a concurrent install.
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = Encoding.UTF8.GetBytes(endpoint);
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream) stream.Write(bytes, 0, bytes.Length);
            File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    // A negative result means cancel (-1) or retry discovery (-2).
    private static int Prompt(List<string> candidates)
    {
        bool choose = candidates != null && candidates.Count > 1;
        using var dialog = new Form
        {
            Text = Title, Font = SystemFonts.MessageBoxFont, AutoScaleMode = AutoScaleMode.Font,
            ClientSize = new Size(410, 146), StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false
        };
        var message = new Label
        {
            Left = 18, Top = 16, Width = 376, Height = 40,
            Text = choose ? "Choose a controller by the last digits of its Bluetooth address."
                : candidates == null ? "Windows could not check paired controllers. Check Bluetooth and retry."
                : "Pair your Xbox Wireless Controller in Windows, then select Retry."
        };
        var accept = new Button { Left = 212, Top = 101, Width = 88, Height = 29,
            Text = choose ? "Choose" : "Retry", Enabled = !choose, DialogResult = DialogResult.OK };
        var cancel = new Button { Left = 306, Top = 101, Width = 88, Height = 29,
            Text = "Cancel", DialogResult = DialogResult.Cancel };
        dialog.Controls.AddRange(new Control[] { message, accept, cancel });
        dialog.AcceptButton = accept;
        dialog.CancelButton = cancel;
        ComboBox list = null;
        if (choose)
        {
            list = new ComboBox { Left = 18, Top = 57, Width = 376, DropDownStyle = ComboBoxStyle.DropDownList };
            foreach (string id in candidates)
            {
                string label = Name + "  ·  " + id.Substring(id.Length - 8).ToUpperInvariant();
                if (list.Items.Contains(label))
                {
                    list.Dispose();
                    MessageBox.Show("Two controllers have the same address ending. Use install.ps1 with -InstanceId to select one.", Title);
                    return -1;
                }
                list.Items.Add(label);
            }
            list.SelectedIndexChanged += (s, e) => accept.Enabled = list.SelectedIndex >= 0;
            dialog.Controls.Add(list);
        }
        else
        {
            var link = new LinkLabel { Left = 18, Top = 57, AutoSize = true, Text = "Open Bluetooth settings" };
            link.LinkClicked += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true }); }
                catch (Exception) { message.Text = "Open Bluetooth in Windows Settings, pair your controller, then select Retry."; }
            };
            dialog.Controls.Add(link);
        }
        if (dialog.ShowDialog() != DialogResult.OK) return -1;
        return choose ? list.SelectedIndex : -2;
    }
}
