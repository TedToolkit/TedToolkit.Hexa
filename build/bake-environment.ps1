#Requires -Version 7.2
<#
Run the Khronos glTF-IBL-Sampler CLI twice, outside the render loop.
Use -PlanOnly to inspect the argument vectors without invoking a program.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Sampler,
    [Parameter(Mandatory)] [string] $Panorama,
    [Parameter(Mandatory)] [string] $OutputDirectory,
    [ValidateRange(1, 65536)] [int] $SampleCount = 1024,
    [switch] $PlanOnly
)
$ErrorActionPreference = 'Stop'
$exe = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Sampler)
$source = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Panorama)
$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$common = @('-inputPath', $source, '-sampleCount', "$SampleCount", '-targetFormat', 'R16G16B16A16_SFLOAT')
$jobs = @(
    @{ Distribution = 'Lambertian'; Size = 32; Cube = 'diffuse.ktx2'; Lut = 'diffuse-lut.png' }
    @{ Distribution = 'GGX'; Size = 256; Cube = 'specular.ktx2'; Lut = 'brdf.png' }
)
if (!$PlanOnly) {
    foreach ($path in $exe, $source) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing file $path" }
    }
    if (Test-Path -LiteralPath $target) { throw "Choose a new output directory. Already exists $target" }
    $null = [IO.Directory]::CreateDirectory($target)
}
foreach ($job in $jobs) {
    $cube = Join-Path $target $job.Cube
    $lut = Join-Path $target $job.Lut
    $parameters = $common + @('-distribution', $job.Distribution, '-cubeMapResolution', "$($job.Size)",
        '-outCubeMap', $cube, '-outLUT', $lut)
    if ($PlanOnly) {
        [pscustomobject]@{ Executable = $exe; Arguments = $parameters }
        continue
    }
    & $exe @parameters
    if ($LASTEXITCODE -ne 0) { throw "Sampler failed for $($job.Distribution), exit $LASTEXITCODE" }
    if ((Get-Item -LiteralPath $cube).Length -eq 0) { throw "Empty cube map $cube" }
    if ($job.Distribution -eq 'GGX' -and (Get-Item -LiteralPath $lut).Length -eq 0) { throw "Empty BRDF LUT $lut" }
}
if (!$PlanOnly) { Get-ChildItem -LiteralPath $target -File }
