# Opt-in live routing check. Requires two active playback devices.
# Only the temporary silent player changes its own output preference.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\src\Build\Inputs.ps1')
$stem = Join-Path ([IO.Path]::GetTempPath()) ("APC-Routing-" + [guid]::NewGuid().ToString("N"))
$player = "$stem.exe"
$observer = "$stem-observer.exe"
$sources = (Join-Path $src 'Audio\Audio.cs'), (Join-Path $src 'Audio\AppRouting.cs'), (Join-Path $PSScriptRoot 'RoutingCheck.cs')
try {
    foreach ($exe in @($player,$observer)) {
        & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 "/out:$exe" @sources
        if ($LASTEXITCODE -ne 0) { throw 'Failed to compile routing checks.' }
    }
    & $observer
    if ($LASTEXITCODE -ne 0) { throw 'Routing check failed.' }
}
finally {
    foreach ($exe in @($player,$observer)) {
        if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
    }
}
