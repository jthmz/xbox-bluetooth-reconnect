# Build and pack an explicit list so local device data can never be swept into a release.
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1')
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $PSScriptRoot 'bin\XboxBluetoothReconnect-win-x64.zip'
$files = @('README.md', 'install.ps1', 'uninstall.ps1', 'bin/XboxReconnect.exe', 'bin/PadSignal.exe')
$stream = [IO.File]::Open($zip, [IO.FileMode]::Create)
try {
    $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
    try {
        foreach ($entry in $files) {
            $path = Join-Path $PSScriptRoot $entry
            $added = $archive.CreateEntry($entry)
            $added.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            $target = $added.Open()
            try {
                $bytes = [IO.File]::ReadAllBytes($path)
                $target.Write($bytes, 0, $bytes.Length)
            } finally { $target.Dispose() }
        }
    } finally { $archive.Dispose() }
} finally { $stream.Dispose() }
Get-FileHash -Algorithm SHA256 -LiteralPath $zip
