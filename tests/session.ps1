# Opt-in live Core Audio check. Requires a usable playback device.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path ([IO.Path]::GetTempPath()) ("APC-Session-" + [guid]::NewGuid().ToString("N") + ".exe")
$sources = (Join-Path $root 'Audio.cs'), (Join-Path $PSScriptRoot 'SessionCheck.cs')
try {
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile the audio session check.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Audio session check failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}
