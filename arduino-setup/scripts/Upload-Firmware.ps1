param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^COM[1-9][0-9]*$')]
    [string] $Port,
    [string] $CacheDirectory
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ArduinoWorkspace.psm1') -Force
$workspace = Get-NessBikeArduinoToolchain -CacheDirectory $CacheDirectory
$manifestPath = Join-Path $workspace.BuildDirectory 'firmware-build.json'
$hexPath = Join-Path $workspace.BuildDirectory 'NessBikeSensor.ino.hex'
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf) -or -not (Test-Path -LiteralPath $hexPath -PathType Leaf)) {
    throw 'Build the current firmware with scripts/Build-Firmware.ps1 before uploading.'
}
$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
$sourceHash = (Get-FileHash -LiteralPath (Join-Path $workspace.SketchDirectory 'NessBikeSensor.ino') -Algorithm SHA256).Hash
$firmwareHash = (Get-FileHash -LiteralPath $hexPath -Algorithm SHA256).Hash
if ($manifest.Board -ne 'arduino:avr:uno' -or $manifest.SourceSha256 -ne $sourceHash -or $manifest.FirmwareSha256 -ne $firmwareHash) {
    throw 'The build does not match the current source. Run scripts/Build-Firmware.ps1 again before uploading.'
}
& $workspace.CliPath --config-file $workspace.ConfigurationPath upload --fqbn arduino:avr:uno --port $Port --input-dir $workspace.BuildDirectory --verify
if ($LASTEXITCODE -ne 0) { throw 'Firmware upload or flash verification failed. Check the selected board, cable, port and serial monitor.' }
Write-Output ('NessBikeSensor uploaded and verified on ' + $Port + '.')
