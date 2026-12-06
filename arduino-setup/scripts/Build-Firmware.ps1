param([string] $CacheDirectory)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ArduinoWorkspace.psm1') -Force
$workspace = Get-NessBikeArduinoToolchain -CacheDirectory $CacheDirectory
New-Item -ItemType Directory -Path $workspace.BuildDirectory -Force | Out-Null
& $workspace.CliPath --config-file $workspace.ConfigurationPath compile --fqbn arduino:avr:uno --warnings all --build-path $workspace.BuildDirectory $workspace.SketchDirectory
if ($LASTEXITCODE -ne 0) { throw 'NessBikeSensor compilation failed. No board was changed.' }
$sketchPath = Join-Path $workspace.SketchDirectory 'NessBikeSensor.ino'
$hexPath = Join-Path $workspace.BuildDirectory 'NessBikeSensor.ino.hex'
if (-not (Test-Path -LiteralPath $hexPath -PathType Leaf)) { throw 'The compiler did not produce the expected firmware HEX file.' }
[ordered]@{
    Firmware = 'NessBikeSensor'
    Board = 'arduino:avr:uno'
    SourceSha256 = (Get-FileHash -LiteralPath $sketchPath -Algorithm SHA256).Hash
    FirmwareSha256 = (Get-FileHash -LiteralPath $hexPath -Algorithm SHA256).Hash
    BuiltAtUtc = [DateTime]::UtcNow.ToString('o')
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $workspace.BuildDirectory 'firmware-build.json') -Encoding UTF8
Write-Output ('Firmware built. No serial port was opened. Output: ' + $workspace.BuildDirectory)
