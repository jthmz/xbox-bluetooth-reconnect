[CmdletBinding()]
param([version]$Version)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$bin = Join-Path $root 'bin'
$files = @(Get-Item -LiteralPath (Join-Path $bin 'XboxReconnect.exe'), (Join-Path $bin 'PadSignal.exe'))
$icon = Get-Item -LiteralPath (Join-Path $root 'assets\app.ico')
if (!$Version) { $Version = [version]$files[0].VersionInfo.FileVersion }
if (!$Version) { $Version = [version]'1.1.0' }
if ($Version.Major -gt 255 -or $Version.Minor -gt 255 -or $Version.Build -lt 0 -or $Version.Build -gt 65535 -or $Version.Revision -gt 0) {
    throw 'Specify a three-part MSI version in the range 0.0.0 through 255.255.65535.'
}
$release = $Version.ToString(3)
$title = 'Xbox Bluetooth Reconnect'
$upgrade = '{839C864E-9116-4B05-9693-2975531CB5D6}'
# A stable product per release, a fresh package code for every rebuild.
$suffix = '{0:X4}{1:X4}{2:X4}' -f $Version.Major, $Version.Minor, $Version.Build
$product = "{46406415-9FC2-4EC9-A6AD-$suffix}"
$output = Join-Path $bin 'XboxReconnect.msi'
$work = Join-Path $bin ([guid]::NewGuid().ToString('N'))
$package = Join-Path $work 'XboxReconnect.msi'

# Explicit IDispatch calls support both Windows PowerShell and PowerShell 7.
function Invoke-MsiMethod($Object, $Method, [object[]]$Values = @()) {
    $Object.GetType().InvokeMember($Method, 'InvokeMethod', $null, $Object, $Values)
}
function Set-MsiField($Object, $Property, [int]$Index, $Value) {
    $Object.GetType().InvokeMember($Property, 'SetProperty', $null, $Object, @($Index, $Value))
}
function Invoke-MsiSql([string]$Sql, $Record = $null) {
    $view = Invoke-MsiMethod $db OpenView @($Sql)
    try {
        if ($null -eq $Record) { Invoke-MsiMethod $view Execute }
        else { Invoke-MsiMethod $view Execute @($Record) }
    } catch { throw "MSI query failed ($Sql) $($_.Exception.Message)" }
    finally {
        Invoke-MsiMethod $view Close
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
    }
}
function Add-MsiRow($Table, [hashtable]$Fields) {
    $keys = @($Fields.Keys)
    $columns = ($keys | ForEach-Object { '`' + $_ + '`' }) -join ','
    $values = ($keys | ForEach-Object {
        $value = $Fields[$_]
        if ($value -is [string]) { "'" + $value.Replace("'", "''") + "'" } else { [string]$value }
    }) -join ','
    Invoke-MsiSql ('INSERT INTO `' + $Table + '` (' + $columns + ') VALUES (' + $values + ')')
}
function Add-MsiStream($Table, $Name, $Path) {
    $record = Invoke-MsiMethod $installer CreateRecord @(2)
    try {
        Set-MsiField $record StringData 1 $Name
        Invoke-MsiMethod $record SetStream @(2, [string]$Path)
        Invoke-MsiSql ('INSERT INTO `' + $Table + '` (`Name`,`Data`) VALUES (?,?)') $record
    } finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($record) }
}

[void][IO.Directory]::CreateDirectory($work)
$installer = $db = $summary = $null
$committed = $false
try {
    # The cabinet names and ordering match the File table identifiers and sequence.
    @'
.OPTION EXPLICIT
.Set CabinetNameTemplate=payload.cab
.Set DiskDirectoryTemplate=.
.Set InfFileName=payload.inf
.Set RptFileName=payload.rpt
.Set MaxDiskSize=0
.Set Cabinet=ON
.Set Compress=ON
.Set CompressionType=MSZIP
..\XboxReconnect.exe XboxReconnect.exe
..\PadSignal.exe PadSignal.exe
'@ | Set-Content -LiteralPath (Join-Path $work 'payload.ddf') -Encoding Ascii
    Push-Location -LiteralPath $work
    try {
        & "$env:SystemRoot\System32\makecab.exe" /V0 /F payload.ddf | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'makecab failed.' }
    } finally { Pop-Location }

    $installer = New-Object -ComObject WindowsInstaller.Installer
    $db = Invoke-MsiMethod $installer OpenDatabase @([string]$package, 3)
    $summary = $db.GetType().InvokeMember('SummaryInformation', 'GetProperty', $null, $db, @(20))
    # Word count 10 means embedded compressed source and no elevated privileges.
    $metadata = @{
        1 = 1252; 2 = 'Installation Database'; 3 = $title; 4 = 'jthmz'; 5 = 'Installer'
        7 = 'x64;1033'; 9 = [guid]::NewGuid().ToString('B').ToUpperInvariant()
        14 = 500; 15 = 10; 18 = 'Windows Installer'; 19 = 2
    }
    foreach ($index in $metadata.Keys) { Set-MsiField $summary Property $index $metadata[$index] }
    Invoke-MsiMethod $summary Persist

    # Only standard MSI actions and tables. No custom actions or UI dialogs.
    $schema = @'
CREATE TABLE `Property` (`Property` CHAR(72) NOT NULL, `Value` CHAR(0) NOT NULL LOCALIZABLE PRIMARY KEY `Property`)
CREATE TABLE `Directory` (`Directory` CHAR(72) NOT NULL, `Directory_Parent` CHAR(72), `DefaultDir` CHAR(255) NOT NULL LOCALIZABLE PRIMARY KEY `Directory`)
CREATE TABLE `Component` (`Component` CHAR(72) NOT NULL, `ComponentId` CHAR(38), `Directory_` CHAR(72) NOT NULL, `Attributes` SHORT NOT NULL, `Condition` CHAR(255), `KeyPath` CHAR(72) PRIMARY KEY `Component`)
CREATE TABLE `Feature` (`Feature` CHAR(38) NOT NULL, `Feature_Parent` CHAR(38), `Title` CHAR(64) LOCALIZABLE, `Description` CHAR(255) LOCALIZABLE, `Display` SHORT, `Level` SHORT NOT NULL, `Directory_` CHAR(72), `Attributes` SHORT NOT NULL PRIMARY KEY `Feature`)
CREATE TABLE `FeatureComponents` (`Feature_` CHAR(38) NOT NULL, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Feature_`, `Component_`)
CREATE TABLE `Registry` (`Registry` CHAR(72) NOT NULL, `Root` SHORT NOT NULL, `Key` CHAR(255) NOT NULL LOCALIZABLE, `Name` CHAR(255) LOCALIZABLE, `Value` CHAR(0) LOCALIZABLE, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Registry`)
CREATE TABLE `File` (`File` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL LOCALIZABLE, `FileSize` LONG NOT NULL, `Version` CHAR(72), `Language` CHAR(20), `Attributes` SHORT, `Sequence` SHORT NOT NULL PRIMARY KEY `File`)
CREATE TABLE `Media` (`DiskId` SHORT NOT NULL, `LastSequence` SHORT NOT NULL, `DiskPrompt` CHAR(64) LOCALIZABLE, `Cabinet` CHAR(255), `VolumeLabel` CHAR(32), `Source` CHAR(72) PRIMARY KEY `DiskId`)
CREATE TABLE `Icon` (`Name` CHAR(72) NOT NULL, `Data` OBJECT NOT NULL PRIMARY KEY `Name`)
CREATE TABLE `Shortcut` (`Shortcut` CHAR(72) NOT NULL, `Directory_` CHAR(72) NOT NULL, `Name` CHAR(128) NOT NULL LOCALIZABLE, `Component_` CHAR(72) NOT NULL, `Target` CHAR(72) NOT NULL, `Arguments` CHAR(255), `Description` CHAR(255) LOCALIZABLE, `Hotkey` SHORT, `Icon_` CHAR(72), `IconIndex` SHORT, `ShowCmd` SHORT, `WkDir` CHAR(72), `DisplayResourceDLL` CHAR(255), `DisplayResourceId` SHORT, `DescriptionResourceDLL` CHAR(255), `DescriptionResourceId` SHORT PRIMARY KEY `Shortcut`)
CREATE TABLE `Upgrade` (`UpgradeCode` CHAR(38) NOT NULL, `VersionMin` CHAR(20), `VersionMax` CHAR(20), `Language` CHAR(255), `Attributes` LONG NOT NULL, `Remove` CHAR(255), `ActionProperty` CHAR(72) NOT NULL PRIMARY KEY `UpgradeCode`, `VersionMin`, `VersionMax`, `Language`, `Attributes`)
CREATE TABLE `LaunchCondition` (`Condition` CHAR(255) NOT NULL, `Description` CHAR(255) NOT NULL LOCALIZABLE PRIMARY KEY `Condition`)
CREATE TABLE `RemoveFile` (`FileKey` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) LOCALIZABLE, `DirProperty` CHAR(72) NOT NULL, `InstallMode` SHORT NOT NULL PRIMARY KEY `FileKey`)
CREATE TABLE `InstallExecuteSequence` (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)
'@
    foreach ($line in ($schema -split '\r?\n')) { if ($line) { Invoke-MsiSql $line } }
    $properties = @{
        ProductName = $title; Manufacturer = 'jthmz'; ProductLanguage = '1033'
        ProductVersion = $release; ProductCode = $product; UpgradeCode = $upgrade
        ARPPRODUCTICON = 'app.ico'; ARPNOMODIFY = '1'; INSTALLLEVEL = '1'
        SecureCustomProperties = 'PREVIOUSPRODUCTS;NEWERPRODUCTS'
    }
    foreach ($name in $properties.Keys) { Add-MsiRow Property @{ Property = $name; Value = $properties[$name] } }
    Add-MsiRow Directory @{ Directory = 'TARGETDIR'; DefaultDir = 'SourceDir' }
    foreach ($dir in 'LocalAppDataFolder', 'ProgramMenuFolder', 'DesktopFolder', 'StartupFolder') {
        Add-MsiRow Directory @{ Directory = $dir; Directory_Parent = 'TARGETDIR'; DefaultDir = '.' }
    }
    Add-MsiRow Directory @{ Directory = 'INSTALLFOLDER'; Directory_Parent = 'LocalAppDataFolder'; DefaultDir = 'XBOXBL~1|XboxBluetoothReconnect' }
    Add-MsiRow Feature @{ Feature = 'Main'; Title = $title; Display = 1; Level = 1; Attributes = 8 }
    $components = @('{5FF11CBA-92D9-4C16-BC36-C245E13EDE87}', '{37BCE65E-8D9B-47C7-92E5-957C300150E4}')
    $shortNames = @('XBOXRE~1.EXE', 'PADSIG~1.EXE')
    for ($i = 0; $i -lt $files.Count; $i++) {
        $f = $files[$i]
        $part = $f.BaseName
        # 64-bit component with an HKCU registry key path for the per-user profile.
        Add-MsiRow Component @{ Component = $part; ComponentId = $components[$i]; Directory_ = 'INSTALLFOLDER'; Attributes = 260; KeyPath = $part }
        Add-MsiRow Registry @{ Registry = $part; Root = 1; Key = 'Software\jthmz\Xbox Bluetooth Reconnect'; Name = $part; Value = '[ProductVersion]'; Component_ = $part }
        Add-MsiRow FeatureComponents @{ Feature_ = 'Main'; Component_ = $part }
        Add-MsiRow File @{
            File = $f.Name; Component_ = $part; FileName = "$($shortNames[$i])|$($f.Name)"
            FileSize = $f.Length; Version = $f.VersionInfo.FileVersion; Attributes = 16384; Sequence = $i + 1
        }
    }
    # Remove the directory only if empty. All user-created data survives upgrades and removal.
    Add-MsiRow RemoveFile @{ FileKey = 'EmptyFolder'; Component_ = 'XboxReconnect'; DirProperty = 'INSTALLFOLDER'; InstallMode = 2 }
    Add-MsiRow Media @{ DiskId = 1; LastSequence = 2; Cabinet = '#payload.cab' }
    Add-MsiStream _Streams 'payload.cab' (Join-Path $work 'payload.cab')
    Add-MsiStream Icon 'app.ico' $icon.FullName
    # Non-advertised shortcuts use the icon embedded in XboxReconnect.exe.
    foreach ($dir in 'DesktopFolder', 'ProgramMenuFolder', 'StartupFolder') {
        $shortcut = @{
            Shortcut = $dir; Directory_ = $dir; Name = "XBOXBL~1|$title"; Component_ = 'XboxReconnect'
            Target = '[#XboxReconnect.exe]'; Description = $title
            ShowCmd = 1; WkDir = 'INSTALLFOLDER'
        }
        if ($dir -eq 'StartupFolder') { $shortcut.Arguments = '--tray'; $shortcut.ShowCmd = 7 }
        Add-MsiRow Shortcut $shortcut
    }
    Add-MsiRow Upgrade @{ UpgradeCode = $upgrade; VersionMax = $release; Attributes = 0; ActionProperty = 'PREVIOUSPRODUCTS' }
    Add-MsiRow Upgrade @{ UpgradeCode = $upgrade; VersionMin = $release; Attributes = 2; ActionProperty = 'NEWERPRODUCTS' }
    Add-MsiRow LaunchCondition @{ Condition = 'Installed OR NOT NEWERPRODUCTS'; Description = 'A newer version is already installed.' }
    Add-MsiRow LaunchCondition @{ Condition = 'Installed OR (VersionNT64 AND NOT ALLUSERS)'; Description = 'Install for the current user on 64-bit Windows.' }
    $sequence = @{
        FindRelatedProducts = 25; LaunchConditions = 100; ValidateProductID = 700
        CostInitialize = 800; FileCost = 900; CostFinalize = 1000; InstallValidate = 1400
        InstallInitialize = 1500; RemoveExistingProducts = 1501; ProcessComponents = 1600
        UnpublishFeatures = 1800; RemoveRegistryValues = 2600; RemoveShortcuts = 3200
        RemoveFiles = 3500; InstallFiles = 4000; CreateShortcuts = 4500
        WriteRegistryValues = 5000; RegisterUser = 6000; RegisterProduct = 6100
        PublishFeatures = 6300; PublishProduct = 6400; InstallFinalize = 6600
    }
    foreach ($action in $sequence.Keys) {
        $step = @{ Action = $action; Sequence = $sequence[$action] }
        if ($action -eq 'RemoveExistingProducts') { $step.Condition = 'PREVIOUSPRODUCTS' }
        Add-MsiRow InstallExecuteSequence $step
    }
    Invoke-MsiMethod $db Commit
    $committed = $true
} finally {
    foreach ($object in $summary, $db, $installer) {
        if ($null -ne $object) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($object) }
    }
    try {
        if ($committed) { [IO.File]::Copy($package, $output, $true) }
    } finally {
        foreach ($file in 'payload.inf', 'payload.rpt', 'payload.ddf', 'payload.cab', 'XboxReconnect.msi') {
            [IO.File]::Delete((Join-Path $work $file))
        }
        [IO.Directory]::Delete($work)
    }
}
Write-Output "Built $output ($release, $product)"
