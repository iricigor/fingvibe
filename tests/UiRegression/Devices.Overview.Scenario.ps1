Select-DevicePage OverviewNavItem
$scanButton = Find-DeviceElement ScanButton
if (-not $scanButton.Current.IsEnabled -or $scanButton.Current.Name -ne "Scan LAN") {
    throw "The shared Scan LAN action must be available on Overview."
}
Set-DeviceWidth 1280
Focus-DeviceWindow
$null = Wait-UiRegressionState -Description 'Overview evidence for the selected fixture network' -Condition {
    (Find-DeviceElement UnlabeledCount).Current.Name -eq '80'
}
foreach ($width in @(1280, 640, 1280)) {
    Set-DeviceWidth $width
    $moreCondition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'ShowMoreUnlabeledButton')
    $null = Show-UiRegressionScrollTargets -Description 'Overview full-list action' -GetWindow { $root } `
        -GetViewport { Find-DeviceElement OverviewPage } -GetTargets {
            $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $moreCondition)
        }
    $more = Find-DeviceElement ShowMoreUnlabeledButton
    $review = Find-DeviceElement ReviewUnlabeledButton
    if (-not $more.Current.IsKeyboardFocusable -or -not $more.Current.IsEnabled -or
        $more.Current.Name -ne 'Show more devices needing review' -or
        (Find-DeviceElement UnlabeledCount).Current.Name -ne '80') {
        throw 'The overflowing Overview preview must retain its total and accessible full-list action.'
    }
    if ($width -eq 1280) {
        $lanBottom = (Find-DeviceElement OverviewRetainedButton).Current.BoundingRectangle.Bottom
        if ([Math]::Abs($more.Current.BoundingRectangle.Bottom - $lanBottom) -gt 2 * $scale) {
            throw 'The overflowing unlabeled card must align its bottom action with LAN statistics.'
        }
    }
}
$more.SetFocus()
[DevicesReviewInput]::Tap(0x0D)
$null = Find-DeviceElement DeviceReviewHeading
$moreCount = (Find-DeviceElement LatestReviewCount).Current.Name
if ($moreCount -ne 'Seen in last scan: 80 need review') {
    throw 'Keyboard activation of Show more must open the same latest-scan review group.'
}
$latestSection = (Find-DeviceElement LatestSection).GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
if ($latestSection.Current.ExpandCollapseState -ne 'Expanded') {
    throw 'The latest section must start expanded.'
}
$null = Find-DeviceElement ReviewFirstSeenColumn
$null = Find-DeviceElement ReviewVendorColumn
$reviewScroll = (Find-DeviceElement DeviceReviewScroll).GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
$startPercent = $reviewScroll.Current.VerticalScrollPercent
foreach ($id in @('EarlierSection', 'RecognizedSection')) {
    $sectionId = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
    $section = Show-UiRegressionScrollTargets -Description "Review section '$id'" -GetWindow { $root } `
        -GetViewport { Find-DeviceElement DeviceReviewScroll } -GetTargets {
            $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $sectionId)
        }
    if ($section.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Current.ExpandCollapseState -ne 'Collapsed') {
        throw "Review section '$id' must start collapsed."
    }
}
if ($reviewScroll.Current.VerticallyScrollable) {
    $reviewScroll.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, $startPercent)
}
Select-DevicePage OverviewNavItem
(Find-DeviceElement ReviewUnlabeledButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
if ((Find-DeviceElement LatestReviewCount).Current.Name -ne $moreCount) {
    throw 'Review and Show more must open the same latest-scan group.'
}
Select-DevicePage OverviewNavItem
$previewRow = Find-DeviceElement OverviewDeviceReviewRow
$previewName = $previewRow.Current.Name
$previewRow.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$selectedReviewDevice = (Find-DeviceElement SelectedDeviceName).Current.Name
if ([string]::IsNullOrWhiteSpace($selectedReviewDevice) -or -not $previewName.Contains($selectedReviewDevice)) {
    throw 'An Overview preview row must select that device in the review pane.'
}
$latestSection = (Find-DeviceElement LatestSection).GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
$latestSection.Collapse()
$null = Wait-UiRegressionState -Description 'Collapsing the latest queue preserves its selected details' -Condition {
    $latestSection.Current.ExpandCollapseState -eq 'Collapsed' -and
    (Find-DeviceElement SelectedDeviceName).Current.Name -eq $selectedReviewDevice
}
Select-DevicePage OverviewNavItem
(Find-DeviceElement OverviewDeviceReviewRow).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$null = Wait-UiRegressionState -Description 'Opening a preview re-expands its queue section' -Condition {
    $section = (Find-DeviceElement LatestSection).GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $section.Current.ExpandCollapseState -eq 'Expanded'
}
(Find-DeviceElement ReviewDeviceDetailsButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$reviewBack = Find-DeviceElement DeviceBackButton
if ($reviewBack.Current.Name -ne 'Back to Know your devices') {
    throw 'Device Details must name the review page as its Back destination.'
}
$reviewBack.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
if ((Find-DeviceElement SelectedDeviceName).Current.Name -ne $selectedReviewDevice) {
    throw 'Back from Device Details must restore the selected review device.'
}
(Find-DeviceElement RecognizeButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$null = Wait-UiRegressionState -Description 'Recognition clears a latest-scan review item' -Condition {
    (Find-DeviceElement LatestReviewCount).Current.Name -eq 'Seen in last scan: 79 need review' -and
    (Find-DeviceElement RecognizeButton).Current.Name -eq 'Clear recognition'
}
(Find-DeviceElement RecognizeButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$null = Wait-UiRegressionState -Description 'Clearing recognition restores review membership' -Condition {
    (Find-DeviceElement LatestReviewCount).Current.Name -eq $moreCount
}
Select-DevicePage DevicesNavItem
$null = Find-DeviceElement ScanButton
$networkMenu = Find-DeviceElement ScanNetworkMenuButton
if ($networkMenu.Current.Name -ne 'Scan network and freshness' -or
    -not $networkMenu.Current.IsKeyboardFocusable -or [string]::IsNullOrWhiteSpace($networkMenu.Current.HelpText)) {
    throw "The title-bar network menu must retain its accessible label and freshness."
}
$heading = (Find-DeviceElement DevicesHeading).Current.BoundingRectangle
$inventory = (Find-DeviceElement InventoryCountsText).Current.BoundingRectangle
$deviceCount = (Find-DeviceElement ResultCountText).Current.BoundingRectangle
$scanSummary = (Find-DeviceElement LastScanText).Current.BoundingRectangle
foreach ($id in @("OnlineChip", "OfflineChip", "UnknownChip", "FingOnlyChip")) {
    $chip = (Find-DeviceElement $id).Current.BoundingRectangle
    if ([Math]::Abs($chip.Top - $inventory.Top) -gt $scale -or $chip.Height -gt 28 * $scale) {
        throw "Wide status totals must be compact, content-sized toggles in one horizontal row."
    }
}
$headingRowTop = ($heading.Top + $heading.Bottom) / 2 - 24 * $scale
# #755: at wide widths the status totals, search and filters share the header to the right of the title.
if ($inventory.Left -lt $heading.Right + 22 * $scale -or
    [Math]::Abs($inventory.Top - $headingRowTop) -gt 4 * $scale) {
    throw "Devices status totals must sit beside the title in the shared header at wide widths."
}
if ([Math]::Abs(($inventory.Top + $inventory.Bottom - $deviceCount.Top - $deviceCount.Bottom) / 2) -gt 2 * $scale -or
    [Math]::Abs(($inventory.Top + $inventory.Bottom - $scanSummary.Top - $scanSummary.Bottom) / 2) -gt 2 * $scale) {
    throw "Inventory totals, Showing count, and Scan duration must share the summary row at wide widths."
}
if ((Find-DeviceElement ResultCountText).Current.Name -ne "Showing 80 devices") { throw "Multi-device fixture did not load." }
if ((Find-DeviceElement LastScanText).Current.Name -ne "Scan duration 2.5s") {
    throw "The Devices summary must show duration without duplicating header freshness."
}
if (-not $root.FindFirst(
        [System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, "Private 00-11-22"))) {
    throw "The screenshot fixture must include a virtual device."
}
$virtualRow = @(Get-DeviceRows)[4]
$virtualIcon = Get-VisibleDeviceChild $virtualRow AutomationId DeviceIcon
$normalIcon = Get-VisibleDeviceChild (@(Get-DeviceRows)[0]) AutomationId DeviceIcon
$virtualName = Get-VisibleDeviceChild $virtualRow AutomationId DeviceNameText
if ($virtualRow.Current.HelpText -notlike "*Virtual device - inferred identity across changing MAC addresses.*" -or
    -not $virtualIcon -or $virtualIcon.Current.Name -ne "Virtual device - inferred identity across changing MAC addresses." -or
    -not $normalIcon -or $normalIcon.Current.Name -like "*Virtual device*" -or
    -not $virtualName -or $virtualName.Current.Name -ne "Private 00-11-22" -or
    (Get-VisibleDeviceChild $root AutomationId VirtualIdentityBadge)) {
    throw "Virtual identities must use the main device icon without a separate badge or name decoration."
}
if ([Math]::Abs($virtualIcon.Current.BoundingRectangle.Left - $normalIcon.Current.BoundingRectangle.Left) -gt $scale -or
    [Math]::Abs($virtualIcon.Current.BoundingRectangle.Width - $normalIcon.Current.BoundingRectangle.Width) -gt $scale) {
    throw "The virtual-device icon must occupy the same position and width as the normal device icon."
}
$virtualRow.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
$virtualRow.SetFocus()
[DevicesReviewInput]::Tap(0x0D)
$null = Find-DeviceElement DeviceDetailsScroll
$null = Find-DeviceElement ScanButton
if ((Find-DeviceElement DeviceTypeIcon).Current.Name -ne "Virtual device - inferred identity across changing MAC addresses.") {
    throw "Device details must use the same accessible virtual-device icon as the list."
}
$null = Save-DeviceCapture "devices-virtual-device-details"
Select-DevicePage OverviewNavItem
(Find-DeviceElement OverviewDeviceReviewRow).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$originalName = (Find-DeviceElement SelectedDeviceName).Current.Name
(Find-DeviceElement ReviewRenameButton).SetFocus()
$copyName = [System.Windows.Automation.PropertyCondition]::new(
    [System.Windows.Automation.AutomationElement]::NameProperty, 'Copy Device name')
$reviewPage = Find-DeviceElement DeviceReviewScroll
$copy = $reviewPage.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $copyName)
if (-not $copy -or -not $copy.Current.IsKeyboardFocusable) {
    throw 'The review name must offer the same keyboard-accessible copy action as Device Details.'
}
[DevicesReviewInput]::Tap(0x0D)
$null = Find-DeviceElement ReviewNameInput
$inputId = [System.Windows.Automation.PropertyCondition]::new(
    [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'ReviewNameInput')
$inlineInput = $reviewPage.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $inputId)
if (-not $inlineInput -or -not $inlineInput.Current.HasKeyboardFocus) {
    throw 'The review rename editor must open inline and focus the name field.'
}
(Find-DeviceElement ReviewNameInput).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('Discard this name')
(Find-DeviceElement ReviewNameCancelButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
if ((Find-DeviceElement SelectedDeviceName).Current.Name -ne $originalName) {
    throw 'Canceling a review rename must leave the selected device name unchanged.'
}
(Find-DeviceElement ReviewRenameButton).SetFocus()
[DevicesReviewInput]::Tap(0x0D)
$newName = 'Review renamed fixture device'
(Find-DeviceElement ReviewNameInput).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue(' ')
(Find-DeviceElement ReviewNameSaveButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
if ((Find-DeviceElement ReviewRenameStatus).Current.Name -ne 'A device name cannot be empty.') {
    throw 'A blank review name must show a validation error without closing the editor.'
}
(Find-DeviceElement ReviewNameInput).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($newName)
(Find-DeviceElement ReviewNameSaveButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$null = Wait-UiRegressionState -Description 'Renaming updates the selected name but not its review status' -Condition {
    (Find-DeviceElement SelectedDeviceName).Current.Name -eq $newName -and
    (Find-DeviceElement LatestReviewCount).Current.Name -eq $moreCount
}
Select-DevicePage OverviewNavItem
if ((Find-DeviceElement OverviewDeviceReviewRow).Current.Name -notlike "*$newName*" -or
    (Find-DeviceElement UnlabeledCount).Current.Name -ne '80') {
    throw 'Overview must show the saved device name without removing it from review.'
}
(Find-DeviceElement OverviewDeviceReviewRow).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
(Find-DeviceElement ReviewRenameButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
(Find-DeviceElement ReviewNameInput).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($originalName)
(Find-DeviceElement ReviewNameSaveButton).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$null = Wait-UiRegressionState -Description 'Restoring the fixture name for the appearance checks' -Condition {
    (Find-DeviceElement SelectedDeviceName).Current.Name -eq $originalName
}
Select-DevicePage DevicesNavItem
