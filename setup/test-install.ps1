# Integration test exclusively for a fresh, disposable Windows runner.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:RUNNER_OS -ne 'Windows') {
    throw 'This test requires a fresh GitHub-hosted Windows runner.'
}
$bin = Join-Path (Split-Path -Parent $PSScriptRoot) 'bin'
$installer = Join-Path $bin 'XboxBluetoothReconnect-Setup.exe'
$folder = Join-Path $env:LOCALAPPDATA 'XboxBluetoothReconnect'
$identity = & (Join-Path $PSScriptRoot 'get-release.ps1')
$product = $identity.ProductCode
$previousProduct = '{46406415-9FC2-4EC9-A6AD-000100010000}'
if (([Diagnostics.FileVersionInfo]::GetVersionInfo($installer)).FileVersion -ne $identity.FileVersion) {
    throw 'Setup and app versions differ.'
}
function Get-InstallState([string]$Code = $product) {
    $msi = New-Object -ComObject WindowsInstaller.Installer
    $msi.GetType().InvokeMember('ProductState','GetProperty',$null,$msi,@($Code))
}
function Get-InstallProperty([string]$name) {
    $msi = New-Object -ComObject WindowsInstaller.Installer
    $msi.GetType().InvokeMember('ProductInfo','GetProperty',$null,$msi,@($product,$name))
}
if ((Get-InstallState) -eq 5 -or (Get-InstallState $previousProduct) -eq 5) {
    throw 'Expected an unregistered product before installation.'
}
$links = foreach ($kind in 'DesktopDirectory','Programs','Startup') {
    Join-Path ([Environment]::GetFolderPath($kind)) 'Xbox Bluetooth Reconnect.lnk'
}
foreach ($path in @($folder) + $links) {
    if (Test-Path -LiteralPath $path) { throw 'Expected a clean user profile.' }
}
$shell = New-Object -ComObject WScript.Shell
function Invoke-SetupTest([string]$Pass, [bool]$ExpectStartup = $true) {
    $p = Start-Process -FilePath $installer -ArgumentList '--quiet' -PassThru -Wait -WindowStyle Hidden
    if ($p.ExitCode) { throw "$pass failed with code $($p.ExitCode)" }
    foreach ($file in 'XboxReconnect.exe','PadSignal.exe') {
        $before = Get-FileHash -LiteralPath (Join-Path $bin $file)
        $after = Get-FileHash -LiteralPath (Join-Path $folder $file)
        if ($before.Hash -ne $after.Hash) { throw "$file differs from build." }
    }
    foreach ($link in $links) {
        if ($link -eq $links[2] -and !$ExpectStartup) {
            if (Test-Path -LiteralPath $link) { throw "$Pass re-enabled startup." }
            continue
        }
        if (!(Test-Path -LiteralPath $link)) { throw "Shortcut missing from $link" }
        $sc = $shell.CreateShortcut($link)
        if ($sc.TargetPath -ne (Join-Path $folder 'XboxReconnect.exe')) { throw 'Incorrect shortcut target.' }
        $expected = if ($link -eq $links[2]) { '--tray' } else { '' }
        if ($sc.Arguments -ne $expected) { throw 'Incorrect shortcut arguments.' }
    }
    # Ask Windows Installer for its registered product rather than assuming a registry layout.
    if ((Get-InstallState) -ne 5 -or (Get-InstallProperty 'InstalledProductName') -ne 'Xbox Bluetooth Reconnect' -or
        (Get-InstallProperty 'VersionString') -ne $identity.Version -or
        (Get-InstallProperty 'AssignmentType') -ne '0') { throw 'Per-user registration failed.' }
    Write-Output "$pass verified."
}
function Invoke-RemovalTest {
    $p = Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -ArgumentList "/x $product /qn /norestart" -Wait -PassThru -WindowStyle Hidden
    if ($p.ExitCode) { throw "Uninstall failed with code $($p.ExitCode)" }
    if ((Get-InstallState) -eq 5) { throw 'Product remains registered after uninstall.' }
    foreach ($path in @((Join-Path $folder 'XboxReconnect.exe'), (Join-Path $folder 'PadSignal.exe')) + $links) {
        if (Test-Path -LiteralPath $path) { throw "Unexpected item after removal: $path" }
    }
    Write-Output 'Removal verified.'
}

Invoke-SetupTest 'Clean install'
# Keep the PE version resource intact while changing the file contents. This
# catches repairs that only replace older versions, leaving damaged files.
[IO.File]::AppendAllText((Join-Path $folder 'PadSignal.exe'), 'repair test')
Remove-Item -LiteralPath $links[0]
Invoke-SetupTest 'Same-version file and shortcut repair'
Invoke-RemovalTest

# Exercise the actual previous release in this disposable user profile. Pin
# its digest before execution, even if the release asset is later replaced.
$previous = Join-Path $env:RUNNER_TEMP 'XboxBluetoothReconnect-Setup-1.1.0.exe'
Invoke-WebRequest -Uri 'https://github.com/jthmz/xbox-bluetooth-reconnect/releases/download/v1.1.0/XboxBluetoothReconnect-Setup.exe' -OutFile $previous
if ((Get-FileHash -LiteralPath $previous -Algorithm SHA256).Hash -ne '43A7E33D098C673682370EE9B3C374788918FA2ADA262C3682216F3B578F58B1') {
    throw 'Unexpected v1.1.0 installer hash.'
}
$p = Start-Process -FilePath $previous -ArgumentList '--quiet' -PassThru -Wait -WindowStyle Hidden
if ($p.ExitCode -or (Get-InstallState $previousProduct) -ne 5) { throw 'Could not install the previous release.' }
$settings = @{
    'Controller.id' = 'synthetic test controller'
    'Paused.flag' = 'Paused'
    'Status.txt' = 'synthetic test state'
}
function Assert-SettingsPreserved {
    foreach ($file in $settings.Keys) {
        if ([IO.File]::ReadAllText((Join-Path $folder $file)) -cne $settings[$file]) { throw "$file changed." }
    }
}
foreach ($file in $settings.Keys) { [IO.File]::WriteAllText((Join-Path $folder $file), $settings[$file]) }
Remove-Item -LiteralPath $links[2]
Invoke-SetupTest 'Upgrade from 1.1.0 with startup disabled' $false
if ((Get-InstallState $previousProduct) -eq 5) { throw 'Previous version remains registered.' }
Assert-SettingsPreserved
Invoke-SetupTest 'Repair with startup disabled' $false
Assert-SettingsPreserved
Invoke-RemovalTest
Assert-SettingsPreserved
Write-Output 'Saved settings survived upgrade, repair and removal.'
