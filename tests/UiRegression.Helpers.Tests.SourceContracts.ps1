# Feature source contracts: native history, linking peers and backup expansion.
& {
    foreach ($source in @(
        @{ File = 'DeviceScanHistory.Ui.Tests.Shared.ps1'; Function = 'Find-HistoryDeviceRow' },
        @{ File = 'DatabaseBackups.Ui.Tests.ps1'; Function = 'Expand-BackupCopies' },
        @{ File = 'DeviceLinking.Ui.Tests.ps1'; Function = 'Invoke-LinkPeerAction' },
        @{ File = 'DeviceLinking.Ui.Tests.ps1'; Function = 'Select-LinkDeviceTypeChoice' },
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
