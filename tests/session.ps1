# Opt-in live Core Audio check. Requires a usable playback device.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\src\Build\Inputs.ps1')
$exe = Join-Path ([IO.Path]::GetTempPath()) ("APC-Session-" + [guid]::NewGuid().ToString("N") + ".exe")
$sources = (Join-Path $src 'Audio\Audio.cs'), (Join-Path $PSScriptRoot 'SessionCheck.cs')
try {
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile the audio session check.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Audio session check failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}
