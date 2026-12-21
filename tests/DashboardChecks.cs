using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using Sample = ControllerTelemetry.Sample;

// Offline tests only. The form is never shown, so no live XInput or Bluetooth reads run.
internal static class DashboardChecks
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    static int checks;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        checks++;
    }

    static Sample Pad(uint packet, ushort buttons = 0, float x = 0, float lt = 0, uint slot = 0) =>
        new Sample { Online = true, Packet = packet, Slot = slot, Buttons = buttons, LX = x, LT = lt,
                     HasInput = buttons != 0 || Math.Abs(x) > .24f || lt > 30f/255 };

    static void VerifyInput()
    {
        var a = new InputActivity();
        const ushort A = 0x1000;
        a.Observe(Pad(42, A, .6f), 0);
        a.Observe(Pad(42, A, .6f), 200);
        Check(!a.Tested && a.Trace.Max() == 0, "A held first packet cannot prove fresh input");
        a.Observe(Pad(43, A, .61f), 230);
        Check(!a.Tested, "Axis noise while holding a button");
        a.Observe(Pad(44), 290);
        Check(a.Status(290) == "Responding" && a.Trace.Last() == 1, "Physical release");
        a.Observe(Pad(44), 3300);
        Check(a.Status(3300) == "Idle", "Static packet expires");
        a.Observe(Pad(45, A), 3410);
        a.Observe(Pad(46), 3430);
        Check(a.Trace.Last() == 1, "Tap survives release in same bucket");
        a.Observe(Pad(46), 13400);
        Check(a.Trace.Max() == 0, "Delayed timer ages out ten seconds of history");
        a.Observe(Pad(47, x:.21f), 13500);
        Check(!a.Recent(13500), "Inside stick dead zone");
        a.Observe(Pad(48, x:.51f), 13600);
        Check(a.Recent(13600), "Stick movement");
        for (uint i = 1; i <= 6; i++) a.Observe(Pad(48+i, x:.51f+i*.01f), 13600+i*40);
        Check(a.LastChange > 13600, "Slow movement accumulates");
        a.Observe(Pad(60, slot:2), 14000);
        Check(!a.Tested && a.Trace.Max() == 0, "Different XInput slot resets history");
        a.Observe(Pad(61, lt:.1f, slot:2), 14040);
        Check(!a.Tested, "Trigger rests within dead zone");
        a.Observe(Pad(62, lt:.6f, slot:2), 14080);
        Check(a.Trace.Last() == .6f, "Trigger activity");
        a.Observe(new Sample { Multiple = true }, 14120);
        Check(a.Status(14120) == "Multiple pads" && !a.Tested && a.Trace.Max() == 0, "Ambiguity");
        a.Observe(Pad(uint.MaxValue), 14200);
        Check(a.Status(14200) == "Untested", "New baseline");
        a.Observe(Pad(0, A), 14240);
        Check(a.Recent(14240), "Packet rollover");
        a.Observe(default, 14300);
        Check(a.Status(14300) == "Unavailable" && a.Trace.Max() == 0, "Disconnect");
        a.Observe(Pad(1, A), 14400);
        a.Observe(Pad(1, A), 20000);
        Check(!a.Tested, "Frozen reconnect");
        a.Observe(Pad(2, x:-1f), 20040);
        Check(a.Trace.Last() == 1, "Negative axis deflection charts as a positive magnitude");
        a.Reset();
        Check(!a.Current.Online && !a.Tested, "Reset on retry, hide or resume");
        a.Observe(Pad(1), 21000);
        a.Observe(Pad(2, A), 21015);
        for (long t = 21030; t <= 26000; t += 15) a.Observe(Pad(2, A), t);
        Check(a.Status(26000) == "Idle" && a.Current.Buttons == A &&
            a.Trace.Count(peak => peak > 0) == 1, "Five seconds holding A shows one peak and a static label");
    }

    static async Task VerifyCancellation()
    {
        using var stop = new CancellationTokenSource();
        int value = await BluetoothRead.WaitAsync(Task.FromResult(42).AsAsyncOperation(), stop.Token);
        Check(value == 42 && !BluetoothRead.Draining, "Completed Bluetooth read");
        var pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = BluetoothRead.WaitAsync(pending.Task.AsAsyncOperation(), stop.Token,
            v => late.TrySetResult(v));
        stop.Cancel();
        Check(await Task.WhenAny(result, Task.Delay(3000)) == result && result.IsCanceled,
            "Stop waiting when a Bluetooth read is cancelled");
        Check(BluetoothRead.Draining, "Delay pairing while an old driver read owns resources");
        pending.SetResult(35);
        Check(await Task.WhenAny(late.Task, Task.Delay(3000)) == late.Task && await late.Task == 35,
            "Dispose a late result without publishing it to the dashboard");
        Check(SpinWait.SpinUntil(() => !BluetoothRead.Draining, 2000), "Release repair guard");
    }

    static FieldInfo Field(string name) =>
        typeof(Dashboard).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);

    // A form's HWND is bounded by the desktop even if it is hidden. Paint its
    // client and the child controls to a separate surface for large DPI previews.
    sealed class Canvas : Control
    {
        internal void SavePreview(Dashboard form, Rectangle bounds, string filename)
        {
            using var b = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            using (var e = new PaintEventArgs(g, bounds))
            {
                g.Clear(form.BackColor);
                InvokePaint(form, e);
            }
            foreach (Control c in form.Controls) c.DrawToBitmap(b, c.Bounds);
            Check(b.Size == bounds.Size, "Preview uses the full client area");
            b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, filename + ".png"), ImageFormat.Png);
        }
    }

    static void VerifyForm(float scale)
    {
        using var form = new Dashboard(null, SystemIcons.Application, () => {}, () => {}, () => {}, scale);
        using var canvas = new Canvas();
        var bounds = new Rectangle(0, 0, (int)Math.Round(1056 * scale), (int)Math.Round(684 * scale));
        _ = form.Handle;
        foreach (Control c in form.Controls)
        {
            _ = c.Handle;
            Check(bounds.Contains(c.Bounds) && !string.IsNullOrEmpty(c.AccessibleName),
                $"Action {c.Text} at {c.Bounds} must fit {bounds} at {scale} and have an accessible label");
        }
        form.Apply(false, true, false, "Waiting for controller", "");
        Check(form.AccessibleDescription.Contains("Press Xbox"), "Wake guidance");
        if (scale == 1) canvas.SavePreview(form, bounds, "offline");
        form.Apply(true, true, false, "Bluetooth connected", "");
        Check(form.AccessibleDescription.Contains("Waiting for Windows"), "Linked without XInput");
        Check(!((System.Windows.Forms.Timer)Field("clock").GetValue(form)).Enabled,
            "Hidden windows never start input polling, even on a Bluetooth link");
        var activity = (InputActivity)Field("activity").GetValue(form);
        for (uint i = 0; i < 99; i++)
        {
            double wave = (i < 6 || (i > 25 && i < 34) || (i > 56 && i < 68)) ? 0 :
                Math.Abs(Math.Sin(i*.163))*.54 + Math.Abs(Math.Sin(i*.51))*.17 + .10;
            ushort keys = (ushort)(i == 19 || i == 41 || i == 84 ? 0x1000 : 0);
            activity.Observe(Pad(i, keys, lt:(float)wave), i*100);
        }
        activity.Observe(new Sample { Online=true, Packet=100, LX=.51f, LY=.66f, RX=-.21f,
            RY=-.42f, LT=.34f, RT=.77f, HasInput=true, Buttons=0x1200 }, 9900);
        Field("now").SetValue(form, 9900L);
        Field("battery").SetValue(form, (int?)92);
        canvas.SavePreview(form, bounds, scale == 1.25f ? "dashboard" : "dashboard-" + (int)(100*scale));
        form.Apply(false, false, true, "Looking for controller", "");
        Check(!activity.Tested && Field("battery").GetValue(form) == null, "Clear evidence on repair");
        Check(form.Controls.Cast<Control>().All(c => !c.Enabled), "Disable all actions during repair");
        form.Apply(false, false, false, "Reconnect unavailable", "");
        Check(form.AccessibleDescription.Contains("Settings") && form.Controls.Cast<Control>().All(c => c.Enabled),
            "Explain adapter errors and restore actions");
    }

    [STAThread] static int Main()
    {
        try
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            VerifyInput();
            Task.Run(VerifyCancellation).GetAwaiter().GetResult();
            using (var actual = new Dashboard(null, SystemIcons.Application, () => {}, () => {}, () => {}))
            {
                _ = actual.Handle;
                Check(actual.Controls.Cast<Control>().All(c => actual.ClientRectangle.Contains(c.Bounds)),
                    "Automatic desktop size must fit all actions on the current screen");
            }
            foreach (var scale in new[] { .8f, 1f, 1.25f, 1.5f, 2f }) VerifyForm(scale);
            Console.WriteLine(checks + " offline checks passed. Dashboard previews saved in bin.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
