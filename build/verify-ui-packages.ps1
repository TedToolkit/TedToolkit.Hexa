# Check the Release packages produced by the checks and optionally the gallery.
param([switch] $IncludeOptional)
$ErrorActionPreference = 'Stop'

function Test-HexaPackage([string] $Id, [string[]] $Dependencies) {
    $directory = Join-Path $PSScriptRoot "../src/$Id/bin/Release"
    $package = Get-ChildItem -LiteralPath $directory -Filter "$Id.*.nupkg" |
        Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
    if (!$package) { throw "Missing package for $Id" }

    $zip = [IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        $targets = @('net8.0', 'net9.0')
        if ($Id -ne 'TedToolkit.Hexa.UI.Markdown') { $targets += 'net7.0' }
        $required = @("$Id.nuspec", 'README.md', 'Icon.jpg')
        foreach ($target in $targets) { $required += "lib/$target/$Id.dll" }
        if ($Id -eq 'TedToolkit.Hexa.UI') {
            foreach ($assembly in 'TedToolkit.Hexa.UI.CodeFixes', 'TedToolkit.Hexa.UI.Generator', 'TedToolkit.RoslynHelper', 'ZString') {
                $required += "analyzers/dotnet/roslyn5.0/cs/$assembly.dll"
            }
            if ($zip.GetEntry('buildTransitive/TedToolkit.Hexa.UI.targets')) {
                throw "The UI package must not change the consumer's compiler options."
            }
            foreach ($entry in $zip.Entries) {
                if ($entry.FullName -match '^lib/.*/(Microsoft\.CodeAnalysis.*|TedToolkit\.RoslynHelper|ZString|TedToolkit\.Hexa\.UI\.(Generator|CodeFixes))\.dll$') {
                    throw "Unexpected runtime assembly $($entry.FullName)"
                }
            }
        }
        foreach ($path in $required) {
            if (!$zip.GetEntry($path)) { throw "$Id is missing $path" }
        }
        $manifest = [xml]::new()
        $stream = $zip.GetEntry("$Id.nuspec").Open()
        try { $manifest.Load($stream) } finally { $stream.Dispose() }

        $metadata = $manifest.package.metadata
        if ($metadata.id -cne $Id -or $metadata.repository.url -cne 'https://github.com/TedToolkit/TedToolkit.Hexa') {
            throw "Incorrect package identity or repository in $Id"
        }
        $groups = @($metadata.dependencies.group)
        if (Compare-Object $targets @($groups.targetFramework)) {
            throw "Unexpected target frameworks in $Id ($($groups.targetFramework -join ', '))"
        }
        foreach ($group in $groups) {
            $references = @($group.dependency | Where-Object { $_ })
            if (Compare-Object $Dependencies @($references | ForEach-Object { $_.id })) {
                throw "Unexpected dependencies in $Id for $($group.targetFramework)"
            }
            foreach ($reference in $references) {
                if ($reference.id -like 'TedToolkit.Hexa.*' -and $reference.version -ne $metadata.version) {
                    throw "$Id references a different release of $($reference.id)"
                }
            }
        }
        Write-Output "$($package.Name) [$($groups.targetFramework -join ', ')] -> $($Dependencies -join ', ')"
    }
    finally { $zip.Dispose() }
}

Test-HexaPackage 'TedToolkit.Hexa.UI' @('TedToolkit.Hexa.Raii.ImGui', 'Hexa.NET.ImGui')
Test-HexaPackage 'TedToolkit.Hexa.UI.Styles' @('TedToolkit.Hexa.UI')
Test-HexaPackage 'TedToolkit.Hexa.UI.Themes' @('TedToolkit.Hexa.UI.Styles')
if ($IncludeOptional) {
    Test-HexaPackage 'TedToolkit.Hexa.Rendering' @()
    Test-HexaPackage 'TedToolkit.Hexa.Rendering.SDL3' @('TedToolkit.Hexa.Rendering', 'Hexa.NET.SDL3')
    Test-HexaPackage 'TedToolkit.Hexa.UI.Viewport' @('TedToolkit.Hexa.Rendering.SDL3', 'TedToolkit.Hexa.UI.SDL3')
    Test-HexaPackage 'TedToolkit.Hexa.UI.Motion' @('TedToolkit.Hexa.UI')
    Test-HexaPackage 'TedToolkit.Hexa.UI.RichText' @('TedToolkit.Hexa.UI')
    Test-HexaPackage 'TedToolkit.Hexa.UI.SDL3' @('TedToolkit.Hexa.UI', 'Hexa.NET.SDL3', 'Hexa.NET.ImGui.Backends.SDL3')
    Test-HexaPackage 'TedToolkit.Hexa.UI.Markdown' @('TedToolkit.Hexa.UI', 'ktsu.ImGui.Markdown', 'ktsu.ImGui.SyntaxHighlighting')
}
