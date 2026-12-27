# Opt-in desktop test. Briefly switches between two temporary windows.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$stem = Join-Path ([IO.Path]::GetTempPath()) ("APC-Focus-" + [guid]::NewGuid().ToString("N"))
$exe = "$stem.exe"
$one = "$stem-A.exe"
$two = "$stem-B.exe"
$sources = @(Get-ChildItem -LiteralPath $root -Filter '*.cs' | ForEach-Object { $_.FullName })
$sources += Join-Path $PSScriptRoot 'FocusCheck.cs'
try {
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 `
        /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Xaml.dll `
        "/r:$framework\WPF\PresentationCore.dll" "/r:$framework\WPF\PresentationFramework.dll" "/r:$framework\WPF\WindowsBase.dll" `
        "/win32manifest:$root\app.manifest" /main:AkaiControl.FocusCheck "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile window checks.' }
    Copy-Item -LiteralPath $exe -Destination $one
    Copy-Item -LiteralPath $exe -Destination $two
    & $exe $one $two
    if ($LASTEXITCODE -ne 0) { throw 'A test window did not receive focus.' }
    & $exe $one $one
    if ($LASTEXITCODE -ne 0) { throw 'Selected the wrong window for the display.' }
}
finally {
    foreach ($file in @($one,$two,$exe)) {
        # A newly exited fixture can remain locked briefly during a scan.
        for ($attempt=0; $attempt -lt 12 -and (Test-Path -LiteralPath $file); $attempt++) {
            try { Remove-Item -LiteralPath $file; break }
            catch { if ($attempt -eq 11) { throw }; Start-Sleep -Milliseconds 400 }
        }
    }
}
