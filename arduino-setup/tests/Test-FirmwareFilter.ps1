param(
    [string] $CacheDirectory,
    [string] $VisualStudioPath
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot '../scripts/ArduinoWorkspace.psm1') -Force
$workspace = Get-NessBikeArduinoWorkspace -CacheDirectory $CacheDirectory
$testOutput = Join-Path $workspace.CacheDirectory 'test-results/firmware'
if (-not $VisualStudioPath) {
    $vsLocator = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    if (-not (Test-Path -LiteralPath $vsLocator -PathType Leaf)) { throw 'Install the MSVC x64 build tools or specify -VisualStudioPath.' }
    $VisualStudioPath = & $vsLocator -latest -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
}
if (-not $VisualStudioPath) { throw 'MSVC x64 tools were not found.' }
Import-Module (Join-Path $VisualStudioPath 'Common7/Tools/Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $VisualStudioPath -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64' | Out-Null
New-Item -ItemType Directory -Force -Path $testOutput | Out-Null
& cl.exe /nologo /std:c++17 /EHsc /W4 /WX /utf-8 (Join-Path $PSScriptRoot 'NessBikeSensorTests.cpp') "/I$(Join-Path $PSScriptRoot 'stubs')" "/Fo$testOutput/NessBikeSensorTests.obj" "/Fe$testOutput/NessBikeSensorTests.exe"
if ($LASTEXITCODE -ne 0) { throw 'Firmware regression tests did not compile.' }
$testResult = & (Join-Path $testOutput 'NessBikeSensorTests.exe')
if ($LASTEXITCODE -ne 0) { throw 'Firmware regression tests failed.' }
$testResult | Set-Content -LiteralPath (Join-Path $testOutput 'verification.json') -Encoding UTF8
$testResult
