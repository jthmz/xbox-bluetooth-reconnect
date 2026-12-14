# Integration test exclusively for a fresh, disposable Windows runner.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:RUNNER_OS -ne 'Windows') {
    throw 'This test requires a fresh GitHub-hosted Windows runner.'
}
$bin = Join-Path (Split-Path -Parent $PSScriptRoot) 'bin'
$installer = Join-Path $bin 'XboxBluetoothReconnect-Setup.exe'
$folder = Join-Path $env:LOCALAPPDATA 'XboxBluetoothReconnect'
$registry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{46406415-9FC2-4EC9-A6AD-000100010000}'
$links = foreach ($kind in 'DesktopDirectory','Programs','Startup') {
    Join-Path ([Environment]::GetFolderPath($kind)) 'Xbox Bluetooth Reconnect.lnk'
}
foreach ($path in @($folder,$registry) + $links) {
    if (Test-Path -LiteralPath $path) { throw 'Expected a clean user profile.' }
}
$shell = New-Object -ComObject WScript.Shell
foreach ($pass in 'Install','Repair') {
    $p = Start-Process -FilePath $installer -ArgumentList '--quiet' -PassThru -Wait -WindowStyle Hidden
    if ($p.ExitCode) { throw "$pass failed with code $($p.ExitCode)" }
    foreach ($file in 'XboxReconnect.exe','PadSignal.exe') {
        $before = Get-FileHash -LiteralPath (Join-Path $bin $file)
        $after = Get-FileHash -LiteralPath (Join-Path $folder $file)
        if ($before.Hash -ne $after.Hash) { throw "$file differs from build." }
    }
    foreach ($link in $links) {
        if (!(Test-Path -LiteralPath $link)) { throw "Shortcut missing from $link" }
        $sc = $shell.CreateShortcut($link)
        if ($sc.TargetPath -ne (Join-Path $folder 'XboxReconnect.exe')) { throw 'Incorrect shortcut target.' }
        $expected = if ($link -eq $links[2]) { '--tray' } else { '' }
        if ($sc.Arguments -ne $expected) { throw 'Incorrect shortcut arguments.' }
    }
    if ((Get-ItemProperty -LiteralPath $registry).DisplayName -ne 'Xbox Bluetooth Reconnect') { throw 'No Installed apps entry.' }
    Write-Output "$pass verified."
}
$p = Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList '/x {46406415-9FC2-4EC9-A6AD-000100010000} /qn /norestart' -Wait -PassThru -WindowStyle Hidden
if ($p.ExitCode) { throw "Uninstall failed with code $($p.ExitCode)" }
foreach ($path in @($registry, (Join-Path $folder 'XboxReconnect.exe'), (Join-Path $folder 'PadSignal.exe')) + $links) {
    if (Test-Path -LiteralPath $path) { throw "Unexpected item after removal: $path" }
}
Write-Output 'Removal verified.'
