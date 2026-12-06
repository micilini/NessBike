param(
    [Parameter(Mandatory = $true)][string]$Executable,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('NessBike-shutdown-' + [Guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
$appExecutable = (Resolve-Path -LiteralPath $Executable).Path
$results = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $results) { throw 'Use a new output directory.' }
New-Item -ItemType Directory -Path $results | Out-Null

function Invoke-AppCheck([string]$Mode, [string]$Directory, [string]$Report) {
    $check = Start-Process -FilePath $appExecutable -ArgumentList ($Mode + ' "' + $Directory + '"') -WindowStyle Normal -PassThru
    try {
        if (-not $check.WaitForExit(30000)) { throw "$Mode exceeded its deadline." }
        $reportPath = Join-Path $Directory $Report
        if ($check.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $reportPath)) {
            $failurePath = Join-Path $Directory 'failure.txt'
            if (Test-Path -LiteralPath $failurePath) { Get-Content -LiteralPath $failurePath | Write-Output }
            throw "$Mode failed or another running instance rejected the check."
        }
        Get-Content -LiteralPath $reportPath | Write-Output
    }
    finally {
        $check.Refresh()
        if (-not $check.HasExited) { Stop-Process -Id $check.Id -Force }
        $check.Dispose()
    }
}

Invoke-AppCheck '--verify-closing' (Join-Path $results 'closing') 'closing-verification.json'
foreach ($termination in @('powershell', 'taskkill')) {
    $fixtureDirectory = Join-Path $results $termination
    $fixture = Start-Process -FilePath $appExecutable -ArgumentList ('--checkpoint-fixture "' + $fixtureDirectory + '"') -WindowStyle Hidden -PassThru
    $observer = $null
    try {
        $readyPath = Join-Path $fixtureDirectory 'fixture-ready.json'
        $deadline = [DateTime]::UtcNow.AddSeconds(30)
        while (-not (Test-Path -LiteralPath $readyPath)) {
            $fixture.Refresh()
            if ($fixture.HasExited -or [DateTime]::UtcNow -gt $deadline) {
                $failurePath = Join-Path $fixtureDirectory 'failure.txt'
                if (Test-Path -LiteralPath $failurePath) { Get-Content -LiteralPath $failurePath | Write-Output }
                throw 'The isolated checkpoint fixture did not become ready.'
            }
            Start-Sleep -Milliseconds 100
        }
        $ready = Get-Content -LiteralPath $readyPath -Raw | ConvertFrom-Json
        if ($ready.ProcessId -ne $fixture.Id -or $ready.Checkpoint.Telemetry.Events -ne 5) {
            throw 'The ready checkpoint does not belong to the verification process.'
        }
        # Keep the kernel mutex alive so the next process also exercises abandoned-owner recovery.
        $observer = [Threading.Mutex]::OpenExisting('Local\MICILINI.NessBike')
        if ($termination -eq 'powershell') { Stop-Process -Id $fixture.Id -Force }
        else {
            & taskkill.exe /PID $fixture.Id /F | Write-Output
            if ($LASTEXITCODE -ne 0) { throw 'taskkill failed.' }
        }
        if (-not $fixture.WaitForExit(5000)) { throw 'The fixture did not terminate.' }
        Invoke-AppCheck '--verify-recovery' $fixtureDirectory 'recovery-verification.json'
    }
    finally {
        if ($null -ne $observer) { $observer.Dispose() }
        $fixture.Refresh()
        if (-not $fixture.HasExited) { Stop-Process -Id $fixture.Id -Force }
        $fixture.Dispose()
    }
}
@{
    Status = 'PASS_SHUTDOWN'
    WindowClose = $true
    AltF4 = $true
    PowerShellForceKillRecovery = $true
    TaskkillForceRecovery = $true
    AbandonedMutexRecovery = $true
    HardwareOpened = $false
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $results 'shutdown-verification.json')
Write-Output $results
