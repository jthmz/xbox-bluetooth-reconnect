<div align="center">
  <img src="https://raw.githubusercontent.com/jthmz/xbox-bluetooth-reconnect/main/assets/mark.png" width="76" height="76" alt="">
  <h1>Xbox Bluetooth Reconnect</h1>
  <p><strong>Windows says connected. Is your controller sending input?</strong></p>
  <p>Move a stick. Watch the controller mirror your hands.<br>See the Bluetooth link, game input and battery in one place.</p>
  <p>
    <a href="https://github.com/jthmz/xbox-bluetooth-reconnect/releases/latest/download/XboxBluetoothReconnect-win-x64.zip"><strong>Download for Windows x64 ↓</strong></a>
    &nbsp; · &nbsp; <a href="#quick-start">Quick start</a>
    &nbsp; · &nbsp; <a href="#when-the-light-keeps-flashing">Troubleshooting</a>
    &nbsp; · &nbsp; <a href="https://github.com/jthmz/xbox-bluetooth-reconnect/releases">Releases</a>
  </p>
  <img src="https://raw.githubusercontent.com/jthmz/xbox-bluetooth-reconnect/main/assets/dashboard.png" width="100%" alt="Dashboard preview showing a controller with highlighted inputs, Bluetooth linked, game input responding, a battery percentage and a rolling input graph.">
  <p><sub>Dashboard preview with simulated input &nbsp; · &nbsp; Windows x64 &nbsp; · &nbsp; No admin rights required</sub></p>
</div>

## Quick start

You need a Bluetooth LE Xbox Wireless Controller, a Bluetooth adapter and .NET Framework 4.8.1. The app was tested on Windows 11 x64. It works with one saved controller at a time.

1. Pair the controller in **Settings → Bluetooth & devices**. Leave USB unplugged for a wireless test.
2. [Download the Windows package](https://github.com/jthmz/xbox-bluetooth-reconnect/releases/latest/download/XboxBluetoothReconnect-win-x64.zip) and extract it. Choose the **win-x64** ZIP under Assets if you visit the release page.
3. Open PowerShell in the extracted folder. Review the installer, then run the command below.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\install.ps1
```

The dashboard opens immediately. You also get a **desktop shortcut**, a **Start menu entry** and a small **tray icon** at sign-in. Close the window to return to the tray. Double-click the tray icon to bring it back.

The release is unsigned. The release notes include the ZIP's SHA-256 checksum. If Windows blocks downloaded scripts, follow your organization's policy or [build from source](#build-from-source). Add `-WhatIf` to preview the installation without writing files.

## Read the dashboard

| Indicator | What it tells you |
| --- | --- |
| **Bluetooth** | Windows reports a link to the selected Bluetooth device. |
| **Game input** | **Untested** means Windows sees a gamepad and is waiting for a deliberate input. **Responding** means the app observed a stick, trigger or button change. **Idle** follows a few seconds of inactivity. |
| **Battery** | The controller's reported charge. A dash means no reading is available. |
| **Input activity** | The last ten seconds of stick deflection, trigger pressure and button presses, kept in memory while the dashboard is visible. |
| **Trigger bars** | Independent left and right trigger travel from 0% to 100%. |

Windows exposes game input through XInput slots. A slot has no Bluetooth address. Disconnect other gamepads, USB cables and virtual controllers when checking a specific controller. The dashboard declines to choose between multiple active slots. A flat graph is normal when you are not touching anything.

## When the light keeps flashing

| What you see | What to try |
| --- | --- |
| Slow blink | Press **Xbox** once if the controller is off. Make sure Bluetooth is on. Try **Retry connection**. |
| Linked, but no activity | Move a stick. If the diagram stays still, hold **Xbox** until the light goes out. Wait five seconds and press **Xbox** once. |
| Windows reconnects more reliably on its own | Turn **Auto reconnect** off. The dashboard still works and the preference survives sign-in. |
| Rapid flashing after holding Pair | The controller is advertising for pairing. Use **Pair again** only if you intend to replace the saved pairing. |
| Input works here but a game ignores it | Check the game's selected controller, remapping tools and any virtual gamepads. |

**Retry connection** renews a Bluetooth request and leaves the pairing intact. **Pair again** is a separate, manual repair. It asks for confirmation, waits for the saved Bluetooth address and checks the device name and endpoint before attempting removal. If removal succeeds but pairing fails, hold the top **Pair** button until the light flashes rapidly and retry, or add the controller in Windows Settings. You may need USB in the meantime.

### What runs in the background

When enabled, the app asks Windows to reconnect to the saved controller using [GattSession.MaintainConnection](https://learn.microsoft.com/en-us/uwp/api/windows.devices.bluetooth.genericattributeprofile.gattsession.maintainconnection). It releases its request shortly after a link is established and checks again after sleep. It cannot turn a controller on, repair a driver or guarantee that a game will receive input.

- No system service, driver installation, automatic unpairing or radio resets.
- No network service, analytics or stored button history. Input sampling stops when the window is hidden or minimized.
- Settings live in `%LOCALAPPDATA%\XboxBluetoothReconnect`. **Keep `Controller.id` private.** It contains both Bluetooth addresses. `Status.txt` holds the most recent helper state.

<details>
<summary><strong>Multiple paired controllers</strong></summary>

The installer stops if it finds more than one match. List your local device IDs, then pass the exact one to the installer. Keep these IDs out of public issues.

```powershell
Get-PnpDevice -PresentOnly -Class Bluetooth |
    Where-Object FriendlyName -eq 'Xbox Wireless Controller' |
    Select-Object FriendlyName, InstanceId
```

Append `-InstanceId '<full instance ID>'` to the installation command. Include `-Upgrade` when switching an existing installation.

</details>

<details>
<summary><strong>Optional radio check</strong></summary>

The included console utility listens passively for the configured controller. It reports a count and peak signal strength. An already connected controller may stop advertising.

```powershell
& "$env:LOCALAPPDATA\XboxBluetoothReconnect\PadSignal.exe" 7
```

</details>

## Update or remove

Choose **Exit until next sign-in** from the tray menu first. Run the command you need from the extracted release folder.

```powershell
# Update in place
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\install.ps1 -Upgrade

# Remove the app and its shortcuts
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\uninstall.ps1
```

**Remove from startup and exit** only removes the sign-in shortcut. Uninstalling the app leaves your Windows Bluetooth pairing in place.

## Build from source

Use Visual Studio 2019 16.8 or later, or Visual Studio Build Tools with the desktop C# compiler. Install the .NET Framework 4.8.1 Developer Pack and a Windows 10 or 11 SDK with WinRT metadata. The build locates the local compiler, reference assemblies and SDK. It requires no package restore.

```powershell
git clone https://github.com/jthmz/xbox-bluetooth-reconnect.git
Set-Location xbox-bluetooth-reconnect
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\install.ps1
```

The build writes `bin\XboxReconnect.exe` and `bin\PadSignal.exe`. The installer creates the local controller configuration.

---

<sub>Independent Windows utility. Xbox and Windows are trademarks of Microsoft. This project is not affiliated with or endorsed by Microsoft.</sub>
