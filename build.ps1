param([string]$Output = "Deck.exe")
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
. (Join-Path $PSScriptRoot 'src\Build\Inputs.ps1')
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$Output" `
    "/resource:$xaml,Main.xaml" "/win32manifest:$manifest" "/win32icon:$icon" @references @sources
if ($LASTEXITCODE -ne 0) { throw 'Deck build failed.' }
Write-Host "Built $Output"
