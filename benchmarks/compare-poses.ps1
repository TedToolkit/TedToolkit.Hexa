#Requires -Version 7.2
# Run the same Release benchmark against two already built renderer versions.
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $BaselineDirectory,
    [Parameter(Mandatory)] [string] $BaselineRevision,
    [Parameter(Mandatory)] [string] $Output,
    [string] $CandidateDirectory = "$PSScriptRoot/TedToolkit.Hexa.Rendering.Benchmark/bin/Release/net11.0",
    [ValidateRange(1, 100)] [int] $Rounds = 7,
    [switch] $Replay,
    [switch] $Focus,
    [switch] $Rotation,
    [long] $Affinity = 0
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Output) { throw "Choose a new CSV file. $Output already exists." }
$benchmark = 'TedToolkit.Hexa.Rendering.Benchmark.dll'
$reference = Join-Path $PSScriptRoot "../artifacts/pose-reference-$([guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory -Path $reference
# Keep the candidate harness and dependencies identical, apart from the two renderers.
Get-ChildItem -LiteralPath $CandidateDirectory | Copy-Item -Destination $reference -Recurse
foreach ($library in 'TedToolkit.Hexa.Rendering.dll', 'TedToolkit.Hexa.Rendering.SDL3.dll') {
    Copy-Item -LiteralPath (Join-Path $BaselineDirectory $library) -Destination $reference -Force
}
$versions = @(
    @{ version = $BaselineRevision; path = Join-Path $reference $benchmark }
    @{ version = 'candidate'; path = Join-Path $CandidateDirectory $benchmark }
)
$process = [Diagnostics.Process]::GetCurrentProcess()
if ($Affinity) {
    $original = $process.ProcessorAffinity
    $process.ProcessorAffinity = $Affinity
}
$modes = 'transform-changing', 'transform-culled', 'position-changing'
$protocols = 'paired', 'separate'
if ($Replay) {
    $modes += 'position-culled', 'transform-offset', 'transform-partial', 'transform-hidden'
    $protocols = @('paired')
}
if ($Focus) {
    $modes = 'position-culled', 'transform-changing'
    $protocols = @('paired')
}
if ($Rotation) {
    $modes = 'position-culled', 'position-rotating'
    $protocols = @('paired')
}
try {
    'version,round,protocol,workload,order,total_us,writes_us,resolve_us,replay_us,allocated_bytes' |
        Set-Content -LiteralPath $Output -Encoding utf8
    for ($round = 1; $round -le $Rounds; ++$round) {
        foreach ($mode in $modes) {
            foreach ($protocol in $protocols) {
                $options = @("--$mode")
                if ($protocol -eq 'paired') { $options += '--paired' }
                foreach ($index in 0, 1) {
                    $build = $versions[($round - 1 + $index) % 2]
                    $lines = & dotnet $build.path @options
                    if ($LASTEXITCODE) { throw "Benchmark failed $lines" }
                    $count = 0
                    foreach ($line in $lines) {
                        if ($line -notmatch '^CPU (Ordered|Shuffled), ([\d.]+) us, (?:submit [\d.]+ us, )?writes ([\d.]+) us, (?:resolve ([\d.]+) us, replay ([\d.]+) us|0.00 ranges, 0 bytes), 0 B GC$') { continue }
                        if (($protocol -eq 'paired') -ne $Matches.ContainsKey(4)) { throw $line }
                        $build.version, $round, $protocol, $mode, $Matches[1], $Matches[2], $Matches[3],
                            $Matches[4], $Matches[5], 0 -join ',' | Add-Content -LiteralPath $Output -Encoding utf8
                        ++$count
                    }
                    if ($count -ne 2) { throw "Unexpected benchmark output $lines" }
                }
            }
        }
        Write-Host "Completed round $round of $Rounds."
    }
}
finally {
    if ($Affinity) { $process.ProcessorAffinity = $original }
}
