param(
    [string] $AppDirectory,
    [string] $BuildTimestamp,
    [string] $Version
)

$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "..\src\FingVibe.App\FingVibe.App.csproj"
$format = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"
$culture = [Globalization.CultureInfo]::InvariantCulture
$styles = [Globalization.DateTimeStyles]::AssumeUniversal -bor [Globalization.DateTimeStyles]::AdjustToUniversal

function Read-BuildMetadata([string] $Json) {
    # Preserve ISO strings verbatim; ConvertFrom-Json can turn them into DateTime values.
    $document = [System.Text.Json.JsonDocument]::Parse($Json)
    try {
        $root = $document.RootElement
        [pscustomobject]@{
            Timestamp = $root.GetProperty("Properties").GetProperty("BuildTimestamp").GetString()
            Stamps = @($root.GetProperty("Items").GetProperty("AssemblyMetadata").EnumerateArray() |
                Where-Object { $_.GetProperty("Identity").GetString() -eq "BuildTimestamp" } |
                ForEach-Object { $_.GetProperty("Value").GetString() })
        }
    }
    finally {
        $document.Dispose()
    }
}

foreach ($kind in @("Development", "Test", "PullRequest", "Release")) {
    $before = [DateTimeOffset]::UtcNow.AddSeconds(-1)
    $output = & dotnet msbuild $project -nologo "-p:BuildKind=$kind" -getProperty:BuildTimestamp -getItem:AssemblyMetadata
    if ($LASTEXITCODE -ne 0) { throw "Could not evaluate $kind build timestamp metadata." }
    $metadata = Read-BuildMetadata ($output -join "`n")
    $timestamp = [DateTimeOffset]::ParseExact($metadata.Timestamp, $format, $culture, $styles)
    if ($timestamp -lt $before -or $timestamp -gt [DateTimeOffset]::UtcNow) {
        throw "$kind timestamp does not represent the actual UTC build time."
    }
    if ($metadata.Stamps.Count -ne 1 -or $metadata.Stamps[0] -cne $metadata.Timestamp) {
        throw "$kind does not embed its timestamp as assembly metadata."
    }
}

$override = "2026-11-01T12:20:35.1234567Z"
$output = & dotnet msbuild $project -nologo "-p:BuildTimestamp=$override" -getProperty:BuildTimestamp -getItem:AssemblyMetadata
if ($LASTEXITCODE -ne 0) { throw "Could not evaluate explicit build timestamp override." }
$metadata = Read-BuildMetadata ($output -join "`n")
if ($metadata.Timestamp -cne $override -or $metadata.Stamps.Count -ne 1 -or $metadata.Stamps[0] -cne $override) {
    throw "The explicit timestamp override was not preserved verbatim."
}

if ($AppDirectory) {
    if (-not $BuildTimestamp -or -not $Version) {
        throw "Published assembly checks require the expected BuildTimestamp and Version."
    }
    $targetFramework = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.TargetFramework
    $expectedTfm = $targetFramework.Split('-')[0]
    $runtime = (Get-Content -LiteralPath (Join-Path $AppDirectory "FingVibe.App.runtimeconfig.json") -Raw |
        ConvertFrom-Json).runtimeOptions
    $bundledCore = @($runtime.includedFrameworks | Where-Object { $_.name -eq "Microsoft.NETCore.App" })
    if ($runtime.tfm -cne $expectedTfm -or $runtime.framework -or $runtime.frameworks -or
        $bundledCore.Count -ne 1 -or
        ([version]$bundledCore[0].version).ToString(2) -cne $expectedTfm.Substring(3)) {
        throw "Published app must bundle its targeted $expectedTfm runtime, not require a separately installed runtime."
    }
    foreach ($fileName in @("coreclr.dll", "hostpolicy.dll", "System.Private.CoreLib.dll")) {
        if (-not (Test-Path -LiteralPath (Join-Path $AppDirectory $fileName) -PathType Leaf)) {
            throw "Published app is missing the self-contained runtime asset $fileName."
        }
    }
    $expectedVersion = [version] $Version
    $assemblyPath = (Resolve-Path (Join-Path $AppDirectory "FingVibe.App.dll")).Path
    $assembly = [Reflection.Assembly]::LoadFrom($assemblyPath)
    $attributes = @($assembly.GetCustomAttributesData() | Where-Object {
        $_.AttributeType.FullName -eq "System.Reflection.AssemblyMetadataAttribute" -and
        $_.ConstructorArguments[0].Value -eq "BuildTimestamp"
    })
    if ($attributes.Count -ne 1 -or $attributes[0].ConstructorArguments[1].Value -cne $BuildTimestamp) {
        throw "Published assembly does not contain the expected build timestamp."
    }
    # About and the window title show the informational version without any +commit suffix.
    $informational = @($assembly.GetCustomAttributesData() | Where-Object {
        $_.AttributeType.FullName -eq "System.Reflection.AssemblyInformationalVersionAttribute"
    })
    if ($informational.Count -ne 1 -or ([string] $informational[0].ConstructorArguments[0].Value).Split('+')[0] -cne $Version) {
        throw "Published assembly informational version does not match $Version."
    }
    # Setup falls back to this file version when adopting an unregistered ZIP/script installation.
    $file = [Diagnostics.FileVersionInfo]::GetVersionInfo($assemblyPath)
    if ($file.FileMajorPart -ne $expectedVersion.Major -or $file.FileMinorPart -ne $expectedVersion.Minor -or
        $file.FileBuildPart -ne $expectedVersion.Build) {
        throw "Published assembly file version $($file.FileVersion) does not match $Version."
    }
}

Write-Host "UTC metadata stamping, all build kinds, explicit override, and requested self-contained artifact timestamp/version checks passed."
