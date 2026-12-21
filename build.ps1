[CmdletBinding()]
param([switch]$Test)
$ErrorActionPreference = 'Stop'

# Locate the desktop compiler shipped with Visual Studio or its Build Tools.
$programs = ${env:ProgramFiles(x86)}
$vswhere = Join-Path $programs 'Microsoft Visual Studio\Installer\vswhere.exe'
if (!(Test-Path -LiteralPath $vswhere)) { throw 'Install Visual Studio 2019 16.8 or newer with C# Build Tools.' }
$compiler = & $vswhere -all -products '*' -find 'MSBuild\Current\Bin\Roslyn\csc.exe' |
    ForEach-Object { Get-Item -LiteralPath $_ } |
    Sort-Object { $_.VersionInfo.FileVersionRaw } -Descending |
    Select-Object -First 1 -ExpandProperty FullName
if (!$compiler) { throw 'Install the .NET desktop build tools, including the Roslyn C# compiler.' }

$net = Join-Path $programs 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8.1'
$sdk = Get-ItemPropertyValue 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -Name KitsRoot10 -ErrorAction SilentlyContinue
if (!$sdk) { $sdk = Join-Path $programs 'Windows Kits\10' }
$winmd = Get-ChildItem -Path (Join-Path $sdk 'UnionMetadata\10.*\Windows.winmd') -ErrorAction SilentlyContinue |
    Sort-Object { [version]$_.Directory.Name } -Descending |
    Select-Object -First 1 -ExpandProperty FullName
if (!$winmd) { throw 'Install the Windows 10 or Windows 11 SDK with Windows.winmd.' }

$assemblies = @(
    'mscorlib', 'System', 'System.Core', 'System.Windows.Forms', 'System.Drawing', 'Microsoft.CSharp',
    'Facades\System.Runtime', 'Facades\System.Runtime.InteropServices.WindowsRuntime',
    'Facades\System.Collections', 'Facades\System.Threading', 'Facades\System.Threading.Tasks', 'Facades\System.ObjectModel'
)
$paths = $assemblies | ForEach-Object { Join-Path $net "$_.dll" }
$paths += Join-Path $env:windir 'Microsoft.NET\assembly\GAC_MSIL\System.Runtime.WindowsRuntime\v4.0_4.0.0.0__b77a5c561934e089\System.Runtime.WindowsRuntime.dll'
$paths += $winmd
$references = foreach ($path in $paths) {
    if (!(Test-Path -LiteralPath $path)) { throw "Missing $path. Install .NET Framework 4.8.1 and its Developer Pack." }
    "/reference:$path"
}

$bin = Join-Path $PSScriptRoot 'bin'
New-Item -Path $bin -ItemType Directory -Force | Out-Null
foreach ($name in 'XboxReconnect', 'PadSignal') {
    $target = if ($name -eq 'XboxReconnect') { 'winexe' } else { 'exe' }
    $sources = @((Join-Path $PSScriptRoot "src\$name.cs"), (Join-Path $PSScriptRoot "src\AssemblyInfo.cs"))
    if ($name -eq 'XboxReconnect') {
        foreach ($part in 'ControllerArt.cs', 'Dashboard.cs', 'ControllerTelemetry.cs', 'InputActivity.cs', 'PairingRepair.cs', 'ControllerSetup.cs') {
            $sources += Join-Path $PSScriptRoot "src\$part"
        }
    }
    $output = Join-Path $bin "$name.exe"
    & $compiler /noconfig /nologo /codepage:65001 "/target:$target" /platform:x64 "/win32icon:$PSScriptRoot\assets\app.ico" /nostdlib+ /optimize+ /deterministic+ /langversion:9 "/out:$output" @references @sources
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed for $name." }
    Write-Output "Built $output"
}

if ($Test) {
    # Compile the real form and telemetry with a synthetic test entry point.
    $checks = Join-Path $bin 'DashboardChecks.exe'
    $fixtures = foreach ($file in 'ControllerArt.cs','ControllerTelemetry.cs','InputActivity.cs','Dashboard.cs') {
        Join-Path $PSScriptRoot "src\$file"
    }
    $fixtures += Join-Path $PSScriptRoot 'tests\DashboardChecks.cs'
    & $compiler /noconfig /nologo /codepage:65001 /target:exe /platform:x64 /nostdlib+ /optimize+ /langversion:9 "/out:$checks" @references @fixtures
    if ($LASTEXITCODE) { throw 'Test compilation failed.' }
    & $checks
    if ($LASTEXITCODE) { throw 'Dashboard tests failed.' }
}
