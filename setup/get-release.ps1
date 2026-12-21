# Read the compiled apps so the MSI, setup wrapper and integration tests agree.
$ErrorActionPreference = 'Stop'
$bin = Join-Path (Split-Path -Parent $PSScriptRoot) 'bin'
$version = $null
foreach ($file in 'XboxReconnect.exe','PadSignal.exe') {
    $path = Join-Path $bin $file
    $current = [Reflection.AssemblyName]::GetAssemblyName($path).Version
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($path)
    if (($version -and $current -ne $version) -or $info.FileVersion -ne $current.ToString() -or
        $info.ProductVersion -ne $current.ToString(3)) {
        throw "Assembly, file and release versions must agree across both apps. Check $file."
    }
    $version = $current
}
if ($version.Major -gt 255 -or $version.Minor -gt 255 -or $version.Build -gt 65535 -or $version.Revision -ne 0) {
    throw 'Use a three-part MSI version in the range 0.0.0 through 255.255.65535.'
}
# Keep the existing family identifier and product-code mapping across releases.
$suffix = '{0:X4}{1:X4}{2:X4}' -f $version.Major, $version.Minor, $version.Build
[pscustomobject]@{
    Version = $version.ToString(3)
    FileVersion = $version.ToString()
    ProductCode = "{46406415-9FC2-4EC9-A6AD-$suffix}"
    UpgradeCode = '{839C864E-9116-4B05-9693-2975531CB5D6}'
}
