<div align="center">
  <img src="https://raw.githubusercontent.com/jthmz/xbox-bluetooth-reconnect/main/assets/mark.png" width="76" height="76" alt="">
  <h1>Xbox Bluetooth Reconnect for Windows 11</h1>
  <p><strong>Your Xbox controller says connected, but your game gets no input?</strong></p>
  <p>Test your Xbox Wireless Controller with a live gamepad diagram, battery level and trigger meters.<br>Retry Bluetooth from the Windows tray without removing your pairing.</p>
  <p>
    <a href="https://github.com/jthmz/xbox-bluetooth-reconnect/releases/latest/download/XboxBluetoothReconnect-Setup.exe"><strong>Download the Windows installer ↓</strong></a>
    &nbsp; · &nbsp; <a href="https://jthmz.github.io/xbox-bluetooth-reconnect/">Website</a>
    &nbsp; · &nbsp; <a href="#quick-start">Quick start</a>
    &nbsp; · &nbsp; <a href="#when-the-light-keeps-flashing">Troubleshooting</a>
    &nbsp; · &nbsp; <a href="https://github.com/jthmz/xbox-bluetooth-reconnect/releases/latest">Release notes</a>
  </p>
  <img src="https://raw.githubusercontent.com/jthmz/xbox-bluetooth-reconnect/main/assets/dashboard.png" width="100%" alt="Xbox controller tester on Windows 11 with a Bluetooth link, live button press, trigger travel, battery status and ten seconds of gamepad input.">
  <p><sub>Preview with simulated inputs &nbsp; · &nbsp; Windows 11 x64 &nbsp; · &nbsp; Free &nbsp; · &nbsp; Per-user installation</sub></p>
</div>

## Quick start

1. **Pair in Windows.** Go to **Settings → Bluetooth & devices** and pair your Bluetooth LE Xbox Wireless Controller. Unplug USB for a wireless test.
2. **[Download and open XboxBluetoothReconnect-Setup.exe](https://github.com/jthmz/xbox-bluetooth-reconnect/releases/latest/download/XboxBluetoothReconnect-Setup.exe).** The installer sets up the dashboard, desktop and Start menu shortcuts, and tray launch at sign-in. No terminal or administrator access required.
3. **Move a stick or press A.** Look for **Responding** beside Game input and check the diagram. Close the window to return to the tray. Double-click the tray icon to reopen it.

The app uses .NET Framework 4.8.1, a Bluetooth adapter and one paired controller. On the first run, it selects the sole matching controller or asks you to choose among several. Updates preserve your saved choice.

> **Verify your download.** Windows may show **Unknown publisher** for an installer without an Authenticode signature. The [release notes](https://github.com/jthmz/xbox-bluetooth-reconnect/releases/latest) list the SHA-256 checksum and Windows publisher signature status. GitHub's signed build record can be verified with `gh attestation verify XboxBluetoothReconnect-Setup.exe --repo jthmz/xbox-bluetooth-reconnect`. This verifies the source and build workflow separately from [Windows publisher verification](SIGNING.md).

## Read the dashboard

| Indicator | What it tells you |
| --- | --- |
| **Bluetooth** | Windows reports a link to the selected Bluetooth device. |
| **Game input** | **Untested** means Windows sees a gamepad. Move a stick or tap A. **Responding** and the green **Input live** badge appear for three seconds after a fresh change. **Idle** shows how long ago you last moved a control. |
| **Battery** | The controller's reported charge. A dash means no reading is available. |
| **Input activity** | Peaks from new stick, trigger and button movements over the last ten seconds. The button labels under the controller show what’s held now. |
| **Trigger bars** | Independent left and right trigger travel from 0% to 100%. |

Windows exposes game input through XInput slots. A slot has no Bluetooth address. Disconnect other gamepads, USB cables and virtual controllers when checking a specific controller. The dashboard declines to choose between multiple active slots. The chart keeps the strongest sampled movement in each tenth of a second. Very short taps between samples may be missed. A stationary stick or held button can stay lit in the diagram while the graph goes flat. That first reading could be a saved value. Move a control and look for a fresh response. Retry, sleep, hiding the window and changing gamepads all clear the previous test.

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
<summary><strong>Optional Bluetooth signal check</strong></summary>

The included console utility listens passively for the configured controller. It reports a count and peak signal strength. An already connected controller may stop advertising.

```powershell
& "$env:LOCALAPPDATA\XboxBluetoothReconnect\PadSignal.exe" 7
```

</details>

## Update or uninstall

Open the latest installer to update in place. If you removed the sign-in shortcut, setup keeps it off. Running setup again repairs both executables and restores missing desktop and Start menu shortcuts. To uninstall, exit the dashboard from the tray, then choose **Settings → Apps → Installed apps → Xbox Bluetooth Reconnect → Uninstall**. Windows keeps the Bluetooth pairing and the local settings folder so you can reinstall later. Delete that folder only if you also want to discard your saved controller selection and preferences.

**Remove from startup and exit** in the tray menu stops automatic launch while keeping the dashboard installed.

## Build the app and installer

Use Visual Studio 2019 16.8 or later, or Visual Studio Build Tools with the desktop C# compiler. Install the .NET Framework 4.8.1 Developer Pack and a Windows 10 or 11 SDK with WinRT metadata. Windows Installer and MakeCab are included with Windows.

```powershell
git clone https://github.com/jthmz/xbox-bluetooth-reconnect.git
Set-Location xbox-bluetooth-reconnect
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build-installer.ps1
```

The output is `bin\XboxBluetoothReconnect-Setup.exe`. Run `build.ps1` for just the two application binaries. Run `build.ps1 -Test` for offline input checks and previews at five display scales in `bin`. These tests use simulated input and leave paired devices alone. See [SIGNING.md](SIGNING.md) for Azure and certificate-store builds. The [release workflow](https://github.com/jthmz/xbox-bluetooth-reconnect/actions/workflows/installer.yml) checks installation, damaged-file repair, upgrade from 1.1.0 and removal on a clean Windows machine before it signs the build record.

---

<sub>Independent Windows utility. Xbox and Windows are trademarks of Microsoft. This project is not affiliated with or endorsed by Microsoft.</sub>
