$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$artifactDir = Join-Path $root 'test-artifacts'
$uiData = Join-Path $artifactDir 'ui-data'
New-Item -ItemType Directory -Force -Path $artifactDir | Out-Null
if (Test-Path -LiteralPath $uiData) {
    Remove-Item -LiteralPath $uiData -Recurse -Force
}

try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }

$references = @()
foreach ($name in @('PresentationFramework', 'PresentationCore', 'WindowsBase', 'System.Xaml',
                    'System.Windows.Forms', 'System.Drawing', 'System.Web.Extensions',
                    'System.Core', 'System.Xml', 'System.Configuration', 'System')) {
    $asm = [Reflection.Assembly]::LoadWithPartialName($name)
    if ($null -eq $asm) { throw "找不到程序集 $name" }
    $references += ('/r:' + $asm.Location)
}

$sources = @()
foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | Sort-Object Name)) {
    if ($file.Name -eq 'Program.cs') { continue }
    $sources += $file.FullName
}
$sources += (Join-Path $PSScriptRoot 'UiSmoke.cs')

$out = Join-Path $artifactDir 'AccountVault.UiSmoke.exe'
$icon = Join-Path $root 'app.ico'
$manifest = Join-Path $root 'app.manifest'
& $csc /nologo /noconfig /langversion:5 /codepage:65001 /utf8output /optimize+ /debug- /target:exe /platform:anycpu `
    "/out:$out" "/win32manifest:$manifest" "/win32icon:$icon" "/resource:$icon,AccountVault.app.ico" `
    $references $sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$env:ACCOUNTVAULT_DATA_DIR = $uiData
& $out $artifactDir
exit $LASTEXITCODE
