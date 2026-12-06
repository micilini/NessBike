param([string] $CacheDirectory)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot '../scripts/NessBikeSerialProtocol.psm1') -Force
Import-Module (Join-Path $PSScriptRoot '../scripts/ArduinoWorkspace.psm1') -Force
$passed = [Collections.Generic.List[string]]::new()

function Expect-Rejection {
    param([string] $Name, [scriptblock] $Action)
    $rejected = $false
    try { & $Action | Out-Null }
    catch { $rejected = $true }
    if (-not $rejected) { throw ('Expected rejection: ' + $Name) }
    $passed.Add($Name)
}

$first = ConvertFrom-NessBikeSample 'NB1,SAMPLE,1,250,0,1,0'
$next = ConvertFrom-NessBikeSample 'NB1,SAMPLE,2,500,3,0,475000'
Assert-NessBikeSampleOrder -Previous $first -Current $next
if ($next.PulseCount -ne 3 -or $next.InputLevel -ne 0) { throw 'Incorrect parsed fields.' }
$passed.Add('Nominal closed-contact sample')

$beforeWrap = ConvertFrom-NessBikeSample 'NB1,SAMPLE,4294967295,4294967200,4294967295,1,4294950000'
$afterWrap = ConvertFrom-NessBikeSample 'NB1,SAMPLE,0,154,1,0,123000'
Assert-NessBikeSampleOrder -Previous $beforeWrap -Current $afterWrap
if ((Get-NessBikeCounterDelta -Current $afterWrap.PulseCount -Previous $beforeWrap.PulseCount) -ne 2) { throw 'Incorrect wrapped pulse delta.' }
if ((Get-NessBikeCounterDelta -Current $afterWrap.UptimeMs -Previous $beforeWrap.UptimeMs) -ne 250) { throw 'Incorrect wrapped board interval.' }
$passed.Add('Sequence, clock and pulse count rollover')

Expect-Rejection 'Wrong firmware frame' { ConvertFrom-NessBikeSample 'NB1,HEARTBEAT,1,1000,0' }
Expect-Rejection 'Missing field' { ConvertFrom-NessBikeSample 'NB1,SAMPLE,1,250,0,1' }
Expect-Rejection 'Negative count' { ConvertFrom-NessBikeSample 'NB1,SAMPLE,1,250,-1,1,0' }
Expect-Rejection 'Count outside UInt32' { ConvertFrom-NessBikeSample 'NB1,SAMPLE,1,250,4294967296,1,0' }
Expect-Rejection 'Invalid digital level' { ConvertFrom-NessBikeSample 'NB1,SAMPLE,1,250,0,2,0' }
Expect-Rejection 'Duplicate sequence' { Assert-NessBikeSampleOrder -Previous $first -Current $first }
Expect-Rejection 'Lost sample' { Assert-NessBikeSampleOrder -Previous $first -Current (ConvertFrom-NessBikeSample 'NB1,SAMPLE,3,750,3,1,475000') }
Expect-Rejection 'Board restart' { Assert-NessBikeSampleOrder -Previous $next -Current $first }
Expect-Rejection 'Pulse count restart' { Assert-NessBikeSampleOrder -Previous $next -Current (ConvertFrom-NessBikeSample 'NB1,SAMPLE,3,750,0,1,0') }
Expect-Rejection 'Impossible rate for the configured filter' { Assert-NessBikeSampleOrder -Previous $first -Current (ConvertFrom-NessBikeSample 'NB1,SAMPLE,2,500,100,0,490000') }

$contact = ConvertFrom-NessBikeContact 'NB1,CONTACT,3,60,170164840,4'
if ($contact.PulseCount -ne 3 -or $contact.HighBeforeClosingUs -ne 60 -or
    $contact.LowBeforePreviousOpeningUs -ne 170164840 -or $contact.RejectedFallingEdges -ne 4) {
    throw 'Incorrect parsed contact timing.'
}
$passed.Add('Contact timing diagnostics')
Expect-Rejection 'Missing contact timing field' { ConvertFrom-NessBikeContact 'NB1,CONTACT,3,60,4' }
Expect-Rejection 'Negative contact duration' { ConvertFrom-NessBikeContact 'NB1,CONTACT,3,-60,170164840,4' }
Expect-Rejection 'Contact duration outside UInt32' { ConvertFrom-NessBikeContact 'NB1,CONTACT,3,4294967296,170164840,4' }

$workspace = Get-NessBikeArduinoWorkspace -CacheDirectory $CacheDirectory
$directory = Join-Path $workspace.CacheDirectory 'test-results/protocol'
New-Item -ItemType Directory -Path $directory -Force | Out-Null
$report = [ordered]@{ Result = 'PASS_PARSER_ONLY'; Source = 'SYNTHETIC_PROTOCOL_TESTS'; Cases = $passed; PortOpened = $false; PhysicalSensorValidation = 'NOT_PERFORMED' }
$report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $directory 'verification.json') -Encoding UTF8
$report | ConvertTo-Json -Depth 4
