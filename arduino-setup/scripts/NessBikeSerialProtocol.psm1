Set-StrictMode -Version Latest

function ConvertFrom-NessBikeSample {
    param([Parameter(Mandatory = $true)][string] $Line)
    if ($Line -notmatch '^NB1,SAMPLE,[0-9]+,[0-9]+,[0-9]+,[01],[0-9]+$') {
        throw [FormatException]::new('Invalid NB1 SAMPLE frame.')
    }
    $fields = $Line.Split(',')
    [pscustomobject]@{
        Sequence = [uint32]$fields[2]
        UptimeMs = [uint32]$fields[3]
        PulseCount = [uint32]$fields[4]
        InputLevel = [int]$fields[5]
        LastPulseUs = [uint32]$fields[6]
    }
}

function ConvertFrom-NessBikeContact {
    param([Parameter(Mandatory = $true)][string] $Line)
    if ($Line -notmatch '^NB1,CONTACT,[0-9]+,[0-9]+,[0-9]+,[0-9]+$') {
        throw [FormatException]::new('Invalid NB1 CONTACT frame.')
    }
    $fields = $Line.Split(',')
    [pscustomobject]@{
        PulseCount = [uint32]$fields[2]
        HighBeforeClosingUs = [uint32]$fields[3]
        LowBeforePreviousOpeningUs = [uint32]$fields[4]
        RejectedFallingEdges = [uint32]$fields[5]
    }
}

function Get-NessBikeCounterDelta {
    param(
        [Parameter(Mandatory = $true)][uint32] $Current,
        [Parameter(Mandatory = $true)][uint32] $Previous
    )
    [uint32](([uint64]$Current + [uint64]4294967296 - [uint64]$Previous) % [uint64]4294967296)
}

function Assert-NessBikeSampleOrder {
    param(
        [Parameter(Mandatory = $true)][psobject] $Previous,
        [Parameter(Mandatory = $true)][psobject] $Current
    )
    $sequenceDelta = Get-NessBikeCounterDelta -Current $Current.Sequence -Previous $Previous.Sequence
    if ($sequenceDelta -ne 1) { throw 'Missing, duplicate or restarted sample sequence.' }
    $elapsedMs = Get-NessBikeCounterDelta -Current $Current.UptimeMs -Previous $Previous.UptimeMs
    if ($elapsedMs -lt 1 -or $elapsedMs -gt 2000) { throw 'Unexpected board sample interval.' }
    $pulseDelta = Get-NessBikeCounterDelta -Current $Current.PulseCount -Previous $Previous.PulseCount
    $maximumDelta = [Math]::Ceiling($elapsedMs / 5.0) + 1
    if ($pulseDelta -gt $maximumDelta) { throw 'Pulse count reset or incompatible edge rate.' }
}

Export-ModuleMember -Function ConvertFrom-NessBikeSample, ConvertFrom-NessBikeContact, Get-NessBikeCounterDelta, Assert-NessBikeSampleOrder
