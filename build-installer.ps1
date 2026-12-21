[CmdletBinding(DefaultParameterSetName = 'Build')]
param(
    [Parameter(ParameterSetName = 'Store', Mandatory)]
    [ValidatePattern('^[A-Fa-f0-9]{40}$')][string]$SigningThumbprint,
    [Parameter(ParameterSetName = 'Azure', Mandatory)][string]$AzureDlib,
    [Parameter(ParameterSetName = 'Azure', Mandatory)][string]$AzureMetadata
)
$ErrorActionPreference = 'Stop'
$mode = $PSCmdlet.ParameterSetName
# Reuse the same compiler, SDK and framework references as the dashboard.
. (Join-Path $PSScriptRoot 'build.ps1')

if ($mode -ne 'Build') {
    $tool = Get-ChildItem -Path (Join-Path $sdk 'bin\10.*\x64\signtool.exe') |
        Sort-Object { [version]$_.Directory.Parent.Name } -Descending |
        Select-Object -First 1 -ExpandProperty FullName
    if (!$tool) { throw 'Windows SDK SignTool is required.' }
    if ($mode -eq 'Azure') {
        $dlib = (Get-Item -LiteralPath $AzureDlib).FullName
        $metadata = (Get-Item -LiteralPath $AzureMetadata).FullName
        if ((Get-AuthenticodeSignature -LiteralPath $dlib).Status -ne 'Valid') { throw 'Untrusted signing client.' }
        $provider = @('/tr', 'http://timestamp.acs.microsoft.com', '/td', 'SHA256', '/dlib', $dlib, '/dmdf', $metadata)
    } else {
        $cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$SigningThumbprint"
        if (!$cert.HasPrivateKey -or $cert.NotAfter -lt (Get-Date)) { throw 'Select a current code-signing certificate with a private key.' }
        $provider = @('/tr', 'http://timestamp.digicert.com', '/td', 'SHA256', '/sha1', $SigningThumbprint)
    }
}
function Protect-XboxArtifact([string]$Path) {
    if ($mode -eq 'Build') { return }
    & $tool sign /fd SHA256 @provider $Path
    if ($LASTEXITCODE) { throw "Cannot sign $Path" }
    & $tool verify /pa /all /tw $Path
    if ($LASTEXITCODE) { throw "Signature verification failed: $Path" }
    $signature = Get-AuthenticodeSignature -LiteralPath $Path
    if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate) { throw "Missing trusted timestamp or signature on $Path" }
}

$app = Join-Path $bin 'XboxReconnect.exe'
$probe = Join-Path $bin 'PadSignal.exe'
$msi = Join-Path $bin 'XboxReconnect.msi'
$artifact = Join-Path $bin 'XboxBluetoothReconnect-Setup.exe'
Protect-XboxArtifact $app
Protect-XboxArtifact $probe
$identity = & (Join-Path $PSScriptRoot 'setup\get-release.ps1')
& (Join-Path $PSScriptRoot 'setup\build-msi.ps1')
Protect-XboxArtifact $msi
$ids = Join-Path $bin 'Payload.cs'
$info = @"
[assembly: System.Reflection.AssemblyVersion("$($identity.FileVersion)")]
[assembly: System.Reflection.AssemblyFileVersion("$($identity.FileVersion)")]
[assembly: System.Reflection.AssemblyInformationalVersion("$($identity.Version)")]
internal static class Payload
{
    public const string ProductCode = "$($identity.ProductCode)";
    public const string Msi = "$((Get-FileHash -LiteralPath $msi).Hash)";
    public const string Dashboard = "$((Get-FileHash -LiteralPath $app).Hash)";
    public const string PadSignal = "$((Get-FileHash -LiteralPath $probe).Hash)";
}
"@
[IO.File]::WriteAllText($ids, $info)
$source = Join-Path $PSScriptRoot 'setup\Setup.cs'
& $compiler /noconfig /nologo /codepage:65001 /target:winexe /platform:x64 "/win32icon:$PSScriptRoot\assets\app.ico" /nostdlib+ /optimize+ /deterministic+ /langversion:9 "/out:$artifact" @references "/resource:$msi,Installer" "/resource:$PSScriptRoot\assets\mark.png,Mark" $ids $source
if ($LASTEXITCODE) { throw 'Could not build setup.' }
Protect-XboxArtifact $artifact
$verificationProcess = Start-Process -FilePath $artifact -ArgumentList '--check' -WindowStyle Hidden -PassThru -Wait
if ($verificationProcess.ExitCode) { throw 'Installer failed to verify its embedded MSI.' }
if ($mode -eq 'Build') { Write-Output 'No Authenticode credentials specified. This build has no Windows publisher signature.' }
Get-FileHash -LiteralPath $artifact -Algorithm SHA256
