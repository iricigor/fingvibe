# Feature source contracts: native history, linking peers and backup expansion.
& {
    foreach ($source in @(
        @{ File = 'DeviceScanHistory.Ui.Tests.Shared.ps1'; Function = 'Find-HistoryDeviceRow' },
        @{ File = 'DatabaseBackups.Ui.Tests.ps1'; Function = 'Expand-BackupCopies' },
        @{ File = 'DeviceLinking.Ui.Tests.ps1'; Function = 'Invoke-LinkPeerAction' },
        @{ File = 'DeviceLinking.Ui.Tests.ps1'; Function = 'Select-LinkDeviceTypeChoice' },
        @{ File = 'DeviceDiscovery.Ui.Tests.ps1'; Function = 'Set-DevicePickerChoice' },
        @{ File = 'DeviceLinking.Ui.Tests.ps1'; Function = 'Open-LinkDevice' })) {
        $errors = $null
        $ast = [Management.Automation.Language.Parser]::ParseFile(
            (Join-Path $PSScriptRoot $source.File), [ref]$null, [ref]$errors)
        Assert-Regression (-not $errors) "$($source.File) must parse."
        $helper = $ast.Find({
            param($node)
            $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $source.Function
        }, $true)
        Assert-Regression ($null -ne $helper) "$($source.Function) must exist."
        Invoke-Expression $helper.Extent.Text
    }
    & {
        function Wait-Link([scriptblock] $Condition, [string] $Description) {
            for ($attempt = 0; $attempt -lt 4; $attempt++) {
                if (& $Condition) { return }
            }
            throw "Timed out waiting for $Description."
        }
        $state = @{ Lookups = 0; Actions = 0 }
        Invoke-LinkPeerAction -GetElement {
            $state.Lookups++
            if ($state.Lookups -gt 1) { [pscustomobject]@{ Generation = $state.Lookups } }
        } -Action {
            param($peer)
            $state.Actions++
            if ($peer.Generation -eq 2) { throw [System.Windows.Automation.ElementNotAvailableException]::new() }
        } -Description 'reconstructed linking peer'
        Assert-Regression ($state.Lookups -eq 3 -and $state.Actions -eq 2) `
            'Linking actions must reacquire missing and recycled peers within the existing wait.'
        Assert-RegressionFailure {
            Invoke-LinkPeerAction -GetElement { $null } -Action { throw 'Must not act on a missing peer.' } -Description 'missing peer'
        } '*Timed out*missing peer*'
        Assert-RegressionFailure {
            Invoke-LinkPeerAction -GetElement { 'peer' } -Action { throw 'unexpected action failure' } -Description 'bad action'
        } 'unexpected action failure'
        & {
            $pickerState = @{ Positioned = $false; Selected = $false; Focused = $false }
            $pattern = [pscustomobject]@{}
            $pattern | Add-Member ScriptMethod Select {
                if (-not $pickerState.Positioned) { throw 'Cannot select a tile outside its picker viewport.' }
                $pickerState.Selected = $true
            }
            $tile = [pscustomobject]@{}
            $tile | Add-Member ScriptMethod GetCurrentPattern { param($Id) return $pattern }
            $tile | Add-Member ScriptMethod SetFocus { $pickerState.Focused = $true }
            function Find-Link([string] $Id, [switch] $Optional) {
                switch ($Id) {
                    DeviceTypeViewport { return 'picker viewport' }
                    DeviceTypeOption-Thermostat { return $tile }
                    default { throw "Unexpected picker target '$Id'." }
                }
            }
            function Show-UiRegressionScrollTargets {
                param($Description, $GetViewport, $GetWindow, $GetTargets)
                Assert-Regression ((& $GetViewport) -eq 'picker viewport' -and (& $GetTargets) -eq $tile) `
                    'Large-text choices must be positioned inside their own picker, not Device Details.'
                $pickerState.Positioned = $true
            }
            Select-LinkDeviceTypeChoice Thermostat
            Assert-Regression ($pickerState.Positioned -and $pickerState.Selected -and $pickerState.Focused) `
                'Picker selection must reveal its target before selecting and focusing it.'
        }
        function Show-LinkDevices([string] $Search) {}
        $state = @{ Rows = 0; Focused = 0 }
        $row = [pscustomobject]@{}
        $row | Add-Member ScriptMethod SetFocus { $state.Focused++ }
        $list = [pscustomobject]@{}
        $list | Add-Member ScriptMethod FindAll { param($Scope, $Condition) return @($row) }
        function Get-LinkRows([string] $Name) {
            $state.Rows++
            if ($state.Rows -gt 1) { throw 'The ready row must not be looked up again before focusing.' }
            return $row
        }
        $scroll = [pscustomobject]@{ Current = [pscustomobject]@{ IsOffscreen = $false } }
        function Find-Link([string] $Id, [switch] $Optional) {
            if ($Id -eq 'ResultsList') { return $list }
            return $scroll
        }
        # Stop before sending a real key: the opening action must have focused the captured row.
        function Invoke-LinkPeerAction([scriptblock] $GetElement, [scriptblock] $Action, [string] $Description) {
            $peer = & $GetElement
            & $Action $peer
            throw 'row focused'
        }
        Assert-RegressionFailure { Open-LinkDevice 'Link desk Wi-Fi' } 'row focused'
        Assert-Regression ($state.Rows -eq 1 -and $state.Focused -eq 1) `
            'Opening a device must focus the exact row that satisfied uniqueness, without a racy second lookup.'
    }
    function Wait-UiRegressionState([scriptblock] $Condition, [string] $Description) {
        for ($attempt = 0; $attempt -lt 4; $attempt++) {
            $result = & $Condition
            if ($result) { return $result }
        }
        throw "Timed out waiting for $Description."
    }
    & {
        $pickerState = @{ Reads = 0; Selected = $false; Focused = $false }
        $fakeDiscoverySearchPattern = [pscustomobject]@{}
        $fakeDiscoverySearchPattern | Add-Member ScriptMethod SetValue { param($Value) }
        $fakeDiscoverySearch = [pscustomobject]@{ Current = @{ IsOffscreen = $false } }
        $fakeDiscoverySearch | Add-Member ScriptMethod GetCurrentPattern { param($Pattern) return $fakeDiscoverySearchPattern }
        $fakeDiscoveryTilePattern = [pscustomobject]@{}
        $fakeDiscoveryTilePattern | Add-Member ScriptMethod Select {
            if ($pickerState.Reads -eq 2) { throw [System.Windows.Automation.ElementNotAvailableException]::new() }
            $pickerState.Selected = $true
        }
        $fakeDiscoveryTile = [pscustomobject]@{}
        $fakeDiscoveryTile | Add-Member ScriptMethod GetCurrentPattern { param($Pattern) return $fakeDiscoveryTilePattern }
        $fakeDiscoveryTile | Add-Member ScriptMethod SetFocus { $pickerState.Focused = $true }
        function Invoke-DevicePickerAction([string] $Id) {}
        function Find-DiscoveryControl([string] $Id, [switch] $Optional) {
            switch ($Id) {
                DeviceIconSearch { return $fakeDiscoverySearch }
                DeviceIconStatus { return [pscustomobject]@{ Current = @{ Name = '1 choice. Selected: Bolt.' } } }
                'DeviceIconOption-fa-solid:bolt' {
                    $pickerState.Reads++
                    if ($pickerState.Reads -gt 1) { return $fakeDiscoveryTile }
                }
                default { throw "Unexpected discovery target '$Id'." }
            }
        }
        function Wait-DiscoveryState([scriptblock] $Predicate, [string] $Description) {
            foreach ($attempt in 1..4) {
                if (& $Predicate) {
                    if ($Description -like '*filtered option*') { throw 'picker focused' }
                    return
                }
            }
            throw "Timed out waiting for $Description."
        }
        Assert-RegressionFailure { Set-DevicePickerChoice DeviceIcon Bolt 'fa-solid:bolt' } 'picker focused'
        Assert-Regression ($pickerState.Reads -eq 3 -and $pickerState.Selected -and $pickerState.Focused) `
            'Discovery must select and focus the exact filtered peer within the wait, retrying recycled containers.'
    }
    & {
        $routeAst = [Management.Automation.Language.Parser]::ParseFile(
            (Join-Path $PSScriptRoot 'RouteMap.Ui.Tests.ps1'), [ref]$null, [ref]$null)
        $trace = $routeAst.Find({
            param($node)
            $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Start-RouteTrace'
        }, $true)
        Invoke-Expression ($trace.Extent.Text.Replace(
            '[System.Windows.Forms.SendKeys]::SendWait(', 'Send-RouteTestKeys (').Replace(
            '[SidebarReviewKeyboard]::Tap(0x0D)', 'Send-RouteTestEnter'))
        $routeState = @{ Focused = $false; Committed = $false; Suggestions = $true; Invoked = 0; Entered = 0 }
        $value = [pscustomobject]@{ Current = @{ Value = '' } }
        $value | Add-Member ScriptMethod SetValue {
            param($Text)
            throw 'Inner ValuePattern bypasses the AutoSuggestBox user-input snapshot.'
        }
        $edit = [pscustomobject]@{ Current = @{ HasKeyboardFocus = $false } }
        $edit | Add-Member ScriptMethod SetFocus {
            $this.Current.HasKeyboardFocus = $true
            $routeState.Focused = $true
        }
        $edit | Add-Member ScriptMethod GetCurrentPattern { param($Pattern) return $value }
        function Get-RouteRequest { return 7 }
        function Get-RouteDestinationEdit { return $edit }
        function Get-RouteSuggestionItems { if ($routeState.Suggestions) { return 'stale suggestion' } }
        $traceButton = [pscustomobject]@{}
        $traceButton | Add-Member ScriptMethod SetFocus {
            $edit.Current.HasKeyboardFocus = $false
            $routeState.Focused = $false
            $routeState.Suggestions = $false
            $routeState.Committed = $true
        }
        function Find-RouteElement { param($Property, $Value) return $traceButton }
        function Send-RouteTestKeys([string] $Keys) {
            if (-not $routeState.Focused) { throw 'The route editor must receive focus before changing its text.' }
            switch ($Keys) {
                '^a' { $value.Current.Value = ''; $routeState.Committed = $false }
                '{ESC}' {
                    $value.Current.Value = $value.Current.Value.TrimEnd('s')
                    throw 'Escape can restore a stale AutoSuggestBox snapshot and lose the final keystroke.'
                }
                default { $value.Current.Value = $Keys; $routeState.Suggestions = $true }
            }
        }
        function Send-RouteTestEnter {
            if (-not $routeState.Committed) { throw 'Enter would choose a stale suggestion.' }
            if (-not $edit.Current.HasKeyboardFocus) { throw 'Enter must target the destination edit, not Trace.' }
            $routeState.Entered++
        }
        function Invoke-RouteElement($Element) {
            if (-not $routeState.Committed) { throw 'Trace would read an uncommitted destination.' }
            $routeState.Invoked++
        }
        Assert-Regression ((Start-RouteTrace 'www.rediris.es') -eq 7) 'Trace must retain its prior request token.'
        Assert-Regression ((Start-RouteTrace 'unreachable.example.net' -UseEnter) -eq 7) 'Enter must retain its prior request token.'
        Assert-Regression ($routeState.Invoked -eq 1 -and $routeState.Entered -eq 1) `
            'Button and Enter paths must dismiss stale suggestions after committing the focused edit.'
    }
    & {
        $state = @{ Polls = 0; Available = $true }
        $fakeName = [pscustomobject]@{ Current = [pscustomobject]@{ Name = 'previous filter' } }
        $fakeRow = [pscustomobject]@{ NameCell = $fakeName; Current = [pscustomobject]@{
            IsOffscreen = $false; BoundingRectangle = [Windows.Rect]::new(0, 0, 300, 40) } }
        $fakeRow | Add-Member ScriptMethod FindFirst { param($Scope, $Condition)
            if ($Condition.Value -ne 'DeviceNameText') { throw 'History lookup escaped its name cell.' }
            return $this.NameCell
        }
        $fakeList = [pscustomobject]@{ Current = $fakeRow.Current; State = $state; Row = $fakeRow }
        $fakeList | Add-Member ScriptMethod FindAll { param($Scope, $Condition)
            $this.State.Polls++
            if ($Scope -ne [System.Windows.Automation.TreeScope]::Children) { throw 'History lookup escaped the list.' }
            if (-not $this.State.Available -or $this.State.Polls -eq 1) { return @() }
            if ($this.State.Polls -ge 3) { $this.Row.NameCell.Current.Name = 'History normal' }
            return @($this.Row)
        }
        $pattern = [pscustomobject]@{ Current = [pscustomobject]@{ Value = 'History normal' } }
        $fakeSearch = [pscustomobject]@{ Pattern = $pattern }
        $fakeSearch | Add-Member ScriptMethod GetCurrentPattern { param($PatternId) return $this.Pattern }
        function Select-HistoryDevices {}
        function Find-HistoryControl([string] $Value, [switch] $ByName, [switch] $Optional) {
            switch ($Value) {
                'ResultsList' { return $fakeList }
                'Search devices' { return $fakeSearch }
                default { throw "Unexpected history lookup: $Value." }
            }
        }
        Assert-Regression ((Find-HistoryDeviceRow 'History normal') -eq $fakeRow -and $state.Polls -eq 3) `
            'History lookup must await reconstruction and the exact current filtered name.'
        $state.Available = $false
        Assert-RegressionFailure { Find-HistoryDeviceRow 'History normal' } '*Timed out*History normal*'
    }
    & {
        $state = @{ Polls = 0; Available = $true; Positions = 0 }
        $fakeRows = [pscustomobject]@{ Current = [pscustomobject]@{ BoundingRectangle = [Windows.Rect]::Empty } }
        $fakeSummary = [pscustomobject]@{ Current = [pscustomobject]@{ BoundingRectangle = [Windows.Rect]::new(0, 0, 300, 50) } }
        $fakeExpander = [pscustomobject]@{ Current = [pscustomobject]@{ BoundingRectangle = [Windows.Rect]::new(0, 0, 400, 220) } }
        $pattern = [pscustomobject]@{}
        $pattern | Add-Member ScriptMethod Expand {}
        $fakeExpander | Add-Member NoteProperty Pattern $pattern
        $fakeExpander | Add-Member ScriptMethod GetCurrentPattern { param($PatternId) return $this.Pattern }
        function Find-BackupControl([string] $Id) {
            switch ($Id) {
                'CompletedBackupsExpander' { return $fakeExpander }
                'BackupCount' { return $fakeSummary }
                'BackupRows' {
                    $state.Polls++
                    $fakeRows.Current.BoundingRectangle = if (-not $state.Available -or $state.Polls -eq 1) { [Windows.Rect]::Empty }
                        elseif ($state.Polls -eq 2) { [Windows.Rect]::new(0, 20, 300, 100) }
                        else { [Windows.Rect]::new(0, 80, 300, 100) }
                    return $fakeRows
                }
                default { throw "Unexpected backup lookup: $Id." }
            }
        }
        function Show-BackupAction([string] $Id) {
            if ($Id -eq 'BackupRows') {
                if ($state.Polls -lt 4) { throw 'Positioning happened before expanded layout settled.' }
                $state.Positions++
            }
        }
        Expand-BackupCopies
        Assert-Regression ($state.Polls -eq 4 -and $state.Positions -eq 1) `
            'Expansion must await nonempty, unclipped and stable content bounds before positioning.'
        $state.Available = $false
        $state.Positions = 0
        Assert-RegressionFailure { Expand-BackupCopies } '*Timed out*completed backup contents*'
        Assert-Regression ($state.Positions -eq 0) 'Missing expanded content must fail without positioning.'
    }
}
