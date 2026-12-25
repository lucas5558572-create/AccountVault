# Builds dist\AccountVault.exe with the C# 5 compiler that ships with
# .NET Framework 4.8. No SDK, NuGet package or Visual Studio is required.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Set-Location -LiteralPath $root

$icon = Join-Path $root 'app.ico'
if (-not (Test-Path -LiteralPath $icon)) {
    & (Join-Path $root 'tools\make-icon.ps1') -Output $icon
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "C# compiler not found at $csc"
}

$referenceNames = @(
    'PresentationFramework', 'PresentationCore', 'WindowsBase', 'System.Xaml',
    'System.Windows.Forms', 'System.Drawing', 'System.Web.Extensions',
    'System.Core', 'System.Xml', 'System.Configuration', 'System'
)
$references = @()
foreach ($name in $referenceNames) {
    $assembly = [Reflection.Assembly]::LoadWithPartialName($name)
    if ($null -eq $assembly) {
        throw "Required .NET Framework assembly not found: $name"
    }
    $references += ("/reference:" + $assembly.Location)
}

$outDir = Join-Path $root 'dist'
if (-not (Test-Path -LiteralPath $outDir)) {
    New-Item -ItemType Directory -Path $outDir | Out-Null
}

$sources = Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' |
    Sort-Object Name | ForEach-Object { 'src\' + $_.Name }

$arguments = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/debug-',
    '/codepage:65001', '/utf8output', '/langversion:5', '/noconfig',
    '/out:dist\AccountVault.exe',
    '/win32manifest:app.manifest',
    '/win32icon:app.ico',
    '/resource:app.ico,AccountVault.app.ico'
)
$arguments += $references
$arguments += $sources

Write-Host "Compiling $($sources.Count) C# files..."
& $csc @arguments
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}

Copy-Item -LiteralPath (Join-Path $root 'app.config') -Destination (Join-Path $outDir 'AccountVault.exe.config') -Force
$built = Get-Item -LiteralPath (Join-Path $outDir 'AccountVault.exe')
Write-Host ("Built {0} ({1:N0} bytes) at {2}" -f $built.FullName, $built.Length, $built.LastWriteTime)
