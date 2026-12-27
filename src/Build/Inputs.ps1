# Dot-sourced by the app build and test runners. Only src contains production code.
$src = Split-Path -Parent $PSScriptRoot
$root = Split-Path -Parent $src
$xaml = Join-Path $src 'UI\Main.xaml'
$manifest = Join-Path $src 'app.manifest'
$icon = Join-Path $root 'assets\Deck.ico'
$sources = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs' |
    Sort-Object Name,FullName | ForEach-Object { $_.FullName })
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$references = @(
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Xaml.dll',
    '/r:System.Web.Extensions.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll',
    "/r:$framework\WPF\PresentationCore.dll", "/r:$framework\WPF\PresentationFramework.dll", "/r:$framework\WPF\WindowsBase.dll"
)
