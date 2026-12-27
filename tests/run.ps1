$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\src\Build\Inputs.ps1')
$exe = Join-Path ([IO.Path]::GetTempPath()) ("APC-Checks-" + [guid]::NewGuid().ToString("N") + ".exe")
# Compile the actual UI types for reflection. Only Checks.Main runs.
$sources += Join-Path $PSScriptRoot 'Checks.cs'
try {
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 `
        "/resource:$xaml,Main.xaml" /main:AkaiControl.Checks "/out:$exe" @references @sources
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile offline checks.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'One or more offline checks failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}
