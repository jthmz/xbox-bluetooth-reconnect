[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidateNotNullOrEmpty()][string]$InstanceId,
    [switch]$Upgrade
)
$ErrorActionPreference = 'Stop'

$build = Join-Path $PSScriptRoot 'bin\XboxReconnect.exe'
if (!(Test-Path -LiteralPath $build -PathType Leaf)) { throw 'Run build.ps1 first.' }

# Match a paired Bluetooth LE endpoint, even if the controller is currently off.
$devices = Get-PnpDevice -PresentOnly -Class Bluetooth | Where-Object {
    $_.FriendlyName -eq 'Xbox Wireless Controller' -and $_.InstanceId -like 'BTHLE\DEV_*' -and
    (!$InstanceId -or $_.InstanceId -eq $InstanceId)
}
# The PnP provider treats even its property reads as operations under -WhatIf.
$read = @{ WhatIf = $false; Confirm = $false }
$paired = @(
    foreach ($device in $devices) {
        $flags = Get-PnpDeviceProperty @read -InstanceId $device.InstanceId -KeyName DEVPKEY_Bluetooth_DeviceFlags
        if ($flags.Data -band 0x10000) { $device } # BDIF_LE_PAIRED
    }
)
if (!$paired.Count) { throw 'No matching paired Xbox Wireless Controller. Pair it in Windows Bluetooth settings first.' }
if ($paired.Count -gt 1) { throw 'Multiple controllers found. Specify the exact -InstanceId from Get-PnpDevice -Class Bluetooth.' }

$id = $paired[0].InstanceId
$endpoint = (Get-PnpDeviceProperty @read -InstanceId $id -KeyName '{3B2CE006-5E61-4FDE-BAB8-9B8AAC9B26DF} 8').Data
$address = '(?:[0-9a-f]{2}:){5}[0-9a-f]{2}'
$pattern = "^BluetoothLE#BluetoothLE$address-($address)$"
if ($endpoint -isnot [string] -or $endpoint -notmatch $pattern -or
    $id.Split('\')[1] -ne ('DEV_' + $Matches[1].Replace(':', ''))) {
    throw 'The Windows Bluetooth endpoint does not match the selected controller.'
}

# Use the same ownership and shortcut checks for upgrades and removal.
$uninstaller = Join-Path $PSScriptRoot 'uninstall.ps1'
$state = & $uninstaller -Inspect -WhatIf
$folder = $state.Folder
if ($state.Endpoint) {
    if (!$Upgrade) { throw 'An installation already exists. Use -Upgrade to update it.' }
    if (!$InstanceId -and $state.Endpoint -ne $endpoint) { throw 'Use -InstanceId to explicitly change the saved controller.' }
}

$files = @{ 'XboxReconnect.exe' = $build; 'uninstall.ps1' = $uninstaller }
$probe = Join-Path $PSScriptRoot 'bin\PadSignal.exe'
if (Test-Path -LiteralPath $probe -PathType Leaf) { $files['PadSignal.exe'] = $probe }
$guide = Join-Path $PSScriptRoot 'README.md'
if (Test-Path -LiteralPath $guide -PathType Leaf) {
    # Keep the original installation's Readme.md intact.
    $name = 'README.md'
    if ((Test-Path -LiteralPath (Join-Path $folder $name)) -and !$state.Hashes[$name]) { $name = 'Xbox Bluetooth Reconnect.md' }
    $files[$name] = $guide
}
foreach ($name in $files.Keys) {
    if ((Test-Path -LiteralPath (Join-Path $folder $name)) -and !$state.Hashes[$name]) {
        throw "Refusing to replace an unrecognized file: $name"
    }
}
if (!$PSCmdlet.ShouldProcess($folder, 'Install the dashboard, desktop, Start menu and sign-in shortcuts, then open the app')) { return }
if (Get-Process -Name XboxReconnect -ErrorAction SilentlyContinue) {
    throw 'Exit Xbox Bluetooth Reconnect from its tray menu before installing.'
}
[IO.Directory]::CreateDirectory($folder) | Out-Null
foreach ($name in $files.Keys) {
    $target = Join-Path $folder $name
    [IO.File]::Copy($files[$name], $target, [bool]$state.Hashes[$name])
    $state.Hashes[$name] = (Get-FileHash -LiteralPath $target).Hash
}
[IO.File]::WriteAllText($state.Manifest, ($state.Hashes | ConvertTo-Json))
[IO.File]::WriteAllText($state.Config, $endpoint)
$shell = New-Object -ComObject WScript.Shell
foreach ($link in $state.Links) {
    $shortcut = $shell.CreateShortcut($link.Path)
    $shortcut.TargetPath = $state.Exe
    $shortcut.WorkingDirectory = $folder
    $shortcut.IconLocation = "$($state.Exe),0"
    $shortcut.Arguments = $link.Arguments
    $shortcut.WindowStyle = if ($link.Arguments) { 7 } else { 1 }
    $shortcut.Save()
}
Start-Process -FilePath $state.Exe -WorkingDirectory $folder -WindowStyle Normal
