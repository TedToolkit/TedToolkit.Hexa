param([string] $Dxc = "dxc")
$ErrorActionPreference = 'Stop'
$directory = Join-Path $PSScriptRoot '../src/TedToolkit.Hexa.Rendering.SDL3/Shaders'
Push-Location $directory
try {
    foreach ($name in 'Vertex', 'UvVertex', 'Fragment', 'OverlayVertex', 'OverlayFragment', 'Scatter') {
        $stage = if ($name.EndsWith('Vertex')) { 'Vertex' } else { 'Fragment' }
        $source = if ($name.StartsWith('Overlay')) { 'Overlay.hlsl' } else { 'Surface.hlsl' }
        $profile = if ($stage -eq 'Vertex') { 'vs_6_0' } else { 'ps_6_0' }
        if ($name -eq 'Scatter') {
            $stage = $name
            $source = 'Scatter.hlsl'
            $profile = 'cs_6_0'
        }
        $common = @($source, '-E', "${stage}Main", '-T', $profile, '-O3', '-WX')
        if ($name -eq 'UvVertex') { $common += @('-D', 'TEXTURED=1') }
        & $Dxc @common -Fo "$name.dxil"
        if ($LASTEXITCODE) { throw "DXIL failed for $stage" }
        & $Dxc @common -spirv -Fo "$name.spv"
        if ($LASTEXITCODE) { throw "SPIR-V failed for $stage" }
    }
} finally { Pop-Location }
