# Opt-in desktop test. Uses a temporary tray icon and a transparent preview window.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$exe = Join-Path ([IO.Path]::GetTempPath()) ("APC-Tray-" + [guid]::NewGuid().ToString("N") + ".exe")
$sources = @(Get-ChildItem -LiteralPath $root -Filter '*.cs' | ForEach-Object { $_.FullName })
$sources += Join-Path $PSScriptRoot 'TrayCheck.cs'
try {
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 `
        /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Xaml.dll `
        "/r:$framework\WPF\PresentationCore.dll" "/r:$framework\WPF\PresentationFramework.dll" "/r:$framework\WPF\WindowsBase.dll" `
        "/resource:$root\Main.xaml,Main.xaml" "/win32icon:$root\Deck.ico" /main:AkaiControl.TrayCheck "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile tray checks.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Tray restore or shutdown check failed.' }
    & $exe --exit-hidden
    if ($LASTEXITCODE -ne 0) { throw 'Hidden startup shutdown check failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}
