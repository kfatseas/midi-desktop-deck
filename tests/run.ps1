$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$exe = Join-Path ([IO.Path]::GetTempPath()) ("APC-Checks-" + [guid]::NewGuid().ToString("N") + ".exe")
# Compile the actual UI types for reflection. Only Checks.Main runs.
$sources = @(Get-ChildItem -LiteralPath $root -Filter '*.cs' | ForEach-Object { $_.FullName })
$sources += Join-Path $PSScriptRoot 'Checks.cs'
$xaml = Join-Path $root 'Main.xaml'
try {
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 `
        /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Xaml.dll `
        "/r:$framework\WPF\PresentationCore.dll" "/r:$framework\WPF\PresentationFramework.dll" "/r:$framework\WPF\WindowsBase.dll" `
        "/resource:$xaml,Main.xaml" /main:AkaiControl.Checks "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile offline checks.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'One or more offline checks failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}
