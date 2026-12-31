param([string] $Dxc = "dxc")
$ErrorActionPreference = 'Stop'
$directory = Join-Path $PSScriptRoot '../src/TedToolkit.Hexa.Rendering.SDL3/Shaders'
Push-Location $directory
try {
    foreach ($stage in 'Vertex', 'Fragment') {
        $profile = if ($stage -eq 'Vertex') { 'vs_6_0' } else { 'ps_6_0' }
        $common = @('Surface.hlsl', '-E', "${stage}Main", '-T', $profile, '-O3', '-WX')
        & $Dxc @common -Fo "$stage.dxil"
        if ($LASTEXITCODE) { throw "DXIL failed for $stage" }
        & $Dxc @common -spirv -Fo "$stage.spv"
        if ($LASTEXITCODE) { throw "SPIR-V failed for $stage" }
    }
} finally { Pop-Location }
