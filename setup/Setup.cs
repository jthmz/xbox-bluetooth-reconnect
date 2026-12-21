using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Xbox Bluetooth Reconnect Setup")]
[assembly: AssemblyProduct("Xbox Bluetooth Reconnect")]
[assembly: AssemblyDescription("Windows installer for Xbox Bluetooth Reconnect")]
[assembly: AssemblyCompany("jthmz")]

internal static class Setup
{
    const string Title = "Xbox Bluetooth Reconnect";
    const string ProductKey = @"Local\XboxReconnect.58dd9347.1";
    static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XboxBluetoothReconnect");
    static readonly string Program = Path.Combine(Folder, "XboxReconnect.exe");
    static readonly string StartupLink = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup), Title + ".lnk");

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    static extern int MsiQueryProductState(string product);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static int Main(string[] args)
    {
        bool quiet = args.Length == 1 && args[0] == "--quiet";
        bool check = args.Length == 1 && args[0] == "--check";
        if (args.Length > 0 && !quiet && !check) return 87;
        using var gate = new Mutex(true, ProductKey + ".setup", out bool primary);
        if (!primary) return 1618;
        if (quiet || check)
        {
            try { return Run(check, quiet, _ => { }); }
            catch (Exception e) { Console.Error.WriteLine(e.Message); return 1603; }
        }

        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        using var dialog = new Form {
            Text = Title + " Setup", Icon = icon, StartPosition = FormStartPosition.CenterScreen,
            AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96),
            ClientSize = new Size(474, 176), FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ControlBox = false,
            BackColor = Color.FromArgb(243,244,239), ForeColor = Color.FromArgb(32,36,35)
        };
        using var heading = new Font("Segoe UI", 16f, FontStyle.Bold);
        using var body = new Font("Segoe UI", 10f);
        using var logo = new Bitmap(Assembly.GetExecutingAssembly().GetManifestResourceStream("Mark"));
        var label = new Label { Left = 32, Top = 95, Width = 420, Height = 28, Font = body,
            Text = "Preparing your dashboard…" };
        dialog.Controls.AddRange(new Control[] {
            new PictureBox { Left = 30, Top = 30, Width = 45, Height = 45, SizeMode = PictureBoxSizeMode.Zoom, Image = logo },
            new Label { Left = 88, Top = 36, Width = 380, Height = 46, Text = Title, Font = heading },
            label,
            new ProgressBar { Left = 34, Top = 132, Width = 405, Height = 7, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 24 }
        });
        int result = 1603;
        dialog.Shown += async (_, __) => {
            try
            {
                result = await Task.Run(() => Run(false, false,
                    msg => dialog.BeginInvoke(new Action(() => label.Text = msg))));
                if (result == 3010)
                    MessageBox.Show(dialog, "Windows needs a restart to finish installation. Restart when your work is saved.", Title);
                else if (result != 0)
                    MessageBox.Show(dialog, result == 1618 ? "Another installation is in progress. Please retry later." :
                        $"Windows Installer returned {result}. Close the app and retry setup.", Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception e) { MessageBox.Show(dialog, e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { dialog.Close(); }
        };
        Application.Run(dialog);
        return result;
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    static string Digest(Stream stream)
    {
        using var hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
    }

    static void CheckPathIfPresent(string path, bool directory = false)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return;
        var attr = File.GetAttributes(path);
        if (attr.HasFlag(FileAttributes.ReparsePoint) || directory != attr.HasFlag(FileAttributes.Directory))
            throw new IOException("Unexpected shortcut or folder at " + path + ".");
    }

    static void VerifyDestination()
    {
        CheckPathIfPresent(Folder, true);
        foreach (var name in new[] { "XboxReconnect.exe", "PadSignal.exe", "Controller.id", "Status.txt", "Paused.flag" })
            CheckPathIfPresent(Path.Combine(Folder, name));

        foreach (var name in new[] { "XboxReconnect.exe", "PadSignal.exe" })
        {
            string path = Path.Combine(Folder, name);
            if (!File.Exists(path)) continue;
            var detail = FileVersionInfo.GetVersionInfo(path);
            bool legacy = false;
            if (name == "XboxReconnect.exe" && detail.ProductName != Title)
            {
                using var stream = File.OpenRead(path);
                legacy = Digest(stream) == "6DB55043CE744DD123D3A0BF56D416478A7C0817D6F086D8AC11E7BCFA66E49C";
            }
            if (!legacy && detail.ProductName != Title)
                throw new IOException("An unrelated file occupies " + path + ". Move it before installing.");
            if (!legacy && new Version(detail.FileMajorPart, detail.FileMinorPart, detail.FileBuildPart) >
                           Assembly.GetExecutingAssembly().GetName().Version)
                throw new IOException("A newer version is installed. Open the dashboard from the Start menu.");
        }
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach (var kind in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs,
                                      Environment.SpecialFolder.Startup })
        {
            var link = Path.Combine(Environment.GetFolderPath(kind), Title + ".lnk");
            CheckPathIfPresent(link);
            if (!File.Exists(link)) continue;
            dynamic current = shell.CreateShortcut(link);
            string target = current.TargetPath;
            string args = current.Arguments;
            if (!Same(target, Program) || (!string.IsNullOrEmpty(args) &&
                !(kind == Environment.SpecialFolder.Startup && args == "--tray")))
                throw new IOException("An unrelated shortcut occupies " + link + ". Move it before installing.");
        }
    }

    static void VerifyInstalledFile(string name, string expected)
    {
        string path = Path.Combine(Folder, name);
        CheckPathIfPresent(path);
        using var file = File.OpenRead(path);
        if (Digest(file) != expected)
            throw new IOException("The installed " + name + " differs from this installer. Run setup again to repair it.");
    }

    // The tray's "Remove from startup" action removes only this shortcut. MSI
    // recreates it on upgrade and repair. Respect that choice across updates.
    static void RestoreStartupOptOut()
    {
        CheckPathIfPresent(StartupLink);
        if (!File.Exists(StartupLink)) return;
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic shortcut = shell.CreateShortcut(StartupLink);
        if (!Same(shortcut.TargetPath, Program) || shortcut.Arguments != "--tray")
            throw new IOException("Check the sign-in shortcut in your Startup folder. An unexpected shortcut was left unchanged.");
        File.Delete(StartupLink);
    }

    static bool StopDashboard()
    {
        using var setup = Process.GetCurrentProcess();
        foreach (var app in Process.GetProcessesByName("XboxReconnect"))
        using (app)
        {
            try
            {
                if (app.HasExited || app.SessionId != setup.SessionId ||
                    !Same(app.MainModule?.FileName, Program)) continue;
            }
            catch (InvalidOperationException) when (app.HasExited) { continue; }
            catch (System.ComponentModel.Win32Exception) when (app.HasExited) { continue; }
            if (EventWaitHandle.TryOpenExisting(ProductKey + ".exit", out var signal))
                using (signal) signal.Set();
            if (!app.WaitForExit(7500))
                throw new IOException("Finish pairing, exit Xbox Reconnect from the tray, and retry setup.");
            return true;
        }
        return false;
    }

    static int Run(bool check, bool quiet, Action<string> report)
    {
        if (!Environment.Is64BitOperatingSystem)
            throw new NotSupportedException("This release requires 64-bit Windows.");
        var assembly = Assembly.GetExecutingAssembly();
        string folder = Path.Combine(Path.GetTempPath(), "XboxReconnect-" + Guid.NewGuid().ToString("N"));
        string package = Path.Combine(folder, "XboxReconnect.msi");
        Directory.CreateDirectory(folder);
        try
        {
            using (var ms = assembly.GetManifestResourceStream("Installer"))
            using (var writer = new FileStream(package, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                ms.CopyTo(writer);
            using (var stream = new FileStream(package, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (Digest(stream) != Payload.Msi) throw new InvalidDataException("Setup is damaged. Download the installer again.");
                if (check) return 0;
                VerifyDestination();
                report("Updating shortcuts and preparing the app…");
                bool repeat = MsiQueryProductState(Payload.ProductCode) == 5;
                bool startupDisabled = (repeat || File.Exists(Program)) && !File.Exists(StartupLink);
                bool running = StopDashboard();
                string args = "/i \"" + package + "\" /qn /norestart REBOOT=ReallySuppress MSIRESTARTMANAGERCONTROL=Disable";
                // A damaged executable can still report the current version.
                if (repeat) args += " REINSTALL=ALL REINSTALLMODE=vamus";
                using var installer = Process.Start(new ProcessStartInfo {
                    FileName = Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
                    Arguments = args, UseShellExecute = false, CreateNoWindow = true,
                    WorkingDirectory = Environment.SystemDirectory
                });
                installer.WaitForExit();
                if (startupDisabled && (installer.ExitCode == 0 || installer.ExitCode == 3010))
                    RestoreStartupOptOut();
                if (installer.ExitCode != 0) return installer.ExitCode;
                VerifyInstalledFile("XboxReconnect.exe", Payload.Dashboard);
                VerifyInstalledFile("PadSignal.exe", Payload.PadSignal);
                if (!quiet || running)
                {
                    report("Opening the dashboard…");
                    Process.Start(new ProcessStartInfo(Program, quiet ? "--tray" : "") {
                        UseShellExecute = false, WorkingDirectory = Folder
                    });
                }
            }
            return 0;
        }
        finally
        {
            try { File.Delete(package); Directory.Delete(folder, false); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
