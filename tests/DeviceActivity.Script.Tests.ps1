$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "DeviceActivity.Fixture.ps1")
. (Join-Path $PSScriptRoot "Inventory.Sqlite.Helpers.ps1")
foreach ($name in @("DeviceActivity.Ui.Tests.ps1", "DeviceActivity.Fixture.ps1")) {
    $errors = $null
    $null = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name), [ref]$null, [ref]$errors)
    if ($errors) { throw ($errors.Message -join "; ") }
}
$ui = Get-Content -LiteralPath (Join-Path $PSScriptRoot "DeviceActivity.Ui.Tests.ps1") -Raw
& {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
    $ast = [Management.Automation.Language.Parser]::ParseInput($ui, [ref]$null, [ref]$null)
    $lookup = $ast.Find({ param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Find-Activity'
    }, $true)
    . ([scriptblock]::Create($lookup.Extent.Text))
    $state = @{ TabChanges = 0; Found = $false }
    $script:root = [pscustomobject]@{}
    $script:root | Add-Member ScriptMethod FindFirst {
        param($Scope, $Condition)
        if ($state.Found) { return 'requested peer' }
        return $null
    }
    function Show-UiRegressionDeviceTabFor {
        param($Root, $Value)
        $state.TabChanges++
        $state.Found = $true
        return $true
    }
    foreach ($case in @(
        @{ Id = 'Loading completed scan evidence'; ByName = $true },
        @{ Id = 'ActivityRefresh'; ByName = $false }
    )) {
        $state.Found = $false
        $result = Find-Activity $case.Id -ByName:$case.ByName -Optional
        if ($null -ne $result -or $state.TabChanges -ne 0) {
            throw "An optional absent Activity peer must not navigate away from the current tab."
        }
    }
    $state.Found = $false
    $result = Find-Activity ActivityWindow
    if ($result -ne 'requested peer' -or $state.TabChanges -ne 1) {
        throw "A required Activity lookup must retain owning-tab navigation."
    }
}
if ($ui -notmatch '\$env:GITHUB_ACTIONS -ne "true"' -or $ui -match 'Stop-Process -Name') {
    throw "Native checks must remain isolated to the disposable runner and owned processes."
}
foreach ($required in @(
    'Wait-UiRegressionState', 'Stop-UiRegressionApp', 'Complete-UiRegressionPhase',
    'Assert-ActivityCancelled $weekdayRequest', 'Assert-ActivityCancelled $deviceRequest',
    'Assert-ActivityCancelled $hoursRequest', 'Assert-ActivityCancelled $navigationRequest',
    '"$($closeRequest.Path).cancelled"', '"$dailyRequest.released"',
    'Wait-UiRegressionSurfaceState', 'Wait-ActivityState "Last 30 days, 1-hour cells" $weekdayRequest.Request',
    'Wait-ActivityState -State Loading', 'Wait-ActivityState -State Error', '$retried = Wait-ActivityState',
    'Assert-ActivityPeers "loading"', 'Assert-ActivityPeers "error"', 'Assert-ActivityPeers "Retry"', 'activity-failure'
)) {
    if (-not $ui.Contains($required)) { throw "Missing native Activity lifecycle evidence: $required" }
}
if ($ui -match 'Current\.Name -(not)?like "Loading\*"') {
    throw "Native Activity checks must wait for the observable Activity state, not loading text."
}
$view = Get-Content -LiteralPath (Join-Path $PSScriptRoot "..\src\FingVibe.App\Views\DeviceDetailsPageView.Activity.cs") -Raw
if ($view -notmatch 'AsyncSurfaceSession' -or $view -notmatch 'AutomationProperties\.SetItemStatus\(ActivityScroll, _activitySession\.Status\)' -or
    $view -match '_activityGeneration') {
    throw "Activity must use the shared AsyncSurfaceSession lifecycle and publish its state on ActivityScroll."
}
$loader = Get-Content -LiteralPath (Join-Path $PSScriptRoot "..\src\FingVibe.App\MainWindow.DeviceActivity.cs") -Raw
if ($loader -notmatch '(?s)if \(IsUiReview && !string.IsNullOrEmpty\(ReviewInventoryPath\).*?FINGVIBE_UI_REVIEW_ACTIVITY_HOLD.*?await DeviceActivityReviewHold.WaitAsync\(holdPath, cancellation\)') {
    throw "Controllable Activity loading must require UI review and an explicitly isolated inventory."
}
[xml]$page = Get-Content -LiteralPath (Join-Path $PSScriptRoot "..\src\FingVibe.App\Views\DeviceDetailsPageView.xaml") -Raw
$card = $page.SelectSingleNode("//*[@*[local-name()='Name']='DeviceActivityCard']")
if (-not $card -or -not $card.NextSibling.SelectSingleNode(".//*[@Text='Scan observations']")) { throw "Activity must precede scan observations." }
if ($card.ParentNode.GetAttribute("Name", "http://schemas.microsoft.com/winfx/2006/xaml") -cne "HistoryPanel") {
    throw "Activity must be on the Device Details History tab."
}
foreach ($id in @("ActivityPeriod", "ActivityHours", "ActivityStatus", "ActivityScroll", "ActivityDetail", "ActivityRefresh")) {
    if (-not $card.SelectSingleNode(".//*[@*[local-name()='Name']='$id']")) { throw "Missing native activity control $id." }
}
if ($card.SelectSingleNode(".//*[@*[local-name()='Name']='ActivityGrid']").GetAttribute("TabFocusNavigation") -cne "Once") {
    throw "Activity grid must expose one Tab stop through TabFocusNavigation=Once."
}
if ((Get-Content -LiteralPath (Join-Path $PSScriptRoot "..\src\FingVibe.App\Views\DeviceDetailsPageView.Activity.cs") -Raw) -match 'IsTabStop') {
    throw "Activity cells must remain keyboard focusable for UI Automation; do not disable IsTabStop."
}
$fixture = Join-Path ([IO.Path]::GetTempPath()) "fingvibe-activity-script-$([Guid]::NewGuid().ToString('N'))"
try {
    $null = New-Item -ItemType Directory -Path $fixture
    New-DeviceActivityFixture $fixture
    $bin = Join-Path $PSScriptRoot "FingVibe.Core.Tests\bin\Release\net10.0"
    $null = [Runtime.InteropServices.NativeLibrary]::Load((Join-Path $bin "runtimes\win-x64\native\e_sqlite3.dll"))
    foreach ($name in @("FingVibe.Core.dll", "SQLitePCLRaw.core.dll", "SQLitePCLRaw.provider.e_sqlite3.dll",
        "SQLitePCLRaw.batteries_v2.dll", "Microsoft.Data.Sqlite.dll")) {
        $null = [Reflection.Assembly]::LoadFrom((Join-Path $bin $name))
    }
    [SQLitePCL.Batteries_V2]::Init()
    Add-DeviceActivityLinkedFixture $fixture
    $store = [FingVibe.Core.Storage.DeviceInventoryStore]::new((Join-Path $fixture "inventory.sqlite"))
    $token = [Threading.CancellationToken]::None
    $saved = $store.LoadMetadataAsync($token).GetAwaiter().GetResult()
    if ($saved.LinkedDevices.Count -ne 1) { throw "Native Activity fixture must persist one linked device." }
    $identity = [FingVibe.Core.Models.LogicalDeviceId]::Mac("001122334455")
    $ids = [FingVibe.Core.Models.LogicalDeviceId[]]@($identity)
    $request = [FingVibe.Core.Models.AnalyticsEvidenceRequest]::new(
        "ui-review-network", "127.0.0.1/32", [DateTimeOffset]::UtcNow, 30, [TimeZoneInfo]::Local, $saved.Revision, $ids)
    $evidence = $store.QueryAnalyticsAsync($request, $token).GetAwaiter().GetResult()
    $buckets = [FingVibe.Core.Models.DeviceActivity]::Group($evidence, 1, $token)
    $yesterday = [DateOnly]::FromDateTime([DateTime]::Today.AddDays(-1))
    $positive = @($buckets.Days | Where-Object { $_.Date -eq $yesterday -and $_.StartHour -eq 11 })[0]
    $negative = @($buckets.Days | Where-Object { $_.Date -eq $yesterday -and $_.StartHour -eq 12 })[0]
    $unknown = @($buckets.Days | Where-Object { $_.Date -eq $yesterday -and $_.StartHour -eq 13 })[0]
    if ($positive.Devices[0].Responded -ne 1 -or $positive.Devices[0].DidNotRespond -ne 2 -or
        $negative.Devices[0].Response.ToString() -ne "DidNotRespond" -or $unknown.Devices[0].Response.ToString() -ne "Unknown") {
        throw "Native daily fixture must expose exactly response+2 negatives, known negative and unknown."
    }
    $weekdays = [FingVibe.Core.Models.DeviceActivity]::ByWeekday($buckets, 0, $token)
    $wednesday = @($weekdays | Where-Object { $_.Day.ToString() -eq "Wednesday" -and $_.StartHour -eq 9 })[0]
    if ($wednesday.RespondingDates -ne 3 -or $wednesday.ApplicableDates -notin @(4, 5) -or
        $wednesday.UnknownDates -ne $wednesday.ApplicableDates - 3) { throw "Native weekday fixture denominator is incorrect." }
    $linkedIdentity = [FingVibe.Core.Models.LogicalDeviceId]::Linked($saved.LinkedDevices[0].Id)
    $linkedIds = [FingVibe.Core.Models.LogicalDeviceId[]]@($linkedIdentity)
    $linkedRequest = [FingVibe.Core.Models.AnalyticsEvidenceRequest]::new(
        "ui-review-network", "127.0.0.1/32", [DateTimeOffset]::UtcNow, 30, [TimeZoneInfo]::Local,
        $saved.Revision, $linkedIds)
    $linkedEvidence = $store.QueryAnalyticsAsync($linkedRequest, $token).GetAwaiter().GetResult()
    $linkedBuckets = [FingVibe.Core.Models.DeviceActivity]::Group($linkedEvidence, 1, $token)
    $linkedPositive = @($linkedBuckets.Days | Where-Object { $_.Date -eq $yesterday -and $_.StartHour -eq 11 })[0]
    if ($linkedEvidence.Devices.Count -ne 1 -or $linkedEvidence.Devices[0].Identity -ne $linkedIdentity -or
        $linkedPositive.Devices[0].Responded -ne 1 -or $linkedPositive.Devices[0].DidNotRespond -ne 2) {
        throw "Native linked Activity identity did not combine the eligible member evidence."
    }
    $writer = [Microsoft.Data.Sqlite.SqliteConnection]::new("Data Source=$(Join-Path $fixture 'inventory.sqlite');Pooling=False")
    try {
        $writer.Open()
        $command = $writer.CreateCommand()
        try {
            $command.CommandText = "BEGIN EXCLUSIVE"
            $null = $command.ExecuteNonQuery()
            $busyError = $null
            try { $null = $store.QueryAnalyticsAsync($request, $token).GetAwaiter().GetResult() }
            catch { $busyError = $_.Exception.GetBaseException() }
            if ($busyError -isnot [IO.IOException] -or $busyError.Message -notlike "*SQLite 5*") {
                throw "An exclusive UI-fixture lock must surface SQLITE_BUSY, not simulate indefinite loading: $busyError"
            }
            $command.CommandText = "ROLLBACK"
            $null = $command.ExecuteNonQuery()
        } finally { $command.Dispose() }
    } finally { $writer.Dispose() }
    $retried = $store.QueryAnalyticsAsync($request, $token).GetAwaiter().GetResult()
    if ($retried.Scans.Count -ne $evidence.Scans.Count) { throw "Retry after releasing contention changed fixture evidence." }
    Invoke-InventoryMalformedTimestamp -Path (Join-Path $fixture 'inventory.sqlite') -Table scan_history -WhileMalformed {
        $malformedError = $null
        try { $null = $store.QueryAnalyticsAsync($request, $token).GetAwaiter().GetResult() }
        catch { $malformedError = $_.Exception.GetBaseException() }
        if ($malformedError -isnot [IO.InvalidDataException] -or $malformedError.Message -notlike "*inconsistent timestamps*") {
            throw "The malformed Device fixture must exercise InvalidDataException: $malformedError"
        }
    }
    $restored = $store.QueryAnalyticsAsync($request, $token).GetAwaiter().GetResult()
    if ($restored.Scans.Count -ne $evidence.Scans.Count) { throw "Restoring malformed Device evidence changed the fixture." }
}
finally {
    if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture -Recurse -Force }
}
Write-Host "Device Activity lifecycle contracts, exact migrated evidence, SQLite contention/Retry and malformed-evidence restoration passed without desktop automation."
