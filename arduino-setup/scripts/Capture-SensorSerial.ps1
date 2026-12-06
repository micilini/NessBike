param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^COM[1-9][0-9]*$')]
    [string] $Port,
    [ValidateRange(8, 180)]
    [int] $DurationSeconds = 60,
    [ValidateLength(1, 64)]
    [string] $CaptureLabel = 'Diagnostic',
    [switch] $WaitForStart,
    [string] $OutputDirectory,
    [string] $CacheDirectory
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'NessBikeSerialProtocol.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'ArduinoWorkspace.psm1') -Force
$workspace = Get-NessBikeArduinoWorkspace -CacheDirectory $CacheDirectory
if (-not $OutputDirectory) {
    $captureName = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $OutputDirectory = Join-Path $workspace.CacheDirectory ('captures/' + $captureName)
}
$runDirectory = Resolve-NessBikeOutputDirectory -Path $OutputDirectory
if (Test-Path -LiteralPath $runDirectory) { throw 'Use a new output directory for each capture.' }
New-Item -ItemType Directory -Path $runDirectory | Out-Null
$statusPath = Join-Path $runDirectory 'status.json'
$startPath = Join-Path $runDirectory 'start.request'
$stopPath = Join-Path $runDirectory 'stop.request'
$samples = [Collections.Generic.List[object]]::new()
$challenge = [Guid]::NewGuid().ToString('N')
$expectedReply = 'NB1,PONG,' + $challenge
$expectedInfo = 'NB1,INFO,SENSOR_PROBE,D2,INPUT_PULLUP,5000,250'
$receivedReply = $false
$receivedInfo = $false
$ready = $false
$previous = $null
$preflightSamples = 0
$captureWatch = $null
$failure = $null
$portClosed = $false
$serial = [IO.Ports.SerialPort]::new($Port, 115200, [IO.Ports.Parity]::None, 8, [IO.Ports.StopBits]::One)
$serial.NewLine = "`n"
$serial.ReadTimeout = 250
$serial.WriteTimeout = 1000
$serial.DtrEnable = $true
$serial.RtsEnable = $false
$rawLog = [IO.StreamWriter]::new((Join-Path $runDirectory 'serial-messages.jsonl'), $false, [Text.UTF8Encoding]::new($false))
$rawLog.AutoFlush = $true

function Write-CaptureStatus {
    param([string] $State)
    [ordered]@{
        State = $State; Port = $Port; CaptureLabel = $CaptureLabel; Directory = $runDirectory
        Samples = $samples.Count; Utc = [DateTime]::UtcNow.ToString('o')
    } | ConvertTo-Json | Set-Content -LiteralPath $statusPath -Encoding UTF8
}

try {
    Write-CaptureStatus -State 'OPENING'
    $serial.Open()
    Start-Sleep -Milliseconds 1800
    $serial.DiscardInBuffer()
    $serial.WriteLine('PING ' + $challenge)
    $serial.WriteLine('INFO')
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $lastSampleAtMs = 0.0
    while ($true) {
        if (-not $ready -and $watch.Elapsed.TotalSeconds -gt 10) { throw 'NessBikeSensor handshake timed out.' }
        if ($ready -and -not $captureWatch -and $watch.Elapsed.TotalSeconds -gt 120) { throw 'No start.request within 120 seconds.' }
        if ($captureWatch -and $captureWatch.Elapsed.TotalSeconds -ge $DurationSeconds) { break }
        if (Test-Path -LiteralPath $stopPath) { break }
        if ($watch.Elapsed.TotalMilliseconds - $lastSampleAtMs -gt 3000) { throw 'No SAMPLE frames for three seconds.' }
        try { $line = $serial.ReadLine().TrimEnd("`r") }
        catch [TimeoutException] { continue }
        $rawLog.WriteLine(([ordered]@{ Utc = [DateTime]::UtcNow.ToString('o'); Line = $line } | ConvertTo-Json -Compress))
        if ($line -eq $expectedReply) { $receivedReply = $true; continue }
        if ($line -eq $expectedInfo) { $receivedInfo = $true; continue }
        if ($line -eq 'NB1,READY,SENSOR_PROBE,D2,INPUT_PULLUP,5000,250' -and -not $previous) { continue }
        if ($line.StartsWith('NB1,CONTACT,')) {
            $null = ConvertFrom-NessBikeContact -Line $line
            continue
        }
        $sample = ConvertFrom-NessBikeSample -Line $line
        if ($previous) { Assert-NessBikeSampleOrder -Previous $previous -Current $sample }
        $previous = $sample
        $preflightSamples++
        $lastSampleAtMs = $watch.Elapsed.TotalMilliseconds
        if (-not $ready -and $receivedReply -and $receivedInfo -and $preflightSamples -ge 3) {
            $ready = $true
            Write-CaptureStatus -State 'WAITING_FOR_START'
        }
        if ($ready -and -not $captureWatch -and (-not $WaitForStart -or (Test-Path -LiteralPath $startPath))) {
            $captureWatch = [Diagnostics.Stopwatch]::StartNew()
            Write-CaptureStatus -State 'RECORDING'
        }
        if (-not $captureWatch) { continue }
        $sample | Add-Member -NotePropertyName ReceivedUtc -NotePropertyValue ([DateTime]::UtcNow.ToString('o'))
        $sample | Add-Member -NotePropertyName ReceivedAfterMs -NotePropertyValue $captureWatch.Elapsed.TotalMilliseconds
        $samples.Add($sample)
    }
    if (-not $receivedReply -or -not $receivedInfo) { throw 'NessBikeSensor identity was not confirmed.' }
    if ($samples.Count -lt 5) { throw 'Insufficient captured samples.' }
}
catch { $failure = $_.Exception.Message }
finally {
    try {
        if ($serial.IsOpen) { $serial.Close() }
        $portClosed = -not $serial.IsOpen
    }
    catch { $failure = 'Port close failure: ' + $_.Exception.Message }
    finally { $serial.Dispose(); $rawLog.Dispose() }
    $samples | Export-Csv -LiteralPath (Join-Path $runDirectory 'samples.csv') -NoTypeInformation -Encoding UTF8
    $pulseDelta = $null
    $boardDurationMs = $null
    if ($samples.Count -gt 1) {
        $pulseDelta = Get-NessBikeCounterDelta -Current $samples[$samples.Count - 1].PulseCount -Previous $samples[0].PulseCount
        $boardDurationMs = Get-NessBikeCounterDelta -Current $samples[$samples.Count - 1].UptimeMs -Previous $samples[0].UptimeMs
    }
    $report = [ordered]@{
        Status = $(if ($failure) { 'FAIL_SERIAL_CAPTURE' } else { 'RECORDED' })
        Source = 'SERIAL_PORT'; Port = $Port; BaudRate = 115200
        Firmware = 'NessBikeSensor'; CaptureLabel = $CaptureLabel
        ChallengeMatched = $receivedReply; FirmwareInfoMatched = $receivedInfo
        Samples = $samples.Count; PulseDeltaBetweenFirstAndLastSample = $pulseDelta
        BoardDurationMs = $boardDurationMs; PortClosed = $portClosed
        PhysicalTurnCountValidation = 'NOT_PERFORMED'; Calibration = 'NOT_PERFORMED'
        Failure = $failure; Utc = [DateTime]::UtcNow.ToString('o')
    }
    $report | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $runDirectory 'summary.json') -Encoding UTF8
    Write-CaptureStatus -State $report.Status
}
$report | ConvertTo-Json
Write-Output ('Capture directory: ' + $runDirectory)
if ($failure) { throw $failure }
