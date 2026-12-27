$ErrorActionPreference = "Stop"
$builder = Join-Path $PSScriptRoot "..\tools\New-Installer.ps1"
$fixture = Join-Path ([IO.Path]::GetTempPath()) "fingvibe-installer-script-$([guid]::NewGuid())"
function Assert-Throws([scriptblock] $Action, [string] $Pattern) {
    try { & $Action }
    catch {
        if ($_.Exception.Message -notlike $Pattern) { throw }
        return
    }
    throw "Expected failure matching '$Pattern'."
}
function Test-InnoSetupInstallation([string] $Directory) {
    $helper = Join-Path $PSScriptRoot "..\.github\scripts\Install-InnoSetup.ps1"
    $savedCompiler = $env:FINGVIBE_ISCC
    $savedGithubEnv = $env:GITHUB_ENV
    $state = @{ Mode = "success"; Starts = 0; Setup = $null }
    function Invoke-WebRequest([string] $Uri, [string] $OutFile) {
        if ($Uri -ne "https://github.com/jrsoftware/issrc/releases/download/is-6_7_4/innosetup-6.7.4.exe") {
            throw "Compiler download must use the pinned official release."
        }
        $state.Setup = $OutFile
        "fixture" | Set-Content -LiteralPath $OutFile
        if ($state.Mode -eq "download") { throw "simulated download failure" }
    }
    function Get-FileHash([string] $LiteralPath, [string] $Algorithm) {
        if ($Algorithm -ne "SHA256" -or -not (Test-Path -LiteralPath $LiteralPath)) {
            throw "Verify the downloaded compiler with SHA256."
        }
        $hash = if ($state.Mode -eq "checksum") { "incorrect" } else {
            "A549929319F9120716677C685535CA4671E4B937B5FDC87E2585F32D8EB30E8C"
        }
        [pscustomobject]@{ Hash = $hash }
    }
    function Start-Process([string] $FilePath, [string[]] $ArgumentList, [switch] $Wait, [switch] $PassThru) {
        $state.Starts++
        if ($FilePath -ne $state.Setup -or -not $Wait -or -not $PassThru) {
            throw "Wait for the verified compiler installation and inspect its exit code."
        }
        foreach ($flag in @("/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/SP-", "/CURRENTUSER", "/PORTABLE=1", "/NOICONS")) {
            if ($ArgumentList -notcontains $flag) { throw "Missing compiler installation option: $flag" }
        }
        $destination = Split-Path $FilePath
        if ($ArgumentList -notcontains "/DIR=`"$destination`"") { throw "Quote the compiler destination." }
        if ($state.Mode -ne "missing") {
            "fixture" | Set-Content -LiteralPath (Join-Path $destination "ISCC.exe")
        }
        [pscustomobject]@{ ExitCode = $(if ($state.Mode -eq "install") { 7 } else { 0 }) }
    }
    try {
        $env:GITHUB_ENV = Join-Path $Directory "github-env"
        $env:FINGVIBE_ISCC = "previous compiler"
        $destination = Join-Path $Directory "portable compiler"
        $compiler = & $helper -DestinationDirectory $destination
        if ($compiler -ne (Join-Path $destination "ISCC.exe") -or $env:FINGVIBE_ISCC -ne $compiler -or
            (Get-Content -LiteralPath $env:GITHUB_ENV -Raw).Trim() -ne "FINGVIBE_ISCC=$compiler") {
            throw "Publish the verified compiler to both this process and subsequent Actions steps."
        }
        if (Test-Path -LiteralPath $state.Setup) { throw "Remove the compiler download after installation." }
        Assert-Throws { & $helper -DestinationDirectory $destination } "*destination must not already exist*"
        foreach ($case in @(
            @{ Mode = "download"; Pattern = "*simulated download failure*"; Starts = 0 },
            @{ Mode = "checksum"; Pattern = "*SHA-256 mismatch*"; Starts = 0 },
            @{ Mode = "install"; Pattern = "*Installing Inno Setup failed (7)*"; Starts = 1 },
            @{ Mode = "missing"; Pattern = "*compiler not found*"; Starts = 1 }
        )) {
            $state.Mode = $case.Mode
            $state.Starts = 0
            Remove-Item -LiteralPath $env:GITHUB_ENV
            $env:FINGVIBE_ISCC = "previous compiler"
            Assert-Throws { & $helper -DestinationDirectory (Join-Path $Directory $case.Mode) } $case.Pattern
            if ($state.Starts -ne $case.Starts -or $env:FINGVIBE_ISCC -ne "previous compiler" -or
                (Test-Path -LiteralPath $env:GITHUB_ENV) -or (Test-Path -LiteralPath $state.Setup)) {
                throw "Failed compiler setup must not publish success, execute unchecked bytes or retain the download."
            }
            "" | Set-Content -LiteralPath $env:GITHUB_ENV
        }
    } finally {
        $env:FINGVIBE_ISCC = $savedCompiler
        $env:GITHUB_ENV = $savedGithubEnv
    }
}
try {
    $app = Join-Path $fixture "app"
    $output = Join-Path $fixture "output"
    $null = New-Item -ItemType Directory -Path (Join-Path $app "Assets") -Force
    foreach ($path in @("FingVibe.App.exe", "FingVibe.App.dll", "Assets\Scanner.ico")) {
        "fixture" | Set-Content -LiteralPath (Join-Path $app $path)
    }
    Test-InnoSetupInstallation $fixture
    $compiler = Join-Path $fixture "compiler.ps1"
    @'
$options = @{}
foreach ($arg in $args) {
    if ($arg -match '^/D([^=]+)=(.*)$') { $options[$Matches[1]] = $Matches[2] }
}
$manifest = @(Get-Content -LiteralPath $options.OwnershipManifest)
if (($manifest -join '|') -ne 'Assets\Scanner.ico|FingVibe.App.dll|FingVibe.App.exe') {
    throw "Unexpected ownership manifest: $manifest"
}
if ($options.VersionMS -ne 65538 -or $options.VersionLS -ne 196612) {
    throw "Incorrect packed version components."
}
$options | ConvertTo-Json | Set-Content (Join-Path $options.OutputDirectory "compiler-options.json")
"fixture" | Set-Content (Join-Path $options.OutputDirectory "FingVibe-$($options.AppVersion)-win-x64-Setup.exe")
$global:LASTEXITCODE = 0
'@ | Set-Content -LiteralPath $compiler
    $parameters = @{ AppDirectory = $app; OutputDirectory = $output; Version = "1.2.3.4"; CompilerPath = $compiler }
    $installer = & $builder @parameters
    if (-not (Test-Path -LiteralPath $installer)) { throw "Installer output was not returned." }
    if (Test-Path -LiteralPath (Join-Path $app "_fingvibe-files.txt")) {
        throw "Packaging must not modify the ZIP's publish output."
    }
    $defaults = Get-Content -LiteralPath (Join-Path $output "compiler-options.json") -Raw | ConvertFrom-Json
    if ($defaults.PSObject.Properties.Name -contains "Compression" -or $defaults.PSObject.Properties.Name -contains "SolidCompression") {
        throw "Release/PR packaging must keep the script's production compression defaults."
    }
    $savedCompiler = $env:FINGVIBE_ISCC
    try {
        $env:FINGVIBE_ISCC = $compiler
        $null = & $builder -AppDirectory $app -OutputDirectory $output -Version "1.2.3.4"
        $env:FINGVIBE_ISCC = Join-Path $fixture "missing-pinned-compiler.exe"
        Assert-Throws { & $builder -AppDirectory $app -OutputDirectory $output -Version "1.2.3.4" } "*compiler not found*"
        $null = & $builder @parameters
    } finally {
        $env:FINGVIBE_ISCC = $savedCompiler
    }
    $null = & $builder @parameters -FixtureCompression
    $fast = Get-Content -LiteralPath (Join-Path $output "compiler-options.json") -Raw | ConvertFrom-Json
    if ($fast.Compression -ne "none" -or $fast.SolidCompression -ne "no") {
        throw "Test fixtures must request uncompressed, non-solid packaging explicitly."
    }
    Remove-Item -LiteralPath (Join-Path $output "compiler-options.json")
    $script = Get-Content -LiteralPath (Join-Path $PSScriptRoot "..\tools\installer\FingVibe.iss") -Raw
    foreach ($pattern in @('(?m)^#if Ver < EncodeVer\(6,7,4\)', '(?m)^WizardStyle=modern dynamic\s*$',
        '(?m)^SetupIconFile=\{#SourceDirectory\}\\Assets\\Scanner\.ico\s*$')) {
        if ($script -notmatch $pattern) { throw "Installer must require the theme-capable compiler and preserve its app icon: $pattern" }
    }
    foreach ($pattern in @('(?m)^\s*#define Compression "lzma2"\s*$', '(?m)^\s*#define SolidCompression "yes"\s*$',
        '(?m)^Compression=\{#Compression\}\s*$', '(?m)^SolidCompression=\{#SolidCompression\}\s*$')) {
        if ($script -notmatch $pattern) { throw "Installer script must default to LZMA2/solid compression: $pattern" }
    }
    $runSection = [regex]::Match($script, '(?ms)^\[Run\]\s*\r?\n(.*?)(?=^\[|\z)')
    $runEntries = @($runSection.Groups[1].Value -split '\r?\n' | Where-Object { $_.Trim() -and -not $_.TrimStart().StartsWith(';') })
    if (-not $runSection.Success -or $runEntries.Count -ne 1) {
        throw "Installer must have exactly one optional post-install launch entry."
    }
    $run = $runEntries[0]
    foreach ($parameter in @('Filename: "{app}\FingVibe.App.exe"', 'WorkingDir: "{app}"', 'Description: "Start FingVibe"')) {
        if (-not $run.Contains($parameter)) { throw "Installer launch is missing $parameter." }
    }
    $flags = [regex]::Match($run, '(?:^|;)\s*Flags:\s*([^;]+)').Groups[1].Value.Trim() -split '\s+'
    if (@($flags | Sort-Object) -join ' ' -cne 'nowait postinstall skipifsilent') {
        throw "Launch must be checked by default, wait for Finish, never wait for app exit, and skip both silent modes."
    }
    # Published installers never use fixture compression; fixtures are built only into the lifecycle's temporary directory.
    foreach ($workflow in @("ci.yml", "release.yml", "native-validation.yml")) {
        $text = Get-Content -LiteralPath (Join-Path $PSScriptRoot "..\.github\workflows\$workflow") -Raw
        $calls = [regex]::Matches($text, '(?m)^.*New-Installer\.ps1.*$')
        if ($calls.Count -ne 1 -or $calls[0].Value -match 'FixtureCompression' -or $calls[0].Value -notmatch '-OutputDirectory artifacts\\installer') {
            throw "$workflow must build exactly one production-compressed installer into artifacts\installer."
        }
        $setupCalls = [regex]::Matches($text, '(?m)^\s*run: \.\\\.github\\scripts\\Install-InnoSetup\.ps1\s*$')
        if ($setupCalls.Count -ne 1 -or $setupCalls[0].Index -ge $calls[0].Index) {
            throw "$workflow must install the pinned compiler before packaging and lifecycle fixtures."
        }
    }
    $lifecycle = Get-Content -LiteralPath (Join-Path $PSScriptRoot "Installer.Lifecycle.Tests.ps1") -Raw
    $parseErrors = $null
    $lifecycleAst = [Management.Automation.Language.Parser]::ParseInput($lifecycle, [ref]$null, [ref]$parseErrors)
    if ($parseErrors) { throw "Installer lifecycle must parse: $parseErrors" }
    $lookup = $lifecycleAst.FindAll({
        param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and
            $node.Name -in @(
                'Get-InstallerCaption', 'Get-InstallerButton',
                'Get-UninstallerExecutable', 'Resolve-RegisteredUninstaller',
                'New-LifecycleFixtureApp'
            )
    }, $true)
    foreach ($definition in $lookup) { Invoke-Expression $definition.Extent.Text }
    # Inno Setup 6.7 renders "&Next"; keep older "&Next >" captions working.
    foreach ($caption in @('&Next', '&Next >', '&Install', '&Finish')) {
        $button = [pscustomobject]@{ Handle = 1; Text = $caption; ClassName = 'TNewButton'; Visible = $true; Enabled = $true }
        $hidden = [pscustomobject]@{ Handle = 2; Text = $caption; ClassName = 'TNewButton'; Visible = $false; Enabled = $true }
        $disabled = [pscustomobject]@{ Handle = 3; Text = $caption; ClassName = 'TNewButton'; Visible = $true; Enabled = $false }
        $label = [pscustomobject]@{ Handle = 4; Text = $caption; ClassName = 'TNewStaticText'; Visible = $true; Enabled = $true }
        $names = @('Next', 'Install', 'Finish')
        $actual = Get-InstallerButton @($hidden, $disabled, $label, $button) $names
        if ($actual.Handle -ne 1) { throw "Native wizard lookup must select the visible, enabled action by caption and class." }
        if ($null -ne (Get-InstallerButton @($hidden, $disabled, $label) $names)) {
            throw "Hidden, disabled or non-button controls cannot advance the installer."
        }
        Assert-Throws { Get-InstallerButton @($button, $button) $names } '*More than one installer navigation button*'
    }
    $cancel = [pscustomobject]@{ Text = 'Cancel'; ClassName = 'TNewButton'; Visible = $true; Enabled = $true }
    if ($null -ne (Get-InstallerButton @($cancel) @('Next', 'Install', 'Finish'))) {
        throw "The lifecycle must not activate unrelated installer actions."
    }
    $registeredApp = Join-Path $fixture "registered app"
    $outsideApp = Join-Path $fixture "outside app"
    $null = New-Item -ItemType Directory -Path $registeredApp, $outsideApp -Force
    $numberedUninstaller = Join-Path $registeredApp "unins001.exe"
    $outsideUninstaller = Join-Path $outsideApp "unins002.exe"
    "fixture" | Set-Content -LiteralPath $numberedUninstaller
    "fixture" | Set-Content -LiteralPath $outsideUninstaller
    $registrationInfo = [pscustomobject]@{ UninstallString = "`"$numberedUninstaller`" /quiet" }
    if ((Resolve-RegisteredUninstaller $registrationInfo $registeredApp) -ne $numberedUninstaller) {
        throw "Lifecycle uninstall lookup must accept the registered numbered uninstaller and arguments."
    }
    if ((Get-UninstallerExecutable $registrationInfo.UninstallString) -ne $numberedUninstaller) {
        throw "Lifecycle uninstall command parsing must preserve a quoted path."
    }
    Assert-Throws { Resolve-RegisteredUninstaller ([pscustomobject]@{}) $registeredApp } '*UninstallString*'
    Assert-Throws { Resolve-RegisteredUninstaller ([pscustomobject]@{ UninstallString = "not a command" }) $registeredApp } '*Could not parse*'
    Assert-Throws { Resolve-RegisteredUninstaller ([pscustomobject]@{ UninstallString = "`"$outsideUninstaller`"" }) $registeredApp } '*outside*'
    Assert-Throws { Resolve-RegisteredUninstaller ([pscustomobject]@{ UninstallString = "`"$registeredApp\setup.exe`"" }) $registeredApp } '*Inno Setup uninstaller*'
    if ($lifecycle -match 'unins000\.exe') {
        throw "Lifecycle orchestration must not hardcode Inno's first uninstaller filename."
    }
    $invokeCalls = [regex]::Matches($lifecycle, '(?m)^\s*Invoke-Installer\b.*$')
    if ($invokeCalls.Count -eq 0) { throw "Lifecycle must use the explicit installer operation helper." }
    foreach ($call in $invokeCalls) {
        if ($call.Value -notmatch '-Operation\s+(Install|Uninstall)') {
            throw "Every lifecycle installer invocation must identify its operation: $call"
        }
    }
    foreach ($pattern in @('/SECONDPHASE=', 'Log closed', 'Get-InnoSecondPhaseProcesses')) {
        if (-not $lifecycle.Contains($pattern)) {
            throw "Uninstall synchronization is missing $pattern."
        }
    }
    $launchFixture = New-LifecycleFixtureApp $app (Join-Path $fixture "launch fixture")
    foreach ($required in @("FingVibe.App.exe", "FingVibe.App.dll", "Assets\Scanner.ico")) {
        if (-not (Test-Path -LiteralPath (Join-Path $launchFixture $required) -PathType Leaf)) {
            throw "Lifecycle launch fixture is missing $required."
        }
    }
    $fixtureCalls = [regex]::Matches($lifecycle, '(?m)^.*& \$builder .*$')
    if ($fixtureCalls.Count -ne 1 -or $fixtureCalls[0].Value -notmatch '-OutputDirectory \$fixture -FixtureCompression') {
        throw "Lifecycle fixtures must use fixture compression and the disposable fixture directory only."
    }
    $family = [regex]::Match($lifecycle, '(?m)^\$FeatureFamily = "(\d+\.\d+)"\s*$')
    $release = Get-Content -LiteralPath (Join-Path $PSScriptRoot "..\.github\workflows\release.yml") -Raw
    if (-not $family.Success -or $release -notmatch ('"number=' + [regex]::Escape($family.Groups[1].Value) + '\.\$\{\{ github\.run_number \}\}"')) {
        throw "The lifecycle feature family must match the release version family."
    }
    if ([regex]::Matches($lifecycle, '"\d+\.\d+"').Count -ne 1) {
        throw "Fixture versions must derive from the single feature-family definition."
    }
    Assert-Throws { & $builder @parameters -Version "1.2" } "*three or four*"
    Assert-Throws { & $builder @parameters -Version "1.2.65536" } "*must not exceed*"
    Assert-Throws { & $builder @parameters -CompilerPath (Join-Path $fixture "missing.exe") } "*compiler not found*"
    Assert-Throws { & $builder @parameters -OutputDirectory (Join-Path $app "setup") } "*outside*"
    "reserved" | Set-Content -LiteralPath (Join-Path $app "_fingvibe-files.txt")
    Assert-Throws { & $builder @parameters } "*reserved*"
    Remove-Item -LiteralPath (Join-Path $app "_fingvibe-files.txt")
    Remove-Item -LiteralPath (Join-Path $app "Assets\Scanner.ico")
    Assert-Throws { & $builder @parameters } "*missing Assets*"
    "throw 'simulated compiler failure'" | Set-Content -LiteralPath $compiler
    "icon" | Set-Content -LiteralPath (Join-Path $app "Assets\Scanner.ico")
    Assert-Throws { & $builder @parameters } "*simulated compiler failure*"
    '$global:LASTEXITCODE = 12' | Set-Content -LiteralPath $compiler
    Assert-Throws { & $builder @parameters } "*exit code 12*"
    "stale output" | Set-Content -LiteralPath $installer
    '$global:LASTEXITCODE = 0' | Set-Content -LiteralPath $compiler
    Assert-Throws { & $builder @parameters } "*did not produce*"

    $handoffScript = Join-Path $PSScriptRoot "..\src\FingVibe.App\Assets\InstallUpdateHandoff.ps1"
    $appProject = Get-Content -LiteralPath (Join-Path $PSScriptRoot "..\src\FingVibe.App\FingVibe.App.csproj") -Raw
    if ($appProject -notmatch '<Content Include="Assets\\InstallUpdateHandoff\.ps1">') {
        throw "Published FingVibe output must contain the update handoff helper."
    }
    $updateActionsSource = Get-Content -LiteralPath (
        Join-Path $PSScriptRoot "..\src\FingVibe.App\Updates\ReleaseUpdateActions.cs") -Raw
    if ($updateActionsSource -notmatch '-EncodedCommand' -or
        $updateActionsSource -match '-ExecutionPolicy' -or
        $updateActionsSource -match '"-File"') {
        throw "Helper startup must use Restricted-policy-compatible encoded commands without bypassing execution policy."
    }
    $policyCommand = [Convert]::ToBase64String(
        [Text.Encoding]::Unicode.GetBytes("Write-Output 'handoff-policy-ok'"))
    $policyOutput = & (Join-Path $env:SystemRoot "System32\WindowsPowerShell\v1.0\powershell.exe") `
        -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Restricted -EncodedCommand $policyCommand
    if ($LASTEXITCODE -ne 0 -or ($policyOutput -join '') -notmatch 'handoff-policy-ok') {
        throw "The selected helper launch mode must execute under Restricted policy."
    }
    . $handoffScript
    $handoffInstaller = Join-Path $fixture "FingVibe-1.2.130-win-x64-Setup.exe"
    "verified installer bytes" | Set-Content -LiteralPath $handoffInstaller -Encoding ASCII
    "[ZoneTransfer]`r`nZoneId=3`r`n" | Set-Content -LiteralPath "${handoffInstaller}:Zone.Identifier"
    $hash = (Get-FileHash -LiteralPath $handoffInstaller -Algorithm SHA256).Hash
    $handoffRecordPath = Join-Path $fixture "install-handoff.json"
    $latestHandoffRecordPath = Join-Path $fixture "latest-install-handoff.json"
    $originalInstallerBytes = [IO.File]::ReadAllBytes($handoffInstaller)
    $handoffRecord = [pscustomobject]@{
        schema = 1
        attemptId = [guid]::NewGuid().ToString("N")
        state = "requested"
        requestedUtc = "2026-11-16T12:00:00Z"
        originProcessId = 100
        originProcessStartedUtc = "2026-11-16T11:59:00Z"
        originExecutablePath = Join-Path $app "FingVibe.App.exe"
        recordPath = $handoffRecordPath
        helperProcessId = $null
        helperProcessStartedUtc = $null
        installerPath = $handoffInstaller
        installerSize = ([IO.FileInfo]::new($handoffInstaller)).Length
        installerSha256 = $hash
        expectedZoneId = 3
        expectedVersion = "1.2.130"
        installationDirectory = $app
        relaunchRequested = $false
        relaunchExecutablePath = Join-Path $app "FingVibe.App.exe"
        installerLogPath = Join-Path $fixture "handoff-installer.log"
        latestRecordPath = $latestHandoffRecordPath
        installerProcessId = $null
        installerProcessStartedUtc = $null
        outcome = $null
    }
    Save-UpdateInstallRecord $handoffRecord $latestHandoffRecordPath
    Save-UpdateInstallRecord $handoffRecord $handoffRecordPath
    Assert-UpdateInstaller $handoffRecord
    & {
        param($InstallationDirectory)
        $registeredVersionText = "1.2.130"
        $registeredDirectory = $InstallationDirectory
        $markerLs = 130 -shl 16
        function Get-ItemProperty {
            param($LiteralPath)
            if ($LiteralPath -like "*Uninstall*") {
                return [pscustomobject]@{ InstallLocation = $registeredDirectory; DisplayVersion = $registeredVersionText }
            }
            [pscustomobject]@{ VersionMS = ((1 -shl 16) -bor 2); VersionLS = $markerLs }
        }
        function Test-Path { param($LiteralPath, $PathType) return $true }
        $record = [pscustomobject]@{ expectedVersion = "1.2.130.0"; installationDirectory = $InstallationDirectory }
        Assert-InstalledUpdate $record
        $registeredVersionText = "1.2.130.0"
        $record.expectedVersion = "1.2.130"
        Assert-InstalledUpdate $record
        foreach ($invalid in @("1.2.129", "1.2.130.1", "invalid")) {
            $registeredVersionText = $invalid
            Assert-Throws { Assert-InstalledUpdate $record } "*installed FingVibe version is not the confirmed update*"
        }
        $registeredVersionText = "1.2.130"
        $markerLs = 129 -shl 16
        Assert-Throws { Assert-InstalledUpdate $record } "*ownership marker does not match*"
        $markerLs = 130 -shl 16
        $registeredDirectory = Join-Path $InstallationDirectory "other"
        Assert-Throws { Assert-InstalledUpdate $record } "*expected FingVibe installation directory*"
    } $app
    $tamperedInstallerBytes = [byte[]] $originalInstallerBytes.Clone()
    $tamperedInstallerBytes[0] = [byte] (($tamperedInstallerBytes[0] + 1) % 256)
    [IO.File]::WriteAllBytes($handoffInstaller, $tamperedInstallerBytes)
    Assert-Throws { Assert-UpdateInstaller $handoffRecord } "*hash changed*"
    [IO.File]::WriteAllBytes($handoffInstaller, $originalInstallerBytes)
    "[ZoneTransfer]`r`nZoneId=0`r`n" | Set-Content -LiteralPath "${handoffInstaller}:Zone.Identifier"
    Assert-Throws { Assert-UpdateInstaller $handoffRecord } "*security marking changed*"
    "[ZoneTransfer]`r`nZoneId=3`r`n" | Set-Content -LiteralPath "${handoffInstaller}:Zone.Identifier"

    $handoffSource = Get-Content -LiteralPath $handoffScript -Raw
    if ($handoffSource -notmatch '/LOG=`"') {
        throw "The Inno Setup log argument must quote paths so profile directories with spaces survive."
    }

    $originStarted = [DateTimeOffset]::Parse("2026-11-16T11:59:00Z")
    $script:originChecks = 0
    Wait-SourceProcessExit -ProcessId 100 -StartedUtc $originStarted -TimeoutSeconds 1 -GetProcessState {
        param($Id)
        $script:originChecks++
        if ($script:originChecks -eq 1) {
            return [pscustomobject]@{ StartedUtc = $originStarted }
        }
    }
    if ($script:originChecks -ne 2) { throw "The handoff must observe the originating process exit." }
    $script:originChecks = 0
    Wait-SourceProcessExit -ProcessId 100 -StartedUtc $originStarted -TimeoutSeconds 1 -GetProcessState {
        param($Id)
        $script:originChecks++
        [pscustomobject]@{ StartedUtc = $originStarted.AddSeconds(10) }
    }
    if ($script:originChecks -ne 1) { throw "A reused process id must not be mistaken for the originating app." }
    Assert-Throws {
        Wait-SourceProcessExit -ProcessId 100 -StartedUtc $originStarted -TimeoutSeconds 1 -GetProcessState {
            param($Id)
            [pscustomobject]@{ StartedUtc = $originStarted }
        }
    } "*did not exit within 1 seconds*"

    $script:handoffWaits = 0
    $script:handoffRelaunches = 0
    $verified = Invoke-UpdateInstallHandoff -RecordPath $handoffRecordPath `
        -WaitForOriginExit { param($Record) $script:handoffWaits++ } `
        -VerifyInstaller { param($Record) } `
        -RunInstaller { param($Record) 0 } `
        -VerifyInstallation { param($Record) } `
        -StartRelaunch { param($Record) $script:handoffRelaunches++; 4321 }
    if ($verified.state -ne "succeeded" -or $script:handoffWaits -ne 1 -or $script:handoffRelaunches -ne 0) {
        throw "No-relaunch handoff must wait, install and finish without starting FingVibe."
    }
    $latest = Get-Content -LiteralPath $latestHandoffRecordPath -Raw | ConvertFrom-Json
    if ($latest.state -ne "succeeded" -or $latest.attemptId -ne $verified.attemptId) {
        throw "The latest handoff index must reflect only the matching completed attempt."
    }
    $handoffRecord.state = "requested"
    $handoffRecord.outcome = $null
    $handoffRecord.relaunchRequested = $true
    Save-UpdateInstallRecord $handoffRecord $handoffRecordPath
    $verified = Invoke-UpdateInstallHandoff -RecordPath $handoffRecordPath `
        -WaitForOriginExit { param($Record) } `
        -VerifyInstaller { param($Record) } `
        -RunInstaller { param($Record) 0 } `
        -VerifyInstallation { param($Record) } `
        -StartRelaunch { param($Record) $script:handoffRelaunches++; 9876 }
    if (-not $verified.outcome.relaunchStarted -or $verified.outcome.relaunchProcessId -ne 9876 -or
        $script:handoffRelaunches -ne 1) {
        throw "Relaunch mode must start the verified installation and record its process identity."
    }
    $handoffRecord.state = "requested"
    $handoffRecord.outcome = $null
    Save-UpdateInstallRecord $handoffRecord $handoffRecordPath
    $verified = Invoke-UpdateInstallHandoff -RecordPath $handoffRecordPath `
        -WaitForOriginExit { param($Record) } `
        -VerifyInstaller { param($Record) } `
        -RunInstaller { param($Record) 0 } `
        -VerifyInstallation { param($Record) } `
        -StartRelaunch { param($Record) throw "Controlled relaunch failure" }
    if ($verified.state -ne "succeeded" -or $verified.outcome.relaunchStarted -or
        $verified.outcome.installerExitCode -ne 0 -or
        $verified.outcome.error -notlike "*Installation was verified*Controlled relaunch failure*") {
        throw "Relaunch failure must preserve verified installation success and explicit reopening failure."
    }
    $handoffRecord.state = "requested"
    $handoffRecord.outcome = $null
    Save-UpdateInstallRecord $handoffRecord $handoffRecordPath
    Assert-Throws {
        Invoke-UpdateInstallHandoff -RecordPath $handoffRecordPath `
            -WaitForOriginExit { param($Record) } `
            -VerifyInstaller { param($Record) } `
            -RunInstaller { param($Record) 0 } `
            -VerifyInstallation { param($Record) throw "Controlled post-install verification failure" } `
            -StartRelaunch { param($Record) throw "Must not reopen an unverified installation" }
    } "*Controlled post-install verification failure*"
    $unverified = Get-Content -LiteralPath $handoffRecordPath -Raw | ConvertFrom-Json
    if ($unverified.state -ne "failed" -or $unverified.outcome.relaunchStarted -or
        $unverified.outcome.error -notlike "*Controlled post-install verification failure*") {
        throw "Post-install verification failure must remain a failed update and must not reopen FingVibe."
    }
    $handoffRecord.state = "requested"
    $handoffRecord.outcome = $null
    Save-UpdateInstallRecord $handoffRecord $handoffRecordPath
    Assert-Throws {
        Invoke-UpdateInstallHandoff -RecordPath $handoffRecordPath `
            -WaitForOriginExit { param($Record) } `
            -VerifyInstaller { param($Record) } `
            -RunInstaller { param($Record) 7 } `
            -VerifyInstallation { param($Record) throw "Installer failure must skip post-install verification." } `
            -StartRelaunch { param($Record) throw "Installer failure must not relaunch." }
    } "*exited with code 7*"
    $failed = Get-Content -LiteralPath $handoffRecordPath -Raw | ConvertFrom-Json
    if ($failed.state -ne "failed" -or $failed.outcome.installerExitCode -ne 7 -or $failed.outcome.relaunchStarted) {
        throw "Installer failure must be durable and must retain its exit code without relaunching."
    }
} finally {
    if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture -Recurse -Force }
}
Write-Host "Installer packaging script tests passed."
