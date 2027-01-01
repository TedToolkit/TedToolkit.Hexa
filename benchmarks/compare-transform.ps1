#Requires -Version 7.2
# Compare three renderer builds in one process per round, rotating the execution order.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $OlderDirectory,
    [Parameter(Mandatory)] [string] $BaselineDirectory,
    [Parameter(Mandatory)] [string] $Output,
    [ValidateSet('transform-changing', 'position-culled')] [string] $Workload = 'transform-changing',
    [string] $CandidateDirectory = "$PSScriptRoot/TedToolkit.Hexa.Rendering.Benchmark/bin/Release/net11.0",
    [ValidateRange(1, 100)] [int] $Rounds = 5,
    [long] $Affinity = 0
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Output) { throw "Choose a new CSV file. $Output already exists." }
$benchmark = Join-Path $CandidateDirectory 'TedToolkit.Hexa.Rendering.Benchmark.dll'
$process = [Diagnostics.Process]::GetCurrentProcess()
if ($Affinity) {
    $original = $process.ProcessorAffinity
    $process.ProcessorAffinity = $Affinity
}
try {
    'round,workload,block,version,order,total_us,writes_us,resolve_us,replay_us,allocated_bytes' |
        Set-Content -LiteralPath $Output -Encoding utf8
    for ($round = 1; $round -le $Rounds; ++$round) {
        $lines = & dotnet $benchmark "--$Workload" --interleave $OlderDirectory $BaselineDirectory
        if ($LASTEXITCODE -or $lines.Count -ne 144) { throw "Incomplete round $round" }
        $rows = foreach ($line in $lines) {
            if ($line -notmatch "^$Workload,\d+,(older|baseline|candidate),(Ordered|Shuffled),(\d+\.\d+,){4}0$") {
                throw "Unexpected benchmark output $line"
            }
            "$round,$line"
        }
        $rows | Add-Content -LiteralPath $Output -Encoding utf8
        Write-Host "Completed round $round of $Rounds."
    }
}
finally {
    if ($Affinity) { $process.ProcessorAffinity = $original }
}
