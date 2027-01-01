#Requires -Version 7.2
# Compare processes from the same file, round and workload before taking medians.
[CmdletBinding()]
param([string[]] $Path = @(
    "$PSScriptRoot/results/rendering/replay.csv"
    "$PSScriptRoot/results/rendering/replay-repeat.csv"
))
$ErrorActionPreference = 'Stop'

function Get-MedianPercent([double[]] $Ratio) {
    [Array]::Sort($Ratio)
    $lo = ($Ratio.Length - 1) -shr 1
    $hi = $Ratio.Length -shr 1
    [Math]::Round(50 * ($Ratio[$lo] + $Ratio[$hi]), 1)
}

$ratios = foreach ($file in $Path) {
    $rows = Import-Csv -LiteralPath $file | Where-Object protocol -eq 'paired'
    foreach ($pair in ($rows | Group-Object workload,round)) {
        $v = @{}
        foreach ($row in $pair.Group) {
            $name = if ($row.version -eq 'candidate') { 'new' } else { 'old' }
            $key = $name + $row.order
            if ($v.ContainsKey($key) -or $row.allocated_bytes -ne '0') { throw "Invalid row $file $key" }
            $v[$key] = $row
        }
        if ($v.Count -ne 4) { throw "Incomplete pair in $file $($pair.Name)" }
        $a = $v.oldShuffled
        $b = $v.newShuffled
        [pscustomobject]@{
            Workload = $b.workload
            Total = [double]$b.total_us / $a.total_us - 1
            Writes = [double]$b.writes_us / $a.writes_us - 1
            Resolve = [double]$b.resolve_us / $a.resolve_us - 1
            Replay = [double]$b.replay_us / $a.replay_us - 1
            OldShare = [double]$a.replay_us / $a.total_us
            NewShare = [double]$b.replay_us / $b.total_us
            OldGap = [double]$a.total_us / $v.oldOrdered.total_us - 1
            NewGap = [double]$b.total_us / $v.newOrdered.total_us - 1
        }
    }
}
foreach ($case in ($ratios | Group-Object Workload)) {
    $report = [ordered]@{ Workload = $case.Name; Rounds = $case.Count }
    foreach ($field in 'Total', 'Writes', 'Resolve', 'Replay', 'OldShare', 'NewShare', 'OldGap', 'NewGap') {
        $report[$field] = Get-MedianPercent $case.Group.$field
    }
    [pscustomobject]$report
}
