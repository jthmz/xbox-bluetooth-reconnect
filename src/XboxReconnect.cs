using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Timer = System.Windows.Forms.Timer;

internal sealed class Reconnect : ApplicationContext
{
    const string Title = "Xbox Bluetooth Reconnect";
    const string Key = @"Local\XboxReconnect.58dd9347.1";
    static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string StatusPath = Path.Combine(Home, "Status.txt");
    static readonly string PausedPath = Path.Combine(Home, "Paused.flag");
    static readonly string Shortcut = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup), Title + ".lnk");

    readonly NotifyIcon tray = new NotifyIcon();
    readonly Timer timer = new Timer { Interval = 1000 };
    readonly ToolStripMenuItem status = new ToolStripMenuItem { Enabled = false };
    readonly ToolStripMenuItem pause = new ToolStripMenuItem();
    readonly ToolStripMenuItem retry = new ToolStripMenuItem("Retry Bluetooth");
    readonly EventWaitHandle exit = new EventWaitHandle(false, EventResetMode.AutoReset, Key + ".exit");
    readonly EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, Key + ".show");
    readonly Icon idle = CreateIcon(Color.FromArgb(250,182,50));
    readonly Icon live = CreateIcon(Color.FromArgb(39,226,159));
    readonly Icon off = CreateIcon(Color.LightGray);
    readonly Dashboard window;
    readonly Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
    readonly string endpoint;
    bool automatic = !File.Exists(PausedPath);
    bool closing, repairing, linked;
    CancellationTokenSource pendingCheck;
    string note = "";
    bool requested;
    DateTime next, retryUntil, releaseAt, noteUntil;
    BluetoothLEDevice device;
    GattSession session;
    int generation;

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    static Icon CreateIcon(Color color)
    {
        using var b = new Bitmap(32, 32);
        using var g = Graphics.FromImage(b);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        Dashboard.DrawMark(g, 0, 0, 32);
        using var fill = new SolidBrush(color);
        g.FillEllipse(fill, 20, 20, 11, 11);
        g.DrawEllipse(Pens.White, 20, 20, 11, 11);
        var h = b.GetHicon();
        try { using var icon = Icon.FromHandle(h); return (Icon)icon.Clone(); }
        finally { DestroyIcon(h); }
    }

    [STAThread] static int Main(string[] args)
    {
        bool startup = Array.IndexOf(args, "--tray") >= 0;
        bool stop = Array.IndexOf(args, "--exit") >= 0;
        using var mutex = new Mutex(true, Key, out bool first);
        if (!first || stop)
        {
            if (!first && (!startup || stop))
            {
                using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, Key + (stop ? ".exit" : ".show"));
                signal.Set();
            }
            return 0;
        }
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string id = Path.Combine(Home, "Controller.id");
        string saved = ControllerSetup.Resolve(id, startup);
        if (saved == null) return 1;
        using var app = new Reconnect(saved, startup);
        Application.Run(app);
        return 0;
    }

    Reconnect(string id, bool startup)
    {
        endpoint = id;
        window = new Dashboard(endpoint, appIcon ?? idle, Retry, Toggle, Repair);
        var handle = window.Handle;
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open dashboard", null, (s, e) => window.Open());
        menu.Items.Add(status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(retry);
        menu.Items.Add(pause);
        retry.Click += (s, e) => Retry();
        pause.Click += (s, e) => Toggle();
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Remove from startup and exit", null, (s,e) => RemoveStartup());
        menu.Items.Add("Exit until next sign-in", null, (s,e) => { if (!repairing) ExitThread(); });
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (s, e) => window.Open();
        Update("Starting");
        tray.Visible = true;
        SystemEvents.PowerModeChanged += PowerChanged;
        timer.Tick += (s, e) => Tick();
        timer.Start();
        if (!startup) window.Open();
        window.BeginInvoke(new Action(Tick));
    }

    void Update(string state)
    {
        if (closing) return;
        string full = state + (automatic || repairing ? "" : " · Auto off");
        var icon = !automatic ? off : linked ? live : idle;
        pause.Text = automatic ? "Pause reconnect" : "Resume reconnect";
        retry.Enabled = pause.Enabled = !repairing;
        if (status.Text != full || tray.Icon != icon || requested != (session != null))
        {
            requested = session != null;
            status.Text = full;
            tray.Icon = icon;
            string tip = Title + " - " + full;
            tray.Text = tip.Substring(0, Math.Min(63, tip.Length));
            try
            {
                File.WriteAllText(StatusPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + full +
                    Environment.NewLine + "MaintainConnection requested: " + (session != null) + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        window.Apply(linked, automatic, repairing, state, DateTime.UtcNow < noteUntil ? note : "");
    }

    void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume || closing) return;
        try { window.BeginInvoke(new Action(Resume)); } catch (InvalidOperationException) { }
    }

    void Resume()
    {
        if (closing || repairing) return;
        // The link may look unchanged even when Windows reassigned the input slot.
        linked = false;
        retryUntil = noteUntil = DateTime.MinValue;
        window.ResetInput();
        Refresh();
    }

    void CancelCheck()
    {
        generation++;
        pendingCheck?.Cancel();
        Release();
    }

    void Refresh()
    {
        if (closing || repairing) return;
        CancelCheck();
        next = DateTime.MinValue;
        Update(linked ? "Bluetooth connected" : "Checking Bluetooth");
        Tick();
    }

    void Toggle()
    {
        if (repairing) return;
        try
        {
            if (automatic) File.WriteAllText(PausedPath, "Paused");
            else File.Delete(PausedPath);
        }
        catch (Exception e) { MessageBox.Show(window, e.Message, Title); return; }
        automatic = !automatic;
        retryUntil = DateTime.MinValue;
        noteUntil = DateTime.MinValue;
        Refresh();
    }

    void Retry()
    {
        if (closing || repairing) return;
        retryUntil = DateTime.UtcNow.AddSeconds(25);
        note = "Retrying Bluetooth. Move a stick to check input.";
        noteUntil = DateTime.UtcNow.AddSeconds(6);
        linked = false;
        window.ResetInput();
        Refresh();
    }

    bool ReadingBluetooth => pendingCheck != null || window.ReadingBattery || BluetoothRead.Draining;

    async void Repair()
    {
        if (repairing || closing) return;
        if (MessageBox.Show(window,
            "Hold the controller’s Pair button until the light flashes rapidly, then choose OK.\n\n" +
            "This will remove and rebuild the saved Xbox pairing if the controller is detected. " +
            "If it fails, you may need USB or Windows Bluetooth settings to reconnect.",
            "Pair this controller again?", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        repairing = true;
        linked = false;
        retryUntil = noteUntil = DateTime.MinValue;
        CancelCheck();
        window.ResetInput();
        Update("Preparing to pair");
        try
        {
            for (int i = 0; i < 80 && ReadingBluetooth; i++) await Task.Delay(150);
            if (ReadingBluetooth) { note = "Bluetooth is busy. Please try again."; return; }
            note = await PairingRepair.RunAsync(endpoint, Update);
        }
        catch (Exception) { note = "Check pairing in Windows Bluetooth settings."; }
        finally
        {
            repairing = false;
            noteUntil = DateTime.UtcNow.AddSeconds(18);
            Refresh();
        }
    }

    void Release()
    {
        var s = session;
        var d = device;
        session = null;
        device = null;
        releaseAt = DateTime.MinValue;
        try { if (s != null) s.MaintainConnection = false; } catch (Exception) { }
        try { s?.Dispose(); } catch (Exception) { }
        try { d?.Dispose(); } catch (Exception) { }
    }

    async void Tick()
    {
        if (closing) return;
        if (show.WaitOne(0)) window.Open();
        if (repairing) return;
        if (exit.WaitOne(0)) { ExitThread(); return; }
        if (pendingCheck != null || DateTime.UtcNow < next) return;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        pendingCheck = timeout;
        var token = timeout.Token;
        int epoch = generation;
        bool stale() => epoch != generation || closing;
        try
        {
            const string key = "System.Devices.Aep.IsConnected";
            var info = await BluetoothRead.WaitAsync(DeviceInformation.CreateFromIdAsync(
                endpoint, new[] { key }, DeviceInformationKind.AssociationEndpoint), token);
            if (stale()) return;
            next = DateTime.UtcNow.AddSeconds(window.Visible || session != null ? 2 : 6);
            if (info == null || !string.Equals(info.Id, endpoint, StringComparison.OrdinalIgnoreCase) ||
                !info.Pairing.IsPaired)
            {
                linked = false;
                Release();
                Update("Pairing needed");
                return;
            }

            if (info.Properties.TryGetValue(key, out var value) && value is bool connected)
                linked = connected;
            else
            {
                using var probe = await BluetoothRead.WaitAsync(BluetoothLEDevice.FromIdAsync(endpoint), token);
                if (stale()) return;
                linked = probe?.ConnectionStatus == BluetoothConnectionStatus.Connected;
            }
            // Request a link only while waiting for the controller or during a manual retry.
            // Once connected, release our GATT session and let Windows own the input link.
            bool manual = DateTime.UtcNow < retryUntil;
            if (!automatic && !manual) Release();
            if (session == null && ((!linked && automatic) || manual))
            {
                var d = await BluetoothRead.WaitAsync(BluetoothLEDevice.FromIdAsync(endpoint), token);
                if (stale()) { d?.Dispose(); return; }
                if (d == null) { Update("Waiting for Bluetooth"); return; }
                device = d;
                var g = await BluetoothRead.WaitAsync(GattSession.FromDeviceIdAsync(d.BluetoothDeviceId), token);
                if (stale()) { g?.Dispose(); return; }
                session = g;
                if (g == null || !g.CanMaintainConnection)
                {
                    Release();
                    next = DateTime.UtcNow.AddSeconds(15);
                    Update("Reconnect unavailable");
                    return;
                }
                g.MaintainConnection = true;
            }
            if (session != null)
            {
                if (!linked) releaseAt = DateTime.MinValue;
                else if (releaseAt == DateTime.MinValue) releaseAt = DateTime.UtcNow.AddSeconds(3);
                else if (DateTime.UtcNow >= releaseAt)
                {
                    retryUntil = DateTime.MinValue;
                    Release();
                }
                if (session != null && !session.MaintainConnection) Release();
            }
            Update(linked ? "Bluetooth connected" : "Waiting for controller");
        }
        catch (Exception)
        {
            if (!stale())
            {
                linked = false;
                Release();
                next = DateTime.UtcNow.AddSeconds(8);
                Update("Checking Bluetooth");
            }
        }
        finally { pendingCheck = null; }
    }

    void RemoveStartup()
    {
        if (repairing || MessageBox.Show("Remove the sign-in shortcut and exit? Your Bluetooth pairing will stay saved.",
            Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            if (File.Exists(Shortcut))
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                string target = shell.CreateShortcut(Shortcut).TargetPath;
                if (!String.Equals(target, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The shortcut points to a different program.");
                File.Delete(Shortcut);
            }
            ExitThread();
        }
        catch (Exception e) { MessageBox.Show(e.Message, Title); }
    }

    protected override void ExitThreadCore()
    {
        if (closing) return;
        timer.Stop();
        CancelCheck();
        Update("Stopped");
        closing = true;
        SystemEvents.PowerModeChanged -= PowerChanged;
        window.Dispose();
        tray.Visible = false;
        tray.ContextMenuStrip.Dispose();
        tray.Dispose();
        appIcon?.Dispose();
        idle.Dispose();
        live.Dispose();
        off.Dispose();
        timer.Dispose();
        exit.Dispose();
        show.Dispose();
        base.ExitThreadCore();
    }
}
