#Requires -Version 7.2
# Match the three versions on identical blocks before combining processes.
[CmdletBinding()]
param([string] $Path = "$PSScriptRoot/results/rendering/transform-interleaved.csv")
$ErrorActionPreference = 'Stop'

function Get-Median([double[]] $Values) {
    [Array]::Sort($Values)
    $lo = ($Values.Length - 1) -shr 1
    $hi = $Values.Length -shr 1
    ($Values[$lo] + $Values[$hi]) / 2
}

$rows = Import-Csv -LiteralPath $Path
$fields = 'total_us', 'writes_us', 'resolve_us', 'replay_us'
foreach ($version in 'older', 'baseline', 'candidate') {
    $gaps = foreach ($round in ($rows | Where-Object version -eq $version | Group-Object round)) {
        $ordered = $round.Group | Where-Object order -eq 'Ordered'
        $shuffled = $round.Group | Where-Object order -eq 'Shuffled'
        (Get-Median $shuffled.total_us) / (Get-Median $ordered.total_us) - 1
    }
    $cost = [ordered]@{}
    foreach ($field in $fields) {
        $deltas = foreach ($round in ($rows | Where-Object version -eq $version | Group-Object round)) {
            $ordered = $round.Group | Where-Object order -eq 'Ordered'
            $shuffled = $round.Group | Where-Object order -eq 'Shuffled'
            (Get-Median $shuffled.$field) - (Get-Median $ordered.$field)
        }
        $cost[$field] = [Math]::Round((Get-Median $deltas), 2)
    }
    Write-Host "$version order gap $([Math]::Round(100 * (Get-Median $gaps), 1))% across $($gaps.Count) rounds"
    Write-Host "Shuffled minus ordered (us): total $($cost.total_us), writes $($cost.writes_us), resolve $($cost.resolve_us), replay $($cost.replay_us)"
}
foreach ($order in 'Ordered', 'Shuffled') {
    $rounds = $rows | Where-Object order -eq $order | Group-Object round
    foreach ($pair in 'older/baseline', 'baseline/candidate', 'older/candidate') {
        $a, $b = $pair.Split('/')
        $report = [ordered]@{ Order = $order; From = $a; To = $b }
        foreach ($field in $fields) {
            $medians = foreach ($round in $rounds) {
                $blocks = $round.Group | Group-Object block
                if ($blocks.Count -ne 24) { throw "Incomplete round $($round.Name)" }
                $ratios = foreach ($block in $blocks) {
                    $v = @{}
                    foreach ($row in $block.Group) {
                        if ($v.ContainsKey($row.version) -or $row.allocated_bytes -ne '0') { throw "Invalid block" }
                        $v[$row.version] = [double]$row.$field
                    }
                    if ($v.Count -ne 3 -or !$v[$a] -or !$v[$b]) { throw "Missing measurement" }
                    $v[$b] / $v[$a] - 1
                }
                Get-Median $ratios
            }
            $report[$field.Replace('_us', '_pct')] = [Math]::Round(100 * (Get-Median $medians), 1)
        }
        [pscustomobject]$report
    }
}
