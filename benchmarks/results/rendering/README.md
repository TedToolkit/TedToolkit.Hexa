# Assembly benchmark records

Most comparison files contain process results, with one row per workload
and order. Interleaved files and the three-build rotation controls report individual 32-frame blocks. [Visibility kernels](visibility.csv) holds 15 samples of four
isolated CPU loops from one process.
All runs used a Windows x64 Intel Core i7-14700HX machine, .NET 11
Release and process affinity mask `0xFFFC` except for the explicitly
pinned `0xC0` run. Wall times are local
observations. Compare runs within one file.

| File | Before | After | Process count per version and workload |
| --- | --- | --- | ---: |
| [Dispersed materials](dispersed-materials.csv) | `bc09119` | `8802c6d` | 7 |
| [Changing materials](changing-materials.csv) | `8802c6d` | `b75e9c2` | 3 |
| [Changing poses](poses.csv) | `b75e9c2` | Candidate in the commit introducing this CSV | 5 CPU, 3 per GPU driver |
| [Pose SIMD, original affinity](pose-simd-wide.csv) | `cf11710` | Candidate in this CSV's commit | 5 per protocol |
| [Pose SIMD, pinned to two logical CPUs](pose-simd.csv) | `cf11710` | Candidate in this CSV's commit | 7 per protocol |
| [Pose replay](replay.csv) | `4733cb1` | Candidate in this CSV's commit | 5 paired |
| [Pose replay repeat](replay-repeat.csv) | `4733cb1` | Same candidate | 5 paired |
| [Motion](motion.csv) | `4e3f232` | Candidate in this CSV's commit | 9 paired |
| [Transform control](transform-interleaved.csv) | `4733cb1`, `4e3f232` | Same candidate | 5 interleaved |
| [Position stress](position-interleaved.csv) | `4733cb1`, `4e3f232` | Same candidate | 5 interleaved |
| [Rotation, layout only](rotation-layout.csv) | `4e3f232`, `eee7cd7` | `e71ffa3` | 9 interleaved |
| [Rotation, Position](rotation-position.csv) | `4e3f232`, `eee7cd7` | Candidate in this CSV's commit | 9 interleaved |
| [Rotation, Transform](rotation-transform.csv) | `4e3f232`, `eee7cd7` | Same candidate | 5 interleaved |
| [Every-frame rotation and single scene](rotation-frames.csv) | `eee7cd7` | Same candidate | 7 paired |

For the earlier unpaired cases, take the median of the reported process times in
microseconds. An order penalty divides the shuffled median by the ordered
median for the same version, then subtracts one. The redraw control forces
rendering without instance changes. Blank fields are unmeasured. GPU
completion times include a wait once per group of 32 frames.

## Reproduce

For [rotating scenes](../../../docs/ui/poses.md#reproduce-scene-rotation)
use [summarize-transform.ps1](../../summarize-transform.ps1) for the
three-build files and [summarize-replay.ps1](../../summarize-replay.ps1)
for `rotation-frames.csv`. The three-build runs change renderer every
32 frames. The every-frame run uses three panels of the same version.

For the [motion comparison](../../../docs/ui/poses.md#reproduce-the-motion-comparison)
use `./benchmarks/summarize-replay.ps1 -Path benchmarks/results/rendering/motion.csv`
for paired process ratios and [summarize-transform.ps1](../../summarize-transform.ps1)
with each interleaved CSV for matched block ratios. The latter files label
`4733cb1` as older and `4e3f232` as baseline. The larger combined working set
makes absolute timings across the two protocols unsuitable for comparison.

For the replay and visibility files see the [commands and results](../../../docs/ui/poses.md#command-replay-and-visibility).
The replay comparison uses the same paired protocol as the SIMD files,
including during the high variance first run. Preserve both runs when
comparing workloads. The [summary script](../../summarize-replay.ps1)
reports medians of matched ratios. Replay times are CPU wall times in microseconds.

For the SIMD files, use the [comparison script](../../compare-poses.ps1)
and the [paired and separate protocols](../../../docs/ui/poses.md#comparing-dense-pose-updates).
Match rows by version, round, protocol and workload. For a paired gap,
divide each process's shuffled time by its ordered time, subtract one
and then take the median over processes. We also report the original
ratio of the two independently aggregated medians. The pinned run had
large timing swings. All measurements are retained.

For the earlier three files, build `benchmarks/TedToolkit.Hexa.Rendering.Benchmark` in Release. Run
[the pose workloads](../../../docs/ui/poses.md) and
[the material workloads](../../../docs/ui/materials.md) from the repository
root. GPU commands require a working SDL driver. For an A/B comparison,
build the older revision in another worktree and copy the new benchmark
DLL over the benchmark DLL in a **copy of the older output directory**.
Leave both rendering libraries and native dependencies in that directory
at the older revision. Execute the DLL directly with `dotnet`. Pass
`--compare` after the GPU workload only for the older renderer, whose
upload sizes differ. The CPU pose runs alternated renderer launch order.
The GPU baseline runs preceded the candidate runs. Both used the same
selection and frame sequences.

The harness sources, input seeds and process results are versioned.
Build outputs, local worktrees and scratch logs are excluded.
