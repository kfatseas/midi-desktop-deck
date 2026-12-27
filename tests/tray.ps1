# Opt-in desktop test. Uses a temporary tray icon and a transparent preview window.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\src\Build\Inputs.ps1')
$exe = Join-Path ([IO.Path]::GetTempPath()) ("APC-Tray-" + [guid]::NewGuid().ToString("N") + ".exe")
$sources += Join-Path $PSScriptRoot 'TrayCheck.cs'
try {
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 `
        "/resource:$xaml,Main.xaml" "/win32icon:$icon" /main:AkaiControl.TrayCheck "/out:$exe" @references @sources
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile tray checks.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Tray restore or shutdown check failed.' }
    & $exe --exit-hidden
    if ($LASTEXITCODE -ne 0) { throw 'Hidden startup shutdown check failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}
