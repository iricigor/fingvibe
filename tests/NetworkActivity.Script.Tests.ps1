$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "NetworkActivity.Fixture.ps1")
. (Join-Path $PSScriptRoot "Inventory.Sqlite.Helpers.ps1")
foreach ($name in @("NetworkActivity.Fixture.ps1", "NetworkActivity.Ui.Tests.ps1", "ActivityGrid.Ui.Helpers.ps1")) {
    $errors = $null
    $null = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name), [ref]$null, [ref]$errors)
    if ($errors) { throw ($errors.Message -join "; ") }
}
$ui = Get-Content (Join-Path $PSScriptRoot "NetworkActivity.Ui.Tests.ps1") -Raw
foreach ($required in @('$env:GITHUB_ACTIONS -ne "true"', 'Wait-UiRegressionSurfaceState',
    'Assert-UiRegressionPeers', 'Stop-UiRegressionApp', 'Complete-UiRegressionPhase',
    'NetworkActivityRoom', 'NetworkActivityType', 'NetworkActivityCategory', 'NetworkActivityCell-29-23',
    'BEGIN EXCLUSIVE', 'cancelled', 'network-activity-failure')) {
    if (-not $ui.Contains($required)) { throw "Missing Network activity native contract: $required" }
}
$view = Get-Content (Join-Path $PSScriptRoot "..\src\FingVibe.App\Views\NetworkActivityPageView.xaml.cs") -Raw
if ($view -notmatch 'AsyncSurfaceSession' -or
    $view -notmatch 'AutomationProperties.SetItemStatus\(NetworkActivityScroll, _activitySession.Status\)' -or
    $view -notmatch 'Task.Run' -or $view -notmatch '_activitySession.Cancel\(\)') { throw "Network activity lifecycle wiring is incomplete." }
$xaml = [xml](Get-Content (Join-Path $PSScriptRoot "..\src\FingVibe.App\Views\NetworkPageView.xaml") -Raw)
$namespaces = [Xml.XmlNamespaceManager]::new($xaml.NameTable)
$namespaces.AddNamespace("ui", "http://schemas.microsoft.com/winfx/2006/xaml/presentation")
$namespaces.AddNamespace("x", "http://schemas.microsoft.com/winfx/2006/xaml")
$children = @($xaml.SelectNodes("//ui:ScrollViewer[@x:Name='NetworkPage']/ui:StackPanel/*", $namespaces))
$sections = $xaml.SelectSingleNode("//ui:Grid[@x:Name='NetworkSectionsLayout']", $namespaces)
$sectionCards = if ($sections) { @($sections.SelectNodes("./ui:Border", $namespaces)) } else { @() }
$expectedLinks = @("OpenNetworkHealthButton", "OpenNetworkActivityButton", "OpenServiceStatusButton")
# #780: status first. Identity subtitle, then the three section cards, then connection details, then subnet facts.
if ($children.Count -ne 5 -or
    $children[0].GetAttribute("Name", "http://schemas.microsoft.com/winfx/2006/xaml") -cne "NetworkIdentityText" -or
    $children[1] -ne $sections -or $sectionCards.Count -ne 3 -or
    -not $children[2].SelectSingleNode(".//ui:TextBlock[@x:Name='PublicAddressText']", $namespaces) -or
    -not $children[2].SelectSingleNode(".//ui:TextBlock[@x:Name='GatewayAddressText']", $namespaces) -or
    $sectionCards[0].GetAttribute("Name", "http://schemas.microsoft.com/winfx/2006/xaml") -cne "NetworkHealthSummary" -or
    @(0..2 | Where-Object { -not $sectionCards[$_].SelectSingleNode(
        ".//ui:HyperlinkButton[@x:Name='$($expectedLinks[$_])']", $namespaces) }).Count -ne 0 -or
    $children[3].LocalName -cne "Expander" -or
    -not $children[3].SelectSingleNode(".//ui:TextBlock[@x:Name='SubnetSizeText']", $namespaces) -or
    $children[4].LocalName -cne "Expander" -or
    $xaml.SelectSingleNode("//ui:ComboBox[@x:Name='NetworkActivityPeriod']", $namespaces)) {
    throw "Network must show identity, then Health, Activity and Service status section cards in sidebar order, then connection details, then subnet and data-source expanders, not the activity grid."
}
$activity = [xml](Get-Content (Join-Path $PSScriptRoot "..\src\FingVibe.App\Views\NetworkActivityPageView.xaml") -Raw)
if ($activity.SelectSingleNode("//*[@*[local-name()='Name']='NetworkActivityLayout']").GetAttribute("SizeChanged") -or
    $activity.SelectSingleNode("//*[@*[local-name()='Name']='NetworkActivityInspector']").GetAttribute("Row", "http://schemas.microsoft.com/winfx/2006/xaml/presentation") -eq "0" -or
    $view -notmatch 'averageCells: _activityAverageCells') {
    throw "Heatmap First must keep the full-width grid, lower inspector and available-average row."
}
if (-not $activity.SelectSingleNode("//*[@*[local-name()='Name']='NetworkActivityPeriod']") -or
    -not $activity.SelectSingleNode("//*[local-name()='PageBackButton' and @Destination='Network']")) {
    throw "The dedicated Activity page must retain the grid controls and return to Network."
}
$bin = Join-Path $PSScriptRoot "FingVibe.Core.Tests\bin\Release\net10.0"
$null = [Runtime.InteropServices.NativeLibrary]::Load((Join-Path $bin "runtimes\win-x64\native\e_sqlite3.dll"))
foreach ($name in @("FingVibe.Core.dll", "SQLitePCLRaw.core.dll", "SQLitePCLRaw.provider.e_sqlite3.dll",
    "SQLitePCLRaw.batteries_v2.dll", "Microsoft.Data.Sqlite.dll")) {
    $null = [Reflection.Assembly]::LoadFrom((Join-Path $bin $name))
}
[SQLitePCL.Batteries_V2]::Init()
$fixture = Join-Path ([IO.Path]::GetTempPath()) "fingvibe-network-script-$([Guid]::NewGuid().ToString('N'))"
try {
    $null = New-Item -ItemType Directory -Path $fixture
    New-NetworkActivityFixture $fixture
    $token = [Threading.CancellationToken]::None
    $store = [FingVibe.Core.Storage.DeviceInventoryStore]::new((Join-Path $fixture "inventory.sqlite"))
    $data = $store.LoadMetadataAsync($token).GetAwaiter().GetResult()
    $request = [FingVibe.Core.Models.AnalyticsEvidenceRequest]::new(
        "ui-review-network", "127.0.0.1/32", [DateTimeOffset]::UtcNow, 30, [TimeZoneInfo]::Local, $data.Revision)
    $evidence = $store.QueryAnalyticsAsync($request, $token).GetAwaiter().GetResult()
    if ($evidence.Devices.Count -ne 999 -or $data.LinkedDevices.Count -ne 1) {
        throw "Native fixture must contain 999 logical devices from 1,000 MAC records with one linked pair."
    }
    $contributors = [FingVibe.Core.Models.ActivityContributor[]]@($evidence.Devices | ForEach-Object {
        [FingVibe.Core.Models.ActivityContributor]::new($_.Identity, $null, 0, 0)
    })
    $buckets = [FingVibe.Core.Models.DeviceActivity]::Group($evidence, 1, $token)
    $days = [FingVibe.Core.Models.NetworkActivity]::Count($buckets, $contributors, [FingVibe.Core.Models.ActivityCountFilter]::new(), $token)
    $yesterday = [DateOnly]::FromDateTime([DateTime]::Today.AddDays(-1))
    foreach ($expected in @(@(12, 2, "Exact"), @(13, 0, "Exact"), @(14, 1, "Partial"), @(15, 0, "Unknown"))) {
        $day = @($days | Where-Object { $_.Date -eq $yesterday -and $_.StartHour -eq $expected[0] })[0]
        if ($day.Count -ne $expected[1] -or $day.Coverage.ToString() -ne $expected[2]) { throw "Incorrect native count fixture at $($expected[0]): $day" }
    }
    $week = [FingVibe.Core.Models.NetworkActivity]::ByWeekday($days, $token)
    $wednesday = @($week | Where-Object { $_.Day.ToString() -eq "Wednesday" -and $_.StartHour -eq 9 })[0]
    if ($wednesday.Mean -ne 11 -or $wednesday.ExactDates -ne 3) { throw "Native exact weekday fixture is incorrect." }
    Invoke-InventoryMalformedTimestamp -Path (Join-Path $fixture 'inventory.sqlite') -Table scan_evidence -WhileMalformed {
        $malformedError = $null
        try { $null = $store.QueryAnalyticsAsync($request, $token).GetAwaiter().GetResult() }
        catch { $malformedError = $_.Exception.GetBaseException() }
        if ($malformedError -isnot [IO.InvalidDataException] -or $malformedError.Message -notlike "*inconsistent timestamps*") {
            throw "The malformed Network/equipment fixture must exercise InvalidDataException: $malformedError"
        }
    }
    $restored = $store.QueryAnalyticsAsync($request, $token).GetAwaiter().GetResult()
    if ($restored.Scans.Count -ne $evidence.Scans.Count) { throw "Restoring malformed Network/equipment evidence changed the fixture." }
    $range = Join-Path $fixture "range"
    $null = New-Item -ItemType Directory -Path $range
    New-NetworkActivityFixture $range -CountRange
    $rangeStore = [FingVibe.Core.Storage.DeviceInventoryStore]::new((Join-Path $range "inventory.sqlite"))
    $rangeData = $rangeStore.LoadMetadataAsync($token).GetAwaiter().GetResult()
    $rangeRequest = [FingVibe.Core.Models.AnalyticsEvidenceRequest]::new(
        "ui-review-network", "127.0.0.1/32", [DateTimeOffset]::UtcNow, 7, [TimeZoneInfo]::Local, $rangeData.Revision)
    $rangeEvidence = $rangeStore.QueryAnalyticsAsync($rangeRequest, $token).GetAwaiter().GetResult()
    $rangeContributors = [FingVibe.Core.Models.ActivityContributor[]]@($rangeEvidence.Devices | ForEach-Object {
        [FingVibe.Core.Models.ActivityContributor]::new($_.Identity, $null, 0, 0)
    })
    $rangeDays = [FingVibe.Core.Models.NetworkActivity]::Count(
        [FingVibe.Core.Models.DeviceActivity]::Group($rangeEvidence, 1, $token),
        $rangeContributors, [FingVibe.Core.Models.ActivityCountFilter]::new(), $token)
    foreach ($count in 24..30) {
        $cell = @($rangeDays | Where-Object { $_.Date -eq $yesterday -and $_.StartHour -eq $count - 16 })[0]
        $coverage = if ($count -eq 30) { "Partial" } else { "Exact" }
        if ($cell.Count -ne $count -or $cell.Coverage.ToString() -ne $coverage) {
            throw "The rendered green-scale fixture must contain observed $count ($coverage), got $cell."
        }
    }
} finally {
    if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture -Recurse -Force }
}
Write-Host "Network activity production-query fixture, union/zero/partial/weekday, malformed-evidence restoration and lifecycle contracts passed."
