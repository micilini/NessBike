param([string] $CacheDirectory)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Import-Module (Join-Path $PSScriptRoot 'ArduinoWorkspace.psm1') -Force
$workspace = Get-NessBikeArduinoWorkspace -CacheDirectory $CacheDirectory
$cliVersion = '1.6.0'
$coreVersion = '1.8.6'
$archiveName = "arduino-cli_${cliVersion}_Windows_64bit.zip"
$archivePath = Join-Path $workspace.CacheDirectory $archiveName
$expectedSha256 = '2769b9b282ce597db9679d8ec14d726d57004ca4205ef4d7a795bf36b6cdc9d8'
New-Item -ItemType Directory -Path $workspace.CacheDirectory -Force | Out-Null

if (-not (Test-Path -LiteralPath $archivePath)) {
    $archiveUrl = "https://github.com/arduino/arduino-cli/releases/download/v$cliVersion/$archiveName"
    Invoke-WebRequest -UseBasicParsing -Uri $archiveUrl -OutFile $archivePath -TimeoutSec 120
}
if ((Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash -ne $expectedSha256) {
    throw 'The Arduino CLI archive does not match the pinned release SHA-256 checksum.'
}
Expand-Archive -LiteralPath $archivePath -DestinationPath (Join-Path $workspace.CacheDirectory 'cli') -Force
$yamlRoot = $workspace.CacheDirectory.Replace('\', '/').Replace("'", "''")
$configuration = @"
directories:
  data: '$yamlRoot/data'
  downloads: '$yamlRoot/downloads'
  user: '$yamlRoot/sketchbook'
build_cache:
  path: '$yamlRoot/build-cache'
metrics:
  enabled: false
updater:
  enable_notification: false
network:
  cloud_api:
    skip_board_detection_calls: true
  connection_timeout: 45s
output:
  no_color: true
"@
[IO.File]::WriteAllText($workspace.ConfigurationPath, $configuration, [Text.UTF8Encoding]::new($false))
& $workspace.CliPath --config-file $workspace.ConfigurationPath core update-index
if ($LASTEXITCODE -ne 0) { throw 'Could not update the official Arduino board indexes.' }
& $workspace.CliPath --config-file $workspace.ConfigurationPath core install "arduino:avr@$coreVersion"
if ($LASTEXITCODE -ne 0) { throw 'Could not install the Arduino AVR board core.' }
& $workspace.CliPath version
if ($LASTEXITCODE -ne 0) { throw 'Could not read the Arduino CLI version.' }
& $workspace.CliPath --config-file $workspace.ConfigurationPath core list
if ($LASTEXITCODE -ne 0) { throw 'Could not list installed board cores.' }
Write-Output ('Arduino setup complete. Cache: ' + $workspace.CacheDirectory)
