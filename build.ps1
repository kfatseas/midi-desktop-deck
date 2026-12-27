param([string]$Output = "Deck.exe")
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$references = @(
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Xaml.dll',
    '/r:System.Web.Extensions.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll',
    "/r:$framework\WPF\PresentationCore.dll", "/r:$framework\WPF\PresentationFramework.dll", "/r:$framework\WPF\WindowsBase.dll"
)
$sources = Get-ChildItem -LiteralPath . -Filter '*.cs' | ForEach-Object { $_.FullName }
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$Output" /resource:Main.xaml,Main.xaml /win32manifest:app.manifest /win32icon:Deck.ico @references @sources
if ($LASTEXITCODE -ne 0) { throw 'Deck build failed.' }
Write-Host "Built $Output"
