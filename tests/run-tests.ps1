$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$artifactDir = Join-Path $root 'test-artifacts'
New-Item -ItemType Directory -Force -Path $artifactDir | Out-Null
$references = @()
foreach ($name in @('System', 'System.Core', 'System.Web.Extensions')) {
    $asm = [Reflection.Assembly]::LoadWithPartialName($name)
    if ($null -eq $asm) { throw "找不到程序集 $name" }
    $references += ('/r:' + $asm.Location)
}
$sources = @()
foreach ($name in @('Models.cs', 'Security.cs', 'AppServices.cs', 'VaultService.cs', 'VaultQueries.cs')) {
    $sources += (Join-Path $root ('src\' + $name))
}
$sources += (Join-Path $PSScriptRoot 'TestRunner.cs')
$out = Join-Path $artifactDir 'AccountVault.Tests.exe'
& $csc /nologo /noconfig /langversion:5 /codepage:65001 /utf8output /optimize+ /debug- /target:exe "/out:$out" $references $sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $out
exit $LASTEXITCODE
