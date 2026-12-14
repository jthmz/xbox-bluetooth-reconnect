[CmdletBinding(SupportsShouldProcess)]
param([switch]$Inspect)
$ErrorActionPreference = 'Stop'

$folder = Join-Path $env:LOCALAPPDATA 'XboxBluetoothReconnect'
$exe = Join-Path $folder 'XboxReconnect.exe'
$config = Join-Path $folder 'Controller.id'
$manifest = Join-Path $folder 'XboxReconnect.files.json'
$status = Join-Path $folder 'Status.txt'
$pause = Join-Path $folder 'Paused.flag'
$hashes = @{}
$endpoint = $null

function Test-XboxInstallFile([string]$Path) {
    $item = Get-Item -Force -LiteralPath $Path -ErrorAction SilentlyContinue
    if (!$item) { return $false }
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or ($item.PSIsContainer -ne ($Path -eq $folder))) {
        throw "Unexpected file type or link at $Path"
    }
    return $true
}

function Get-XboxInstallHash([string]$Path) {
    # Windows PowerShell 5.1 skips a property read inside Get-FileHash under -WhatIf.
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($Path))).Replace('-', '') }
    finally { $sha.Dispose() }
}

# Only these fixed filenames are eligible. Never use a path supplied by the manifest.
$names = 'XboxReconnect.exe', 'PadSignal.exe', 'uninstall.ps1', 'README.md', 'Xbox Bluetooth Reconnect.md'
if (Test-XboxInstallFile $folder) {
    if (Test-XboxInstallFile $manifest) {
        $saved = [IO.File]::ReadAllText($manifest) | ConvertFrom-Json
        if (!$saved.'XboxReconnect.exe') { throw 'Unrecognized install manifest.' }
        foreach ($name in $names) {
            if ($saved.$name) { $hashes[$name] = $saved.$name }
        }
    } elseif (Test-XboxInstallFile $exe) {
        # The original tray-only build predates the install manifest.
        $hashes['XboxReconnect.exe'] = '6DB55043CE744DD123D3A0BF56D416478A7C0817D6F086D8AC11E7BCFA66E49C'
    }
    foreach ($name in $names) {
        $path = Join-Path $folder $name
        if ((Test-XboxInstallFile $path) -and $hashes[$name] -and (Get-XboxInstallHash $path) -ne $hashes[$name]) {
            throw "Refusing to change a modified file: $path"
        }
    }
    if ((Test-XboxInstallFile $exe) -or (Test-XboxInstallFile $config) -or (Test-Path -LiteralPath $manifest)) {
        if (!(Test-XboxInstallFile $exe) -or !(Test-XboxInstallFile $config)) { throw 'Incomplete installation.' }
        $endpoint = [IO.File]::ReadAllText($config).Trim()
        $address = '(?:[0-9a-f]{2}:){5}[0-9a-f]{2}'
        if ($endpoint -notmatch "^BluetoothLE#BluetoothLE$address-$address$") { throw 'Unrecognized Controller.id.' }
    }
    if ((Test-XboxInstallFile $pause) -and (!$endpoint -or [IO.File]::ReadAllText($pause) -ne 'Paused')) {
        throw 'Unrecognized Paused.flag.'
    }
    if ((Test-XboxInstallFile $status) -and (!$endpoint -or [IO.File]::ReadAllText($status) -notmatch '\r?\nMaintainConnection requested: (True|False)\s*$')) {
        throw 'Unrecognized Status.txt.'
    }
}

$shell = New-Object -ComObject WScript.Shell
$links = foreach ($special in 'DesktopDirectory', 'Programs', 'Startup') {
    $path = Join-Path ([Environment]::GetFolderPath($special)) 'Xbox Bluetooth Reconnect.lnk'
    $arguments = if ($special -eq 'Startup') { '--tray' } else { '' }
    if (Test-XboxInstallFile $path) {
        $shortcut = $shell.CreateShortcut($path)
        if (!$endpoint -or $shortcut.TargetPath -ne $exe -or $shortcut.Arguments -notin @('', $arguments)) {
            throw "Refusing to change an unrelated shortcut: $path"
        }
    }
    [pscustomobject]@{ Path = $path; Arguments = $arguments }
}
if ($Inspect) {
    return [pscustomobject]@{
        Folder = $folder; Config = $config; Endpoint = $endpoint; Exe = $exe
        Links = $links; Manifest = $manifest; Hashes = $hashes
    }
}
if (!$endpoint) { Write-Output 'Xbox Bluetooth Reconnect is not installed.'; return }
if (!$PSCmdlet.ShouldProcess($folder, 'Remove Xbox Bluetooth Reconnect files and shortcuts for this account')) { return }
if (Get-Process -Name XboxReconnect -ErrorAction SilentlyContinue) {
    throw 'Exit Xbox Bluetooth Reconnect from its tray menu before uninstalling.'
}
$owned = foreach ($name in $hashes.Keys) { Join-Path $folder $name }
foreach ($path in @($links.Path) + @($owned) + @($config, $status, $pause, $manifest)) {
    if (Test-XboxInstallFile $path) { Remove-Item -LiteralPath $path }
}
if (![IO.Directory]::GetFileSystemEntries($folder).Length) { [IO.Directory]::Delete($folder) }
