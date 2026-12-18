param([Parameter(Mandatory)][string] $AppPath, [Parameter(Mandatory)][string] $ScreenshotDirectory)
$ErrorActionPreference = "Stop"
if ($env:GITHUB_ACTIONS -ne "true") { throw "Network activity checks require a disposable GitHub Actions desktop." }
. (Join-Path $PSScriptRoot "..\.github\scripts\UiReviewScreenshot.ps1")
. (Join-Path $PSScriptRoot "..\.github\scripts\UiReviewAppearance.ps1")
. (Join-Path $PSScriptRoot "UiRegression\Helpers.ps1")
. (Join-Path $PSScriptRoot "Inventory.Sqlite.Helpers.ps1")
. (Join-Path $PSScriptRoot "NetworkActivity.Fixture.ps1")
Initialize-InventorySqlite $AppPath
$null = [Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $AppPath) "FingVibe.Core.dll"))
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
. (Join-Path $PSScriptRoot "ActivityGrid.Ui.Helpers.ps1")

function Find-NetworkActivity([string] $Id) {
    if (-not $script:root) { return $null }
    $scope = $script:root
    if ($Id -like "NetworkActivityCell-*") { $scope = Find-NetworkActivity NetworkActivityScroll }
    if ($scope) {
        $scope.FindFirst([Windows.Automation.TreeScope]::Descendants,
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty, $Id))
    }
}
function Wait-NetworkActivity([int] $After = 0, [string] $State = "Ready", [string] $Selection) {
    Wait-UiRegressionSurfaceState -GetElement { Find-NetworkActivity NetworkActivityScroll } `
        -Description "Network activity" -After $After -State $State -Selection $Selection
}
function Show-NetworkActivity([string] $Id) {
    $target = Find-NetworkActivity $Id
    if ($target.Current.IsKeyboardFocusable) {
        $target.SetFocus()
        $pattern = $null
        if ($target.TryGetCurrentPattern([Windows.Automation.ScrollItemPattern]::Pattern, [ref]$pattern)) { $pattern.ScrollIntoView() }
        $null = Wait-UiRegressionState -Description "Visible Network activity $Id" -Condition {
            $current = Find-NetworkActivity $Id
            $current -and (Test-UiRegressionElementWithin $current (Find-NetworkActivity NetworkActivityPage) $script:root)
        }
        return Find-NetworkActivity $Id
    }
    Show-UiRegressionScrollTargets -Description "Network activity $Id" -GetViewport { Find-NetworkActivity NetworkActivityPage } `
        -GetWindow { $script:root } -GetTargets { Find-NetworkActivity $Id }
}
function Choose-NetworkActivity([string] $Id, [string] $Choice) {
    $before = (Get-UiRegressionSurfaceState -GetElement { Find-NetworkActivity NetworkActivityScroll } -Description Network).Request
    $null = Show-NetworkActivity $Id
    Set-UiReviewAppearanceChoice -Root $script:root -Picker $Id -Choice $Choice
    $null = Wait-NetworkActivity $before
}
function Assert-NetworkCell([string] $Id, [string] $Pattern) {
    $cell = Show-NetworkActivity $Id
    if ($cell.Current.Name -notlike $Pattern) { throw "Incorrect $Id`: $($cell.Current.Name)" }
    $null = Wait-UiRegressionState -Description "Current network cell details" -Condition {
        (Find-NetworkActivity NetworkActivityDetail).Current.Name -eq $cell.Current.Name
    }
}
function Assert-NetworkGap([string] $Id) {
        Assert-NetworkCell $Id "*No scan evidence*"
        $cell = Show-NetworkActivity $Id
        $condition = [Windows.Automation.PropertyCondition]::new(
            [Windows.Automation.AutomationElement]::AutomationIdProperty, "$Id-Glyph")
        $glyph = [Windows.Automation.TreeWalker]::new($condition).GetFirstChild($cell)
        if (-not $glyph -or $glyph.Current.Name -ne "") { throw "Historical gaps must have no visible count or question mark." }
}
function Assert-NetworkGreenRange {
        $sample = [Drawing.Bitmap]::new(1, 1)
        $graphics = [Drawing.Graphics]::FromImage($sample)
        try {
            foreach ($count in 24..30) {
                $cell = Show-NetworkActivity "NetworkActivityCell-5-$($count - 16)"
                $null = Assert-ActivityGridGlyph $cell "$count"
                $bounds = $cell.Current.BoundingRectangle
                $graphics.CopyFromScreen([int]$bounds.Left + 6, [int]$bounds.Top + 6, 0, 0, [Drawing.Size]::new(1, 1))
                $color = $sample.GetPixel(0, 0)
                $fraction = ($count - 24) / 6
                $expected = @((206 + (21 - 206) * $fraction), (232 + (114 - 232) * $fraction), (216 + (60 - 216) * $fraction))
                $actual = @($color.R, $color.G, $color.B)
                for ($channel = 0; $channel -lt 3; $channel++) {
                    if ([Math]::Abs($actual[$channel] - $expected[$channel]) -gt 2) {
                        throw "Rendered count $count does not use its observed-range green: $color."
                    }
                }
            }
        } finally { $graphics.Dispose(); $sample.Dispose() }
    }
function Assert-NetworkPeers {
    Assert-UiRegressionPeers -Root $script:root -Description "Network activity state" -AutomationIds @(
        "NetworkActivityPeriod", "NetworkActivityRoom", "NetworkActivityType", "NetworkActivityCategory",
        "NetworkActivityHours", "NetworkActivityWindow", "NetworkActivityStatus", "NetworkActivityScroll",
        "NetworkActivityLegend", "NetworkActivityDetail", "NetworkActivityRefresh")
}
function Start-NetworkApp {
    $script:process = Start-Process -FilePath $AppPath -PassThru
    $null = Wait-UiRegressionState -Description "Network fixture startup" -Condition {
        $script:process.Refresh()
        if ($script:process.HasExited) { throw "Network fixture app exited." }
        $script:process.MainWindowHandle -ne [IntPtr]::Zero
    }
    Initialize-UiReviewWindow $script:process.MainWindowHandle
    $script:root = [Windows.Automation.AutomationElement]::FromHandle($script:process.MainWindowHandle)
    $null = Wait-UiRegressionState -Description "Network navigation" -Condition { Find-NetworkActivity NetworkNavItem }
    (Find-NetworkActivity NetworkNavItem).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $null = Wait-UiRegressionState -Description "Network Activity subtab available" -Condition { Find-NetworkActivity NetworkActivityNavItem }
    (Find-NetworkActivity NetworkActivityNavItem).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
}
function Hold-NetworkActivity {
    $before = (Get-UiRegressionSurfaceState -GetElement { Find-NetworkActivity NetworkActivityScroll } -Description Network).Request
    $existing = @([IO.Directory]::GetFiles($fixture, "network-hold.*.started"))
    Set-Content -LiteralPath $hold -Value hold
    (Show-NetworkActivity NetworkActivityRefresh).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    $state = Wait-NetworkActivity $before Loading
    Assert-NetworkPeers
    if (Find-NetworkActivity NetworkActivityCell-0-0) { throw "Stale cells remain while loading." }
    $script:held = $null
    $null = Wait-UiRegressionState -Description "Held network loader" -Condition {
        $requests = @([IO.Directory]::GetFiles($fixture, "network-hold.*.started") | Where-Object { $_ -notin $existing })
        if ($requests.Count -eq 1) { $script:held = $requests[0] -replace '\.started$', ''; return $true }
        return $false
    }
    return @{ Path = $script:held; Number = $state.Request }
}

$fixture = Join-Path ([IO.Path]::GetTempPath()) "fingvibe-network-ui-$([Guid]::NewGuid().ToString('N'))"
$previous = @{}
$script:process = $null
$script:root = $null
$lock = $null
$phase = $null
$succeeded = $false
$primaryFailure = $null
$hold = Join-Path $fixture "network-hold"
foreach ($key in @("FINGVIBE_UI_REVIEW", "FINGVIBE_UI_REVIEW_INVENTORY", "FINGVIBE_UI_REVIEW_SNAPSHOT",
    "FINGVIBE_UI_REVIEW_CURRENT_SNAPSHOT", "FINGVIBE_UI_REVIEW_DEVICE_TABLE", "FINGVIBE_UI_REVIEW_NETWORK",
    "FINGVIBE_UI_REVIEW_NETWORK_ACTIVITY_HOLD")) { $previous[$key] = [Environment]::GetEnvironmentVariable($key) }
try {
    $null = New-Item -ItemType Directory -Path $fixture
    $null = New-Item -ItemType Directory -Path $ScreenshotDirectory -Force
    $phase = Start-UiRegressionPhase -Name "network-activity/counts-filters-and-lifecycle"
    New-NetworkActivityFixture $fixture
    $env:FINGVIBE_UI_REVIEW = "1"
    $env:FINGVIBE_UI_REVIEW_INVENTORY = Join-Path $fixture "inventory.json"
    $env:FINGVIBE_UI_REVIEW_SNAPSHOT = Join-Path $fixture "snapshot.json"
    $env:FINGVIBE_UI_REVIEW_DEVICE_TABLE = Join-Path $fixture "table.json"
    $env:FINGVIBE_UI_REVIEW_CURRENT_SNAPSHOT = "0"
    $env:FINGVIBE_UI_REVIEW_NETWORK = "ui-review-network"
    $env:FINGVIBE_UI_REVIEW_NETWORK_ACTIVITY_HOLD = $hold
    Start-NetworkApp
    $null = Wait-NetworkActivity
    Assert-NetworkPeers
    Assert-NetworkCell NetworkActivityCell-Average-12 "*Available average*observed dates*"
    $null = Assert-ActivityGridGlyph (Show-NetworkActivity NetworkActivityCell-Average-12) "2"
    Assert-NetworkCell NetworkActivityCell-5-12 "*2 distinct devices; exact daily count*"
    Assert-NetworkCell NetworkActivityCell-5-13 "*0 distinct devices; exact daily count*"
    Assert-NetworkCell NetworkActivityCell-5-14 "*At least 1 devices*"
    Assert-NetworkGap NetworkActivityCell-5-15
    foreach ($state in @(@(12, "2"), @(13, "0"), @(14, "1"))) {
        $null = Assert-ActivityGridGlyph (Show-NetworkActivity "NetworkActivityCell-5-$($state[0])") $state[1]
    }
    Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-daily-evidence.png")
    Choose-NetworkActivity NetworkActivityRoom Office
    Choose-NetworkActivity NetworkActivityType Computer
    Choose-NetworkActivity NetworkActivityCategory Permanent
    Assert-NetworkCell NetworkActivityCell-5-12 "*1 distinct devices*"
    if ((Find-NetworkActivity NetworkActivityLegend).Current.Name -notmatch "to 1;|1 only") { throw "Filtered scale was not recalculated." }
    Choose-NetworkActivity NetworkActivityRoom Unassigned
    Assert-NetworkCell NetworkActivityCell-5-12 "*0 distinct devices*"
    if ((Find-NetworkActivity NetworkActivityLegend).Current.Name -notlike "*0 only*") { throw "Zero-only legend is misleading." }
    Choose-NetworkActivity NetworkActivityType "All types"
    Choose-NetworkActivity NetworkActivityCategory "All categories"
    Choose-NetworkActivity NetworkActivityRoom "All rooms"
    Choose-NetworkActivity NetworkActivityPeriod "Last 30 days"
    Assert-NetworkCell NetworkActivityCell-29-23 "*-24:00*"
    Choose-NetworkActivity NetworkActivityPeriod "30 days by weekday"
    Assert-NetworkCell NetworkActivityCell-2-9 "*Average 11 observed devices. Sum 33 / 3 observed dates*"
    $null = Assert-ActivityGridGlyph (Show-NetworkActivity NetworkActivityCell-2-9) "11"
    [Windows.Forms.SendKeys]::SendWait("{RIGHT}{LEFT}{ENTER}")
    Assert-NetworkCell NetworkActivityCell-2-9 "*3 / * applicable dates observed*"
    Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-weekdays.png")

    foreach ($action in @("filter", "period", "hours", "navigation")) {
        $request = Hold-NetworkActivity
        switch ($action) {
            filter { $null = Show-NetworkActivity NetworkActivityRoom; Set-UiReviewAppearanceChoice -Root $script:root -Picker NetworkActivityRoom -Choice Office }
            period { $null = Show-NetworkActivity NetworkActivityPeriod; Set-UiReviewAppearanceChoice -Root $script:root -Picker NetworkActivityPeriod -Choice "Last 7 days" }
            hours { (Show-NetworkActivity NetworkActivityHours).GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue(2) }
            navigation { (Find-NetworkActivity DevicesNavItem).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }
        }
        $null = Wait-UiRegressionState -Description "$action cancels obsolete Network activity" -Condition { Test-Path -LiteralPath "$($request.Path).cancelled" }
        Remove-Item -LiteralPath $hold
        if ($action -eq "navigation") {
            (Find-NetworkActivity NetworkNavItem).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
            $null = Wait-UiRegressionState -Description "Network Activity subtab available on return" -Condition { Find-NetworkActivity NetworkActivityNavItem }
            (Find-NetworkActivity NetworkActivityNavItem).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        }
        $null = Wait-NetworkActivity $request.Number
        Assert-NetworkPeers
    }
    $lock = [Microsoft.Data.Sqlite.SqliteConnection]::new("Data Source=$(Join-Path $fixture 'inventory.sqlite');Pooling=False")
    $lock.Open()
    $command = $lock.CreateCommand()
    $command.CommandText = "BEGIN EXCLUSIVE"
    $null = $command.ExecuteNonQuery()
    $before = (Get-UiRegressionSurfaceState -GetElement { Find-NetworkActivity NetworkActivityScroll } -Description Network).Request
    (Show-NetworkActivity NetworkActivityRefresh).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    $errorState = Wait-NetworkActivity $before Error
    Assert-NetworkPeers
    if ((Find-NetworkActivity NetworkActivityRefresh).Current.Name -ne "Retry" -or (Find-NetworkActivity NetworkActivityCell-0-0)) {
        throw "Query error must clear stale cells and offer Retry."
    }
    $command.CommandText = "ROLLBACK"; $null = $command.ExecuteNonQuery(); $command.Dispose(); $lock.Dispose(); $lock = $null
    (Show-NetworkActivity NetworkActivityRefresh).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    $null = Wait-NetworkActivity $errorState.Request
    $malformed = Invoke-InventoryMalformedTimestamp -Path (Join-Path $fixture 'inventory.sqlite') -Table scan_evidence -WhileMalformed {
        $before = (Get-UiRegressionSurfaceState -GetElement { Find-NetworkActivity NetworkActivityScroll } -Description Network).Request
        (Show-NetworkActivity NetworkActivityRefresh).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        $state = Wait-NetworkActivity $before Error
        Assert-NetworkPeers
        $loading = $script:root.FindFirst([Windows.Automation.TreeScope]::Descendants,
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, "Loading network activity"))
        if ((Find-NetworkActivity NetworkActivityRefresh).Current.Name -ne "Retry" -or
            (Find-NetworkActivity NetworkActivityCell-0-0) -or $loading) {
            throw "Malformed Network evidence must stop loading, clear stale cells and offer Retry."
        }
        $null = Show-NetworkActivity NetworkActivityError
        Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-malformed-evidence.png")
        return $state
    }
    (Show-NetworkActivity NetworkActivityRefresh).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    $null = Wait-NetworkActivity $malformed.Request
    Assert-NetworkPeers
    Assert-NetworkCell NetworkActivityCell-5-6 "*1 distinct devices*"
    foreach ($hours in @(3, 4, 1, 2)) {
        $before = (Get-UiRegressionSurfaceState -GetElement { Find-NetworkActivity NetworkActivityScroll } -Description Network).Request
        (Show-NetworkActivity NetworkActivityHours).GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue($hours)
        $null = Wait-NetworkActivity $before
        $label = Show-NetworkActivity NetworkActivityHoursLabel
        if ($label.Current.Name -cne "Hours per cell: $hours") {
            throw "Incorrect Network interval label: '$($label.Current.Name)'."
        }
        Assert-NetworkCell "NetworkActivityCell-5-$((24 / $hours) - 1)" "*-24:00*"
        Assert-NetworkGap "NetworkActivityCell-5-$((24 / $hours) - 1)"
        if ($hours -eq 4) {
            Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-four-hours.png")
        }
    }
    $before = (Get-UiRegressionSurfaceState -GetElement { Find-NetworkActivity NetworkActivityScroll } -Description Network).Request
    (Show-NetworkActivity NetworkActivityHours).GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue(1)
    $null = Wait-NetworkActivity $before
    foreach ($theme in @("Standard Light", "Standard Dark")) {
        $before = (Get-UiRegressionSurfaceState -GetElement { Find-NetworkActivity NetworkActivityScroll } -Description Network).Request
        $settings = $script:root.FindFirst([Windows.Automation.TreeScope]::Descendants,
            [Windows.Automation.AndCondition]::new(
                [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, "Settings"),
                [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,
                    [Windows.Automation.ControlType]::ListItem)))
        $settings.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Expand-UiReviewSettingsSection -Root $script:root -Section AppearanceSection
        $null = Wait-UiRegressionState -Description "Settings appearance" -Condition {
            $picker = Find-NetworkActivity ModePicker
            $picker -and -not $picker.Current.IsOffscreen
        }
        Set-UiReviewTheme -Root $script:root -Theme $theme
        (Find-NetworkActivity NetworkNavItem).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        (Find-NetworkActivity NetworkActivityNavItem).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $null = Wait-NetworkActivity $before
        Assert-NetworkCell NetworkActivityCell-5-12 "*1 distinct devices*"
        $null = Assert-ActivityGridGlyph (Show-NetworkActivity NetworkActivityCell-5-12) "1"
        Assert-NetworkGap NetworkActivityCell-5-15
        Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-$($theme.Replace(' ', '-')).png")
    }
    $bounds = Get-UiReviewWindowBounds $script:process.MainWindowHandle
    $null = [UiReviewNativeWindow]::SetWindowPos($script:process.MainWindowHandle, [IntPtr]::Zero,
        $bounds.Left, $bounds.Top, 640, $bounds.Height, 0x0044)
    Start-Sleep -Milliseconds 300
    foreach ($id in @("NetworkActivityPeriod", "NetworkActivityRoom", "NetworkActivityType", "NetworkActivityCategory", "NetworkActivityHours")) {
        $null = Show-NetworkActivity $id
    }
    Assert-NetworkCell NetworkActivityCell-5-23 "*-24:00*"
    if (-not (Find-NetworkActivity NetworkActivityScroll).GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern).Current.HorizontallyScrollable) {
        throw "Narrow Network activity must retain horizontally reachable cells."
    }
    Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-narrow.png")
    $normalGlyphHeight = (Assert-ActivityGridGlyph (Show-NetworkActivity NetworkActivityCell-5-12) "1").Current.BoundingRectangle.Height
    Invoke-ActivityGridHighContrast -Check {
        $null = Assert-ActivityGridGlyph (Show-NetworkActivity NetworkActivityCell-5-12) "1"
        $null = Assert-ActivityGridGlyph (Show-NetworkActivity NetworkActivityCell-5-13) "0"
        Assert-NetworkGap NetworkActivityCell-5-15
        Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-high-contrast.png")
        Choose-NetworkActivity NetworkActivityPeriod "30 days by weekday"
        $null = Assert-ActivityGridGlyph (Show-NetworkActivity NetworkActivityCell-2-9) "1"
        Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-high-contrast-weekdays.png")
        Choose-NetworkActivity NetworkActivityPeriod "Last 7 days"
    }
    $request = Hold-NetworkActivity
    Stop-UiRegressionApp -Process $script:process
    if (-not (Test-Path -LiteralPath "$($request.Path).cancelled")) { throw "Closing failed to cancel Network activity." }
    Remove-Item -LiteralPath $hold
    Invoke-ActivityGridLargeText -AppPath $AppPath -Start {
        Start-NetworkApp
        $null = Wait-NetworkActivity
    } -Stop { Stop-UiRegressionApp -Process $script:process } -Check {
        Choose-NetworkActivity NetworkActivityPeriod "30 days by weekday"
        $largeGlyph = Assert-ActivityGridGlyph (Show-NetworkActivity NetworkActivityCell-2-9) "11"
        if ($largeGlyph.Current.BoundingRectangle.Height -le $normalGlyphHeight * 1.5) {
            throw "Network activity text did not actually enlarge with Windows text scale."
        }
        Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-large-text-weekdays.png")
    }
    $range = Join-Path $fixture "range"
    $null = New-Item -ItemType Directory -Path $range
    New-NetworkActivityFixture $range -CountRange
    $env:FINGVIBE_UI_REVIEW_INVENTORY = Join-Path $range "inventory.json"
    $env:FINGVIBE_UI_REVIEW_SNAPSHOT = Join-Path $range "snapshot.json"
    Start-NetworkApp
    $null = Wait-NetworkActivity
    Assert-NetworkGreenRange
    $legend = (Show-NetworkActivity NetworkActivityLegend).Current.Name
    if ($legend -notlike "*24 to 30*" -or $legend -like "*7.5*") { throw "Observed-range legend is incorrect: $legend" }
    Assert-NetworkCell NetworkActivityCell-5-14 "*At least 30 devices*"
    Assert-NetworkCell NetworkActivityCell-Average-14 "*Average at least 30 observed devices*sum 30 / 1 observed dates*"
    Assert-NetworkGap NetworkActivityCell-5-15
    $futureHour = [DateTime]::Now.Hour + 1
    if ($futureHour -lt 24) {
        Assert-NetworkCell "NetworkActivityCell-6-$futureHour" "*Future interval - has not occurred yet*"
        $null = Assert-ActivityGridGlyph (Show-NetworkActivity "NetworkActivityCell-6-$futureHour") ([string][char]0x00b7)
    }
    Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-observed-24-30.png")
    Choose-NetworkActivity NetworkActivityPeriod "30 days by weekday"
    $weekdayIndex = (([int][DateTime]::Today.AddDays(-1).DayOfWeek + 6) % 7)
    Assert-NetworkCell "NetworkActivityCell-$weekdayIndex-14" "*Average at least 30 observed devices*Sum 30 / 1 observed dates*1 partial dates included*"
    $null = Assert-ActivityGridGlyph (Show-NetworkActivity "NetworkActivityCell-$weekdayIndex-14") "30"
    Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-partial-weekday.png")
    Stop-UiRegressionApp -Process $script:process
    $empty = Join-Path $fixture "empty"
    $null = New-Item -ItemType Directory -Path $empty
    New-NetworkActivityFixture $empty -Empty
    $env:FINGVIBE_UI_REVIEW_INVENTORY = Join-Path $empty "inventory.json"
    $env:FINGVIBE_UI_REVIEW_SNAPSHOT = Join-Path $empty "snapshot.json"
    Start-NetworkApp
    $null = Wait-NetworkActivity -State Empty
    Assert-NetworkPeers
    if ((Find-NetworkActivity NetworkActivityStatus).Current.Name -notlike "*No completed scan history*") { throw "Empty history was not disclosed." }
    Assert-NetworkGap NetworkActivityCell-5-12
    Stop-UiRegressionApp -Process $script:process
    $succeeded = $true
}
catch {
    $primaryFailure = $_
    Write-Host $_
    Write-Host $_.ScriptStackTrace
    if ($script:process -and -not $script:process.HasExited) {
        Write-Host "Network activity state: $((Find-NetworkActivity NetworkActivityScroll).Current.ItemStatus)"
        try { Save-UiRegressionScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "network-activity-failure.png") }
        catch { Write-Warning "Failure screenshot unavailable: $_" }
    }
    throw
}
finally {
    if ($lock) { $lock.Dispose() }
    if ($script:process -and -not $script:process.HasExited) {
        try { Stop-UiRegressionApp -Process $script:process }
        catch { if ($primaryFailure) { Write-Warning "Cleanup also failed: $_" } else { throw } }
    }
    if ($phase) { Complete-UiRegressionPhase -Phase $phase -Directory $ScreenshotDirectory -Succeeded $succeeded }
    foreach ($key in $previous.Keys) { [Environment]::SetEnvironmentVariable($key, $previous[$key]) }
    if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture -Recurse -Force }
}
