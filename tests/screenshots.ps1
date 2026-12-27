# Rebuild the public screenshots using only the in-memory Studio demo.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\src\Build\Inputs.ps1')
$exe = Join-Path ([IO.Path]::GetTempPath()) ("APC-Docs-" + [guid]::NewGuid().ToString("N") + ".exe")
$destination = Join-Path $root 'docs\screenshots'
$sources += Join-Path $PSScriptRoot 'Screenshots.cs'
try {
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 `
        "/resource:$xaml,Main.xaml" /main:AkaiControl.Screenshots "/out:$exe" @references @sources
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile the screenshot renderer.' }
    New-Item -ItemType Directory -Force -Path $destination | Out-Null
    & $exe $destination
    if ($LASTEXITCODE -ne 0) { throw 'Screenshot render failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}
