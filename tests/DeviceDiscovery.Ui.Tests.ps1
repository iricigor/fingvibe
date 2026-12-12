param(
    [Parameter(Mandatory)][string] $AppPath,
    [Parameter(Mandatory)][string] $ScreenshotDirectory
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\.github\scripts\UiReviewScreenshot.ps1")
. (Join-Path $PSScriptRoot "..\.github\scripts\UiReviewAppearance.ps1")
. (Join-Path $PSScriptRoot "UiRegression\Helpers.ps1")
. (Join-Path $PSScriptRoot "Inventory.Sqlite.Helpers.ps1")

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class DiscoveryReviewAppearance
{
    [StructLayout(LayoutKind.Sequential)]
    private struct HIGHCONTRAST { public uint Size; public uint Flags; public IntPtr Scheme; }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, ref HIGHCONTRAST value, uint flags);
    public static uint GetFlags()
    {
        var value = new HIGHCONTRAST { Size = (uint)Marshal.SizeOf<HIGHCONTRAST>() };
        if (!SystemParametersInfo(0x0042, value.Size, ref value, 0))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return value.Flags;
    }
    public static void SetFlags(uint flags)
    {
        var value = new HIGHCONTRAST { Size = (uint)Marshal.SizeOf<HIGHCONTRAST>(), Flags = flags };
        if (!SystemParametersInfo(0x0043, value.Size, ref value, 2))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
}
"@

function Find-DiscoveryControl([string] $Id, [switch] $Optional) {
    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
    $call = Start-UiRegressionCall lookup
    try {
        $element = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if (-not $element -and (Show-UiRegressionDeviceTabFor $script:root $Id)) {
            $element = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        }
    }
    finally { Complete-UiRegressionCall $call }
    if (-not $element -and -not $Optional) { throw "Missing discovery control '$Id'." }
    return $element
}

function Wait-DiscoveryState([scriptblock] $Predicate, [string] $Description) {
    $call = Start-UiRegressionCall wait
    try {
        $deadline = [DateTime]::UtcNow.AddSeconds(30)
        do {
            if (& $Predicate) { return }
            Start-Sleep -Milliseconds 100
        } while ([DateTime]::UtcNow -lt $deadline)
        throw "Timed out waiting for $Description."
    }
    finally { Complete-UiRegressionCall $call }
}

function Start-DiscoveryApp([string] $Activation = "") {
    $call = Start-UiRegressionCall launch
    try {
        $start = @{ FilePath = $AppPath; PassThru = $true }
        if ($Activation) { $start.ArgumentList = "--review-discovery=$Activation" }
        $script:process = Start-Process @start
        Wait-DiscoveryState {
            $script:process.Refresh()
            if ($script:process.HasExited) { throw "Discovery app exited: $($script:process.ExitCode)." }
            $script:process.MainWindowHandle -ne [IntPtr]::Zero
        } "discovery window"
        Initialize-UiReviewWindow $script:process.MainWindowHandle
        $script:root = [System.Windows.Automation.AutomationElement]::FromHandle($script:process.MainWindowHandle)
        Wait-DiscoveryState { Find-DiscoveryControl DevicesNavItem -Optional } "device navigation"
        if (-not $Activation) {
            (Find-DiscoveryControl DevicesNavItem).GetCurrentPattern(
                [System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        }
        if (-not $Activation) {
            Wait-DiscoveryState {
                $scan = Find-DiscoveryControl ScanButton -Optional
                $scan -and $scan.Current.IsEnabled
            } "ready scan"
            Assert-NoDiscovery
        }
    }
    finally { Complete-UiRegressionCall $call }
}

function Stop-DiscoveryApp {
    $call = Start-UiRegressionCall close
    try {
        $null = $script:process.CloseMainWindow()
        if (-not $script:process.WaitForExit(5000)) { throw "Discovery app did not close normally." }
    }
    finally { Complete-UiRegressionCall $call }
}

function Invoke-DevicePickerAction([string] $Id) {
    $element = Find-DiscoveryControl $Id
    if ($element.Current.IsOffscreen) {
        $element.SetFocus()
        if ($Id -match '^(DeviceType|DeviceIcon)(Use|Cancel)$') {
            Wait-DiscoveryState { -not (Find-DiscoveryControl $Id).Current.IsOffscreen } "visible picker footer"
        } else {
            $viewport = if ($Id -match '^(DeviceType|DeviceIcon)Automatic$') { "$($Matches[1])Viewport" }
                else { "DeviceDetailsScroll" }
            $null = Show-UiRegressionScrollTargets -Description "reachable $Id" `
                -GetViewport { Find-DiscoveryControl $viewport } -GetWindow { $script:root } `
                -GetTargets { Find-DiscoveryControl $Id }
        }
    }
    (Find-DiscoveryControl $Id).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Open-DevicePickerEditor {
    $null = Show-UiRegressionScrollTargets -Description "identification editor" `
        -GetViewport { Find-DiscoveryControl DeviceDetailsScroll } -GetWindow { $script:root } `
        -GetTargets { Find-DiscoveryControl DeviceClassificationEditButton }
    Invoke-DevicePickerAction DeviceClassificationEditButton
    Wait-DiscoveryState {
        $picker = Find-DiscoveryControl DeviceTypePicker
        $picker.Current.HasKeyboardFocus -and -not $picker.Current.IsOffscreen
    } "focused type picker"
}

function Set-DevicePickerChoice([string] $Field, [string] $Search, [string] $Option) {
    Invoke-DevicePickerAction "${Field}Picker"
    Wait-DiscoveryState {
        $input = Find-DiscoveryControl "${Field}Search" -Optional
        $input -and -not $input.Current.IsOffscreen
    } "$Field search"
    (Find-DiscoveryControl "${Field}Search").GetCurrentPattern(
        [System.Windows.Automation.ValuePattern]::Pattern).SetValue($Search)
    Wait-DiscoveryState {
        try {
            $status = Find-DiscoveryControl "${Field}Status" -Optional
            $tile = Find-DiscoveryControl "${Field}Option-$Option" -Optional
            if (-not $status -or $status.Current.Name -notlike "1 choice.*" -or -not $tile) { return $false }
            $tile.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            $tile.SetFocus()
            return $true
        }
        catch {
            if ($_.Exception.GetBaseException() -isnot [System.Windows.Automation.ElementNotAvailableException]) { throw }
            return $false
        }
    } "$Field focused filtered option $Option"
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    Wait-DiscoveryState { (Find-DiscoveryControl "${Field}Use").Current.HasKeyboardFocus } "$Field confirmation"
    Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "$Field-choice.png")
    Invoke-DevicePickerAction "${Field}Use"
}

function Test-DeviceClassificationPickers {
    Open-DevicePickerEditor
    Set-DevicePickerChoice DeviceType "Smart plug" SmartPlug
    Set-DevicePickerChoice DeviceIcon "Bolt" "fa-solid:bolt"
    Set-DevicePickerChoice DeviceType "Laptop" Laptop
    if ((Find-DiscoveryControl DeviceIconPicker).Current.HelpText -notlike "Selected: Bolt.*") {
        throw "Changing type discarded the independent icon."
    }
    Invoke-DevicePickerAction DeviceTypePicker
    (Find-DiscoveryControl DeviceTypeSearch).GetCurrentPattern(
        [System.Windows.Automation.ValuePattern]::Pattern).SetValue("no-such-device-type-760")
    Wait-DiscoveryState { (Find-DiscoveryControl DeviceTypeStatus).Current.Name -like "No matches*" } "empty picker"
    Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "device-type-no-matches.png")
    Invoke-DevicePickerAction DeviceTypeCancel
    if ((Find-DiscoveryControl DeviceTypePicker).Current.HelpText -notlike "Selected: Laptop.*") { throw "Picker Cancel lost the draft type." }
    Invoke-DevicePickerAction DeviceClassificationCancelButton
    Open-DevicePickerEditor
    if ((Find-DiscoveryControl DeviceTypePicker).Current.HelpText -like "Selected: Laptop.*" -or
        (Find-DiscoveryControl DeviceIconPicker).Current.HelpText -like "Selected: Bolt.*") {
        throw "Outer Cancel persisted identification drafts."
    }
    Set-DevicePickerChoice DeviceType "Smart plug" SmartPlug
    Set-DevicePickerChoice DeviceIcon "Bolt" "fa-solid:bolt"
    Invoke-DevicePickerAction DeviceClassificationSaveButton
    Wait-DiscoveryState { (Find-DiscoveryControl DeviceClassificationEditButton).Current.IsEnabled } "saved picker choices"
    Open-DevicePickerEditor
    if ((Find-DiscoveryControl DeviceTypePicker).Current.HelpText -notlike "Selected: Smart plug.*" -or
        (Find-DiscoveryControl DeviceIconPicker).Current.HelpText -notlike "Selected: Bolt.*") {
        throw "Saved type/icon did not reopen."
    }
    Invoke-DevicePickerAction DeviceIconPicker
    (Find-DiscoveryControl DeviceIconAutomatic).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Invoke-DevicePickerAction DeviceIconUse
    Set-DevicePickerChoice DeviceType "Laptop" Laptop
    if ((Find-DiscoveryControl DeviceIconPicker).Current.HelpText -notlike "Selected: Follow device type.*") {
        throw "Clearing artwork did not restore follow-type behavior."
    }
    Invoke-DevicePickerAction DeviceClassificationCancelButton
}

function Assert-NoDiscovery {
    $popup = Find-DiscoveryControl DiscoveryPopup -Optional
    if ($popup -and -not $popup.Current.IsOffscreen) { throw "Unexpected discovery popup." }
}

function Get-DiscoveryOnlineCount {
    $text = (Find-DiscoveryControl OnlineChip).Current.Name
    if ($text -notmatch '^([\d,]+) Online$') { throw "Invalid Online summary '$text'." }
    return [int]($Matches[1] -replace ',', '')
}

function Set-DiscoveryResults([string[]] $Macs, [hashtable] $Names = @{}, [hashtable] $Evidence = @{}) {
    $results = @($Macs | ForEach-Object {
        @{ address = "127.0.0.1"; status = 0; roundtripTimeMilliseconds = 1; probeDuration = "00:00:00.001"
           deviceName = $Names[$_]; macAddress = $_; vendorName = $(if ($_ -like "D0C907*") { "Private" } else { "Example" })
           openPorts = @()
           reportedValues = $(if ($Evidence.ContainsKey($_)) { $Evidence[$_] } else { @() }) }
    })
    @{ version = 3; subnet = "127.0.0.1/32"; completedAt = "2026-11-01T12:01:00+00:00"; results = $results } |
        ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $fixture -Encoding UTF8
}

function Invoke-DiscoveryScan {
    $call = Start-UiRegressionCall scan
    try {
        $backCondition = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, "Back to devices")
        $back = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $backCondition)
        if ($back -and -not $back.Current.IsOffscreen) {
            $back.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        }
        (Find-DiscoveryControl ScanButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Wait-DiscoveryState {
            $scan = Find-DiscoveryControl ScanButton -Optional
            $scan -and -not $scan.Current.IsOffscreen -and $scan.Current.IsEnabled
        } "completed scan"
        Start-Sleep -Milliseconds 300
    }
    finally { Complete-UiRegressionCall $call }
}

function Assert-DiscoveryEntries([string[]] $Macs, [string] $Capture) {
    Wait-DiscoveryState { Find-DiscoveryControl DiscoveryPopup -Optional } "discovery popup"
    $count = if ($Macs.Count -eq 1) { "1 new device" } else { "$($Macs.Count) new devices" }
    if ((Find-DiscoveryControl DiscoveryPopup).Current.Name -ne $count) { throw "Incorrect discovery count '$count'." }
    $buttons = $script:root.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition) |
        Where-Object { $_.Current.AutomationId -like "Discovery-*" }
    if (@($buttons).Count -ne $Macs.Count) { throw "Expected $($Macs.Count) entries; got $(@($buttons).Count)." }
    foreach ($mac in $Macs) {
        $link = Find-DiscoveryControl "Discovery-$mac"
        $formatted = ($mac -split '(.{2})' | Where-Object { $_ }) -join "-"
        if ($link.Current.Name -notlike "Open details for *$formatted*" -or $link.Current.IsOffscreen) {
            throw "Incorrect or hidden discovery link for $mac."
        }
        $bounds = $link.Current.BoundingRectangle
        $window = $script:root.Current.BoundingRectangle
        if ($bounds.Left -lt $window.Left -or $bounds.Right -gt $window.Right -or $bounds.Bottom -gt $window.Bottom) {
            throw "Discovery link is clipped."
        }
    }
    Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "$Capture.png")
}

$previous = @{}
foreach ($key in @("FINGVIBE_UI_REVIEW", "FINGVIBE_UI_REVIEW_INVENTORY", "FINGVIBE_UI_REVIEW_SNAPSHOT",
    "FINGVIBE_UI_REVIEW_CURRENT_SNAPSHOT", "FINGVIBE_UI_REVIEW_SCAN_RESULTS", "FINGVIBE_UI_REVIEW_NETWORK",
    "FINGVIBE_UI_REVIEW_SCAN_HOLD", "FINGVIBE_UI_REVIEW_PERIODIC_SCAN", "FINGVIBE_UI_REVIEW_PERIODIC_SCAN_TIME_SCALE",
    "FINGVIBE_UI_REVIEW_NETWORK_MONITOR", "FINGVIBE_UI_REVIEW_NETWORK_MONITOR_TIME_SCALE",
    "FINGVIBE_UI_REVIEW_CHECKPOINT_HOLD", "FINGVIBE_UI_REVIEW_DEVICE_TABLE")) {
    $previous[$key] = [Environment]::GetEnvironmentVariable($key)
}
$directory = Join-Path ([System.IO.Path]::GetTempPath()) "fingvibe-discovery-ui-$([Guid]::NewGuid().ToString('N'))"
$inventory = Join-Path $directory "inventory.json"
$database = [System.IO.Path]::ChangeExtension($inventory, ".sqlite")
$fixture = Join-Path $directory "results.json"
$snapshot = Join-Path $directory "snapshot.json"
$hold = Join-Path $directory "scan.hold"
$checkpointHold = Join-Path $directory "checkpoint.hold"
$periodicScan = Join-Path $directory "periodic-scan.json"
$script:process = $null
$lock = $null
$phase = $null
$failed = $false
$highContrastFlags = $null
try {
    $null = New-Item -ItemType Directory -Path $directory
    $null = New-Item -ItemType Directory -Path $ScreenshotDirectory -Force
    $phase = Step-UiRegressionPhase $phase "discovery/target-links" $ScreenshotDirectory
    $env:FINGVIBE_UI_REVIEW = "1"
    $env:FINGVIBE_UI_REVIEW_INVENTORY = $inventory
    $env:FINGVIBE_UI_REVIEW_SNAPSHOT = $snapshot
    $env:FINGVIBE_UI_REVIEW_CURRENT_SNAPSHOT = "0"
    $env:FINGVIBE_UI_REVIEW_SCAN_RESULTS = $fixture
    $env:FINGVIBE_UI_REVIEW_SCAN_HOLD = $hold
    $env:FINGVIBE_UI_REVIEW_NETWORK = "ui-review-network"
    $env:FINGVIBE_UI_REVIEW_CHECKPOINT_HOLD = $null
    $env:FINGVIBE_UI_REVIEW_DEVICE_TABLE = $null
    $env:FINGVIBE_UI_REVIEW_NETWORK_MONITOR = $null
    $env:FINGVIBE_UI_REVIEW_NETWORK_MONITOR_TIME_SCALE = $null
    $observation = @{
        networkId = "ui-review-network"; subnet = "127.0.0.1/32"; address = "127.0.0.1"; hostname = $null
        vendor = "Example"; ports = @(); latency = 1; probeDuration = "00:00:00.001"
        classification = @{ type = 0; operatingSystem = 0; typeEvidence = "Fixture"; operatingSystemEvidence = "Fixture" }
        firstSeen = "2026-11-01T12:00:00+00:00"; lastSeen = "2026-11-01T12:00:00+00:00"
        lastChecked = "2026-11-01T12:00:00+00:00"; present = $true
    }
    $legacy = @{ version = 3; data = @{
        revision = [Guid]::NewGuid().ToString()
        devices = @{
            "020000000001" = @{ mac = "020000000001"; imported = @{}; observations = @($observation) }
            "001122334466" = @{ mac = "001122334466"; imported = @{ name = "Imported discovery" }; observations = @() }
        }
        names = @{}; classifications = @{}; peopleRooms = @{ people = @(); rooms = @(); assignments = @{} }
        virtualDevices = @()
    }} | ConvertTo-Json -Depth 15
    foreach ($target in @("001122334466", "D0C907000001")) {
        Set-Content -LiteralPath $inventory -Value $legacy -Encoding UTF8
        if (Test-Path -LiteralPath $database) { Remove-Item -LiteralPath $database }
        if (Test-Path -LiteralPath $snapshot) { Remove-Item -LiteralPath $snapshot }
        Start-DiscoveryApp
        Set-DiscoveryResults @("020000000001")
        Invoke-DiscoveryScan
        Assert-NoDiscovery
        Set-DiscoveryResults @("020000000001", "001122334466", "D0C907000001") -Evidence @{
            "001122334466" = @(
                @{ kind = 0; value = "Synthetic SSDP name" },
                @{ kind = 4; value = "synthetic-device-id" }
            )
        }
        Invoke-DiscoveryScan
        Assert-DiscoveryEntries @("001122334466", "D0C907000001") "discovery-$target"
        (Find-DiscoveryControl "Discovery-$target").GetCurrentPattern(
            [System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Wait-DiscoveryState {
            $details = Find-DiscoveryControl DeviceDetailsScroll -Optional
            $details -and -not $details.Current.IsOffscreen
        } "linked details"
        $expectedName = if ($target -eq "001122334466") { "Imported discovery" } else { "Private D0-C9-07" }
        $nameCondition = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, $expectedName)
        # The device name lives in the shared Device Details header above the tabbed scroll area.
        if (-not $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $nameCondition)) {
            throw "Discovery did not open details for $expectedName."
        }
        $null = Show-UiRegressionScrollTargets -Description "identification evidence header" `
            -GetViewport { Find-DiscoveryControl DeviceDetailsScroll } -GetWindow { $script:root } `
            -GetTargets { Find-DiscoveryControl DeviceIdentificationEvidence }
        (Find-DiscoveryControl DeviceIdentificationEvidence).GetCurrentPattern(
            [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        $null = Show-UiRegressionScrollTargets -Description "saved reported device evidence" `
            -GetViewport { Find-DiscoveryControl DeviceDetailsScroll } -GetWindow { $script:root } `
            -GetTargets { Find-DiscoveryControl DeviceReportedValuesText -Optional }
        $evidenceText = (Find-DiscoveryControl DeviceReportedValuesText).Current.Name
        if ($target -eq "001122334466") {
            if ($evidenceText -notlike '*SSDP friendly name: Synthetic SSDP name*' -or
                $evidenceText -notlike '*UPnP device UUID: synthetic-device-id*' -or
                $evidenceText -notlike '*Last received:*') {
                throw "Device Details did not retain the protocol-labelled names/IDs and received time: $evidenceText"
            }
        } elseif ($evidenceText -ne "No reported names or device IDs saved for 127.0.0.1.") {
            throw "Evidence from another device leaked into the empty selected observation: $evidenceText"
        }
        Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "reported-evidence-$target.png")
        (Find-DiscoveryControl DeviceIdentificationEvidence).GetCurrentPattern(
            [System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
        if ($target -eq "001122334466") { Test-DeviceClassificationPickers }
        Invoke-DiscoveryScan
        Assert-NoDiscovery
        Stop-DiscoveryApp
    }
    $phase = Step-UiRegressionPhase $phase "discovery/cancel-failure-save" $ScreenshotDirectory
    Start-DiscoveryApp
    Set-DiscoveryResults @()
    Invoke-DiscoveryScan
    Assert-NoDiscovery
    Set-DiscoveryResults @("020000000001", "001122334466", "D0C907000002")
    Invoke-DiscoveryScan
    Assert-NoDiscovery
    $before = Get-InventoryFingerprint $database
    (Find-DiscoveryControl OnlineChip).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Wait-DiscoveryState {
        (Find-DiscoveryControl InventoryStatusFilter).Current.Name -eq "Status: Online"
    } "Online filter before refresh"
    $retainedOnline = Get-DiscoveryOnlineCount
    $retainedRows = (Find-DiscoveryControl ResultCountText).Current.Name
    Set-DiscoveryResults @("001122334477")
    Set-Content -LiteralPath $hold -Value "cancelled scan"
    (Find-DiscoveryControl ScanButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait-DiscoveryState { (Find-DiscoveryControl CancelButton).Current.IsEnabled } "cancellable scan"
    if ((Get-DiscoveryOnlineCount) -ne $retainedOnline) { throw "Starting a scan reset retained Online membership." }
    if ((Find-DiscoveryControl ResultCountText).Current.Name -ne $retainedRows) { throw "Scan start emptied the Online-filtered list." }
    (Find-DiscoveryControl CancelButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait-DiscoveryState { (Find-DiscoveryControl ScanButton).Current.IsEnabled } "cancelled scan"
    Assert-NoDiscovery
    if ((Get-DiscoveryOnlineCount) -ne $retainedOnline) { throw "Cancellation reset retained Online membership." }
    if ((Find-DiscoveryControl ResultCountText).Current.Name -ne $retainedRows) { throw "Cancellation changed the retained Online-filtered list." }
    if ((Get-InventoryFingerprint $database) -cne $before) { throw "Cancellation persisted discovery evidence." }
    Remove-Item -LiteralPath $hold
    Set-Content -LiteralPath $fixture -Value "invalid scan fixture"
    Invoke-DiscoveryScan
    Assert-NoDiscovery
    if ((Find-DiscoveryControl ScanStatusText).Current.Name -notlike "*Unable to scan*") { throw "Scan failure was hidden." }
    if ((Get-DiscoveryOnlineCount) -ne $retainedOnline) { throw "Failure reset retained Online membership." }
    if ((Find-DiscoveryControl ResultCountText).Current.Name -ne $retainedRows) { throw "Failure changed the retained Online-filtered list." }
    if ((Get-InventoryFingerprint $database) -cne $before) { throw "Failed scan persisted discovery evidence." }
    Set-DiscoveryResults @("001122334477")
    $lock = [System.IO.FileStream]::new("$inventory.lock", [System.IO.FileMode]::Open,
        [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
    Invoke-DiscoveryScan
    Assert-NoDiscovery
    if ((Find-DiscoveryControl ScanStatusText).Current.Name -notlike "*Scan checkpoint could not be saved*") {
        throw "Discovery persistence failure was hidden."
    }
    if ((Get-InventoryFingerprint $database) -cne $before) { throw "Failed save changed durable newness." }
    Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "discovery-save-failure.png")
    $lock.Dispose()
    $lock = $null
    Invoke-DiscoveryScan
    Assert-DiscoveryEntries @("001122334477") "discovery-save-retry"
    (Find-DiscoveryControl CloseDiscoveryPopup).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Stop-DiscoveryApp
    $phase = Step-UiRegressionPhase $phase "discovery/network-scope" $ScreenshotDirectory
    $env:FINGVIBE_UI_REVIEW_NETWORK = "unavailable"
    Start-DiscoveryApp
    Set-DiscoveryResults @("001122334488")
    Invoke-DiscoveryScan
    Assert-NoDiscovery
    if ((Find-DiscoveryControl ScanStatusText).Current.Name -notlike "*alerts and baseline establishment are disabled*") {
        throw "Unknown-network discovery limitation was hidden."
    }
    Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "discovery-unknown-network.png")
    Stop-DiscoveryApp
    $env:FINGVIBE_UI_REVIEW_NETWORK = "network-b"
    Start-DiscoveryApp
    $otherNetworkOnline = Get-DiscoveryOnlineCount
    Set-DiscoveryResults @()
    Invoke-DiscoveryScan
    Assert-NoDiscovery
    if ((Get-DiscoveryOnlineCount) -ne $otherNetworkOnline) { throw "A different-network scan changed prior statuses." }
    Stop-DiscoveryApp
    Start-DiscoveryApp
    Set-DiscoveryResults @("001122334466")
    Invoke-DiscoveryScan
    Assert-DiscoveryEntries @("001122334466") "discovery-other-network"
    (Find-DiscoveryControl CloseDiscoveryPopup).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Stop-DiscoveryApp
    Start-DiscoveryApp
    Invoke-DiscoveryScan
    Assert-NoDiscovery
    Stop-DiscoveryApp
    $phase = Step-UiRegressionPhase $phase "discovery/checkpoint" $ScreenshotDirectory
    # The quick-phase checkpoint restores browsing and Scan LAN while background checks continue; discoveries
    # wait until completion.
    $env:FINGVIBE_UI_REVIEW_CHECKPOINT_HOLD = $checkpointHold
    Set-Content -LiteralPath $checkpointHold -Value "pending retries"
    Set-DiscoveryResults @("0011223344AA")
    Start-DiscoveryApp
    $previousOnline = Get-DiscoveryOnlineCount
    (Find-DiscoveryControl ScanButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait-DiscoveryState {
        $progress = Find-DiscoveryControl ScanProgressText -Optional
        $progress -and $progress.Current.Name -like "*Initial results shown*Checking in background*"
    } "checkpointed initial results"
    $pendingOnline = Get-DiscoveryOnlineCount
    if ($pendingOnline -ne $previousOnline + 1) {
        throw "A checkpoint must promote its new responder without downgrading unresolved previous devices."
    }
    $pendingScanButton = Find-DiscoveryControl ScanButton -Optional
    $pendingCancel = Find-DiscoveryControl CancelButton -Optional
    if (-not $pendingScanButton -or -not $pendingScanButton.Current.IsEnabled -or
        ($pendingCancel -and $pendingCancel.Current.IsEnabled)) { throw "Background checks must restore Scan LAN without a cancel action." }
    Assert-NoDiscovery
    $checkpoint = Get-Content -LiteralPath $snapshot -Raw | ConvertFrom-Json
    if ($checkpoint.state -ne 1) { throw "Initial checkpoint was not durably marked Pending." }
    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
    Wait-DiscoveryState {
        (Find-DiscoveryControl ResultsList).FindAll([System.Windows.Automation.TreeScope]::Children, $condition).Count -gt 0
    } "realized initial result rows"
    $row = (Find-DiscoveryControl ResultsList).FindAll([System.Windows.Automation.TreeScope]::Children, $condition)[0]
    $row.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $row.SetFocus()
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    Wait-DiscoveryState {
        $details = Find-DiscoveryControl DeviceDetailsScroll -Optional
        $details -and -not $details.Current.IsOffscreen
    } "browsable initial results"
    Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "scan-initial-checkpoint.png")
    # Closing during the pending phase drains its incomplete checkpoint before the process exits.
    Stop-DiscoveryApp
    $checkpoint = Get-Content -LiteralPath $snapshot -Raw | ConvertFrom-Json
    if ($checkpoint.state -ne 2) { throw "Normal close did not retain an Incomplete checkpoint." }
    Start-DiscoveryApp
    if ((Find-DiscoveryControl ScanNetworkMenuButton).Current.HelpText -notlike "*Incomplete scan*") {
        throw "Restart misrepresented an interrupted checkpoint as complete."
    }
    if (-not (Find-DiscoveryControl ScanButton).Current.IsEnabled) { throw "Restart resumed an old retry timer." }
    if ((Get-DiscoveryOnlineCount) -ne $pendingOnline) { throw "Interrupted restart erased unresolved Online statuses." }
    Assert-NoDiscovery
    # A later final checkpoint updates the same scan without stealing focus from browsing.
    (Find-DiscoveryControl ScanButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait-DiscoveryState {
        $progress = Find-DiscoveryControl ScanProgressText -Optional
        $progress -and $progress.Current.Name -like "*Initial results shown*Checking in background*"
    } "second initial checkpoint"
    Wait-DiscoveryState {
        (Find-DiscoveryControl ResultsList).FindAll([System.Windows.Automation.TreeScope]::Children, $condition).Count -gt 0
    } "realized second result rows"
    $row = (Find-DiscoveryControl ResultsList).FindAll([System.Windows.Automation.TreeScope]::Children, $condition)[0]
    $row.SetFocus()
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    Wait-DiscoveryState {
        $details = Find-DiscoveryControl DeviceDetailsScroll -Optional
        $details -and -not $details.Current.IsOffscreen
    } "details during background confirmation"
    (Find-DiscoveryControl DeviceRenameButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $nameInput = Find-DiscoveryControl DeviceNameInput
    $nameInput.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue("Keep this draft")
    $nameInput.SetFocus()
    $id = (Get-Content -LiteralPath $snapshot -Raw | ConvertFrom-Json).scanId
    Remove-Item -LiteralPath $checkpointHold
    Wait-DiscoveryState {
        $saved = Get-Content -LiteralPath $snapshot -Raw | ConvertFrom-Json
        $cancel = Find-DiscoveryControl CancelButton -Optional
        $saved.state -eq 0 -and (-not $cancel -or -not $cancel.Current.IsEnabled)
    } "final checkpoint"
    if (-not $nameInput.Current.HasKeyboardFocus -or $nameInput.Current.IsOffscreen -or
        $nameInput.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -ne "Keep this draft") {
        throw "Final checkpoint stole focus or discarded an in-progress device-name edit."
    }
    $checkpoint = Get-Content -LiteralPath $snapshot -Raw | ConvertFrom-Json
    if ($checkpoint.state -ne 0 -or $checkpoint.scanId -ne $id) { throw "Finalization did not complete the same logical scan." }
    (Find-DiscoveryControl DevicesNavItem).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    if ((Get-DiscoveryOnlineCount) -ne $pendingOnline - 1) { throw "Only full same-network completion may downgrade the unresolved device." }
    Assert-NoDiscovery
    Stop-DiscoveryApp
    $env:FINGVIBE_UI_REVIEW_CHECKPOINT_HOLD = $null
    $phase = Step-UiRegressionPhase $phase "discovery/minimized-scheduled" $ScreenshotDirectory
    # Scheduled scans keep running while minimized and defer discoveries until the window is restored.
    Set-Content -LiteralPath $periodicScan -Value '{"isEnabled":true,"intervalMinutes":15}' -Encoding ASCII
    $env:FINGVIBE_UI_REVIEW_PERIODIC_SCAN = $periodicScan
    $env:FINGVIBE_UI_REVIEW_PERIODIC_SCAN_TIME_SCALE = "60"
    Set-DiscoveryResults @("001122334466", "001122334499")
    Set-Content -LiteralPath $hold -Value "Observe retained statuses during a scheduled scan."
    Start-DiscoveryApp
    $scheduledOnline = Get-DiscoveryOnlineCount
    $handle = $script:process.MainWindowHandle
    if ((Test-Path -LiteralPath $snapshot) -and (Get-Content -LiteralPath $snapshot -Raw) -like "*001122334499*") {
        throw "The scheduled scan ran before the window could be minimized."
    }
    Wait-DiscoveryState {
        $status = Find-DiscoveryControl CancelButton -Optional
        $status -and $status.Current.HelpText -like "Scheduled scan*Finding devices:*"
    } "scheduled scan retaining previous evidence"
    if ((Get-DiscoveryOnlineCount) -ne $scheduledOnline) { throw "Scheduled scan start reset retained Online membership." }
    $null = [UiReviewNativeWindow]::ShowWindow($handle, 6)
    Wait-DiscoveryState { [UiReviewNativeWindow]::IsIconic($handle) } "minimized window"
    Remove-Item -LiteralPath $hold
    Wait-DiscoveryState {
        # Controls in a minimized window can report as offscreen, so only check that scanning has finished.
        $scan = Find-DiscoveryControl ScanButton -Optional
        (Get-Content -LiteralPath $snapshot -Raw -ErrorAction SilentlyContinue) -like "*001122334499*" -and
            $scan -and $scan.Current.IsEnabled
    } "scheduled scan while minimized"
    Start-Sleep -Seconds 1
    if (Find-DiscoveryControl DiscoveryPopup -Optional) { throw "Discoveries must wait until FingVibe is restored." }
    Initialize-UiReviewWindow $handle
    Assert-DiscoveryEntries @("001122334499") "discovery-minimized"
    $summary = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty,
        "Discovered while FingVibe was minimized")
    if (-not $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $summary)) {
        throw "Restored discoveries must say they were found while FingVibe was minimized."
    }
    (Find-DiscoveryControl CloseDiscoveryPopup).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Stop-DiscoveryApp
    $env:FINGVIBE_UI_REVIEW_PERIODIC_SCAN = $null
    $phase = Step-UiRegressionPhase $phase "discovery/redesign-activation" $ScreenshotDirectory
    # Cold activation uses the same saved payload loader as a real Windows toast, without claiming shell delivery.
    $notificationDirectory = Join-Path $directory "discovery-notifications"
    $null = New-Item -ItemType Directory -Path $notificationDirectory -Force
    $notificationId = [Guid]::NewGuid().ToString()
    $longName = "Long device name with enough words to wrap across several lines without overlapping its details affordance"
    $entries = @(0..15 | ForEach-Object {
        $mac = "00112233AA{0:X2}" -f $_
        @{ IdentityKey = $mac; Mac = $mac; Name = $(if ($_ -eq 0) { $longName } else { "Unnamed device" })
           Address = "192.168.1.$(100 + $_)"; IconGlyph = [string][char]0xE7F8 }
    })
    # Only the first identity exists in the current inventory; the remaining entries must not navigate elsewhere.
    Set-DiscoveryResults @("00112233AA00")
    Start-DiscoveryApp
    Invoke-DiscoveryScan
    (Find-DiscoveryControl CloseDiscoveryPopup).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Stop-DiscoveryApp
    @{ Id = $notificationId; ExpiresAt = [DateTimeOffset]::UtcNow.AddHours(1).ToString("o"); Devices = $entries } |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $notificationDirectory "$notificationId.json") -Encoding UTF8
    foreach ($theme in @("StandardLight", "StandardDark", "HighContrast")) {
        if ($theme -eq "HighContrast") {
            $highContrastFlags = [DiscoveryReviewAppearance]::GetFlags()
            [DiscoveryReviewAppearance]::SetFlags($highContrastFlags -bor 1)
            Start-Sleep -Milliseconds 500
        }
        $prefix = if ($theme -eq "StandardLight") { "00112233AB" } else { "00112233AA" }
        if ($theme -eq "StandardLight") {
            Start-DiscoveryApp
            $settingsCondition = [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::NameProperty, "Settings")
            $settings = $script:root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $settingsCondition)
            $settings.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            Expand-UiReviewSettingsSection -Root $script:root -Section AppearanceSection
            Wait-DiscoveryState {
                $picker = Find-DiscoveryControl ModePicker -Optional
                $picker -and -not $picker.Current.IsOffscreen
            } "visible Settings appearance picker"
            Set-UiReviewTheme -Root $script:root -Theme "Standard Light"
            (Find-DiscoveryControl DevicesNavItem).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            $macs = @(0..15 | ForEach-Object { "$prefix{0:X2}" -f $_ })
            $names = @{}; $names["${prefix}00"] = $longName
            Set-DiscoveryResults $macs $names
            Invoke-DiscoveryScan
            Wait-DiscoveryState { Find-DiscoveryControl DiscoveryPopup -Optional } "light-theme discovery popup"
        }
        else {
            Start-DiscoveryApp -Activation $notificationId
            $null = Wait-UiRegressionSurfaceState -GetElement { Find-DiscoveryControl ScanNetworkMenuButton -Optional } `
                -Description "discovery activation" -State Ready -Selection "Discovery notification" -After 0
        }
        $header = Find-DiscoveryControl DiscoveryPopup
        if ($header.Current.Name -ne "16 new devices") { throw "Discovery count must lead the popup." }
        $footer = Find-DiscoveryControl CloseDiscoveryPopup
        $headerBounds = $header.Current.BoundingRectangle
        $footerBounds = $footer.Current.BoundingRectangle
        $close = Find-DiscoveryControl DiscoveryPopupClose
        if ($footer.Current.IsOffscreen -or $footer.Current.Name -ne "Dismiss" -or $close.Current.IsOffscreen) {
            throw "Discovery close and footer actions must stay visible."
        }
        $first = Find-DiscoveryControl "Discovery-${prefix}00"
        if ($first.Current.Name -notlike "*$longName*" -or -not $first.Current.IsEnabled) {
            throw "Long-name discovery must retain a reachable details action."
        }
        $nameCondition = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, $longName)
        $nameText = $first.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $nameCondition)
        if (-not $nameText) { throw "The long discovery name must remain readable text." }
        $nameBounds = $nameText.Current.BoundingRectangle
        $rowBounds = $first.Current.BoundingRectangle
        if ($nameBounds.Height -lt 36 -or $nameBounds.Left -lt $rowBounds.Left -or
            $nameBounds.Right -gt $rowBounds.Right - 20 -or $nameBounds.Bottom -gt $rowBounds.Bottom) {
            throw "Long discovery names must wrap within their row without overlapping the details chevron."
        }
        if ($theme -ne "StandardLight") {
            $missing = Find-DiscoveryControl "Discovery-${prefix}01"
            if ($missing.Current.IsEnabled -or $missing.Current.Name -notlike "*Details unavailable*") {
                throw "Unavailable discovery must remain explicit and must not navigate to another device."
            }
        }
        $last = Find-DiscoveryControl "Discovery-${prefix}0F"
        $expectedAddress = if ($theme -eq "StandardLight") { "127.0.0.1" } else { "192.168.1.115" }
        if ($last.Current.Name -notlike "*Unnamed device*$expectedAddress*") { throw "Unnamed discoveries must retain their address." }
        $scroll = (Find-DiscoveryControl DiscoveryList).GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
        if (-not $scroll.Current.VerticallyScrollable) { throw "Large discovery lists must be scrollable." }
        Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "discovery-long-name-$theme.png")
        $scroll.SetScrollPercent(-1, 100)
        Wait-DiscoveryState {
            $last = Find-DiscoveryControl "Discovery-${prefix}0F"
            -not $last.Current.IsOffscreen
        } "last discovery row"
        if ((Find-DiscoveryControl DiscoveryPopup).Current.BoundingRectangle -ne $headerBounds -or
            (Find-DiscoveryControl CloseDiscoveryPopup).Current.BoundingRectangle -ne $footerBounds) {
            throw "Scrolling discoveries must not move the header or footer."
        }
        Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "discovery-large-$theme.png")
        $footer.SetFocus()
        [System.Windows.Forms.SendKeys]::SendWait(" ")
        Wait-DiscoveryState {
            $popup = Find-DiscoveryControl DiscoveryPopup -Optional
            -not $popup -or $popup.Current.IsOffscreen
        } "keyboard dismissal"
        Assert-NoDiscovery
        (Find-DiscoveryControl DevicesNavItem).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Wait-DiscoveryState {
            $list = Find-DiscoveryControl ResultsList -Optional
            $list -and -not $list.Current.IsOffscreen
        } "$theme device list"
        $rows = (Find-DiscoveryControl ResultsList).FindAll([System.Windows.Automation.TreeScope]::Children,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::ListItem))
        if ($rows.Count -eq 0) { throw "No device row available for $theme picker review." }
        $rows[0].SetFocus()
        [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
        Wait-DiscoveryState { Find-DiscoveryControl DeviceClassificationEditButton -Optional } "$theme device details"
        Open-DevicePickerEditor
        Invoke-DevicePickerAction DeviceTypePicker
        Wait-DiscoveryState {
            $search = Find-DiscoveryControl DeviceTypeSearch -Optional
            $search -and -not $search.Current.IsOffscreen
        } "$theme type picker"
        (Find-DiscoveryControl DeviceTypeSearch).SetFocus()
        Wait-DiscoveryState { (Find-DiscoveryControl DeviceTypeSearch).Current.HasKeyboardFocus } "$theme picker focus"
        Start-Sleep -Milliseconds 250
        Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "device-type-$theme.png")
        Invoke-DevicePickerAction DeviceTypeCancel
        Stop-DiscoveryApp
        if ($null -ne $highContrastFlags) {
            [DiscoveryReviewAppearance]::SetFlags($highContrastFlags)
            $highContrastFlags = $null
        }
    }
    Start-DiscoveryApp -Activation "invalid"
    $null = Wait-UiRegressionSurfaceState -GetElement { Find-DiscoveryControl ScanNetworkMenuButton -Optional } `
        -Description "invalid discovery activation" -State Error -Selection "Discovery notification" -After 0
    if ((Find-DiscoveryControl ScanStatusText).Current.Name -notlike "*Unable to open the discovery notification*") {
        throw "Invalid notification activation must report an explicit integration error."
    }
    Stop-DiscoveryApp
    $phase = Step-UiRegressionPhase $phase "discovery/status-filter-persistence" $ScreenshotDirectory
    $tableSettings = Join-Path $directory "device-table.json"
    $env:FINGVIBE_UI_REVIEW_DEVICE_TABLE = $tableSettings
    Set-Content -LiteralPath $inventory -Value $legacy -Encoding UTF8
    Remove-Item -LiteralPath $database
    Set-DiscoveryResults @("020000000001")
    Copy-Item -LiteralPath $fixture -Destination $snapshot -Force
    Start-DiscoveryApp
    (Find-DiscoveryControl OnlineChip).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Wait-DiscoveryState {
        (Find-DiscoveryControl InventoryStatusFilter).Current.Name -eq "Status: Online"
    } "Online Status filter"
    Stop-DiscoveryApp
    Start-DiscoveryApp
    if ((Find-DiscoveryControl InventoryStatusFilter).Current.Name -ne "Status: Online" -or
        (Find-DiscoveryControl OnlineChip).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -ne
            [System.Windows.Automation.ToggleState]::On) {
        throw "Online Status selection was not restored in the dropdown and summary chip."
    }
    if ((Find-DiscoveryControl ResultCountText).Current.Name -ne "Showing 1 of 2 devices" -or
        (Get-DiscoveryOnlineCount) -ne 1 -or
        (Find-DiscoveryControl ScanNetworkMenuButton).Current.HelpText -notlike "Updated * ago*") {
        throw "Old saved Online evidence must restore matching rows, counts and visible scan age without scanning."
    }
    (Find-DiscoveryControl OfflineChip).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Wait-DiscoveryState {
        (Find-DiscoveryControl InventoryStatusFilter).Current.Name -eq "Status: Online, Offline"
    } "multiple Status selections"
    Stop-DiscoveryApp
    Start-DiscoveryApp
    if ((Find-DiscoveryControl InventoryStatusFilter).Current.Name -ne "Status: Online, Offline") {
        throw "Multiple Status selections were not restored."
    }
    (Find-DiscoveryControl ClearFiltersLink).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait-DiscoveryState {
        (Find-DiscoveryControl InventoryStatusFilter).Current.Name -eq "Status: All"
    } "cleared Status selection"
    Stop-DiscoveryApp
    Start-DiscoveryApp
    if ((Find-DiscoveryControl InventoryStatusFilter).Current.Name -ne "Status: All") {
        throw "Cleared Status selection was not restored."
    }
    Stop-DiscoveryApp
    # A Status filter saved with the removed Any known status mode restores the three statuses it covered.
    Set-Content -LiteralPath $tableSettings -Value '{"columns":{},"statusFilters":[],"statusAnyKnown":true}' -Encoding ASCII
    Start-DiscoveryApp
    Wait-DiscoveryState {
        (Find-DiscoveryControl InventoryStatusFilter).Current.Name -eq "Status: Online, Offline, Fing Only"
    } "legacy Any known Status restored as Online, Offline and Fing Only"
    (Find-DiscoveryControl ClearFiltersLink).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait-DiscoveryState {
        (Find-DiscoveryControl InventoryStatusFilter).Current.Name -eq "Status: All"
    } "cleared legacy Status selection"
    $savedStatus = Get-Content -LiteralPath $tableSettings -Raw | ConvertFrom-Json
    if ($savedStatus.statusAnyKnown -or @($savedStatus.statusFilters).Count -ne 0) {
        throw "Clearing a legacy Any known Status selection must save an unrestricted Status without the removed mode."
    }
    Stop-DiscoveryApp
    $invalidTableSettings = '{"columns":{},"statusFilters":[99]}'
    Set-Content -LiteralPath $tableSettings -Value $invalidTableSettings -Encoding ASCII
    Start-DiscoveryApp
    (Find-DiscoveryControl OnlineChip).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Wait-DiscoveryState {
        (Find-DiscoveryControl InventoryStatusFilter).Current.Name -eq "Status: Online"
    } "session-only selection after invalid preferences"
    if ((Get-Content -LiteralPath $tableSettings -Raw).Trim() -ne $invalidTableSettings) {
        throw "Changing Status must not overwrite invalid saved table preferences."
    }
    Stop-DiscoveryApp
    $phase = Step-UiRegressionPhase $phase $null $ScreenshotDirectory
    Write-Host "Device discovery native UI checks passed."
}
catch {
    $failed = $true
    Write-Host $_.ScriptStackTrace
    if ($script:process -and -not $script:process.HasExited -and $script:process.MainWindowHandle -ne [IntPtr]::Zero) {
        try { Save-UiReviewWindowScreenshot $script:process.MainWindowHandle (Join-Path $ScreenshotDirectory "discovery-failure.png") }
        catch { Write-Warning "Could not capture discovery failure: $($_.Exception.Message)" }
    }
    throw
}
finally {
    Invoke-UiRegressionCleanup -PrimaryFailed $failed -Steps @(
        { if ($phase) { Complete-UiRegressionPhase -Phase $phase -Directory $ScreenshotDirectory -Succeeded $false } },
        { Write-UiRegressionCallCosts -Directory $ScreenshotDirectory -Name "DeviceDiscovery.Ui" },
        { if ($null -ne $highContrastFlags) { [DiscoveryReviewAppearance]::SetFlags($highContrastFlags) } },
        { if ($lock) { $lock.Dispose() } },
        { if ($script:process -and -not $script:process.HasExited) { Stop-Process -Id $script:process.Id -Force } },
        { foreach ($key in $previous.Keys) { [Environment]::SetEnvironmentVariable($key, $previous[$key]) } },
        { if (Test-Path -LiteralPath $directory) { Remove-Item -LiteralPath $directory -Recurse -Force } }
    )
}
