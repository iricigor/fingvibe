using System.Diagnostics;
using System.Net.NetworkInformation;
using FingVibe.Core.Models;
using FingVibe.Core.Networking;
using FingVibe.Core.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace FingVibe.App;

public sealed partial class MainWindow : IScanExecutionSteps
{
    private readonly LanScannerService _scanner = IsUiReview
        ? new LanScannerService(timeoutMilliseconds: 100, maximumConcurrency: 1)
        : new LanScannerService();
    private readonly ScanExecution _scanExecution;
    private readonly PeriodicScanScheduler _periodicScans;
    private CancellationTokenSource? _scanCancellation;
    private bool _isScanning;
    // The quick phase finished: Scan LAN is available while the slow phase continues under a preemptible lease.
    private bool _scanQuickPhaseDone;
    private bool _restoreScanActionFocus;
    private ScanTrigger _scanTrigger;
    private bool _scanCancelledByUser;
    private string? _scanMessage;
    private string? _discoveryMessage;
    private string _retainedResultsMessage = string.Empty;
    private DeviceInventoryData? _scanDiscoveryBaseline;
    private bool _initialResultsPublished;
    private readonly Stopwatch _scanElapsed = new();
    private readonly DispatcherTimer _scanElapsedTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _scanElapsedInitialized;
    private string? _scanProgressBase;
    private string? _scanProgressMessage;
    private string? _scanProgressDetail;

    private string ScanProgressPrefix => _scanTrigger == ScanTrigger.Scheduled ? "Scheduled scan · " : string.Empty;

    // The elapsed timer may refresh only the progress text it composed itself; cancellation, failure and
    // save messages that later replace _scanMessage are never overwritten.
    private bool IsScanProgressShown => _isScanning && _scanProgressMessage is not null
        && string.Equals(_scanMessage, _scanProgressMessage, StringComparison.Ordinal);

    private void UpdateScanStatus()
    {
        if (DevicesPage is null)
        {
            return;
        }

        var network = NetworkPicker.SelectedItem as LanNetwork;
        var context = _displayedScan is { } scan
            ? $"{scan.Freshness(DateTimeOffset.UtcNow)} · {scan.Subnet}"
            : network is null ? "Connect to a LAN to scan" : "Ready for your first scan";
        if (PeriodicScanHeaderSummary() is { } schedule)
        {
            context += $" · {schedule}";
        }
        var targetWarning = _displayedScan is { } displayed && displayed.Subnet != network?.Cidr
            ? $"These results are not for the selected scan target ({network?.Cidr ?? "none"})."
            : null;
        ScanFreshnessText.Text = context;
        var foregroundScan = _isScanning && !_scanQuickPhaseDone;
        ScanButton.Visibility = foregroundScan ? Visibility.Collapsed : Visibility.Visible;
        ScanButton.IsEnabled = !foregroundScan && network is not null;
        ScanNetworkMenuButton.IsEnabled = !foregroundScan;
        CancelButtonLabel.Text = $"Stop scan · {(int)_scanElapsed.Elapsed.TotalMinutes}:{_scanElapsed.Elapsed.Seconds:00}";
        var scanHelp = _startupScanReminderText is { } reminder ? $"{context}\n{reminder}" : context;
        ToolTipService.SetToolTip(ScanButton, $"Scan LAN · {scanHelp}");
        AutomationProperties.SetHelpText(ScanButton, scanHelp);
        AutomationProperties.SetHelpText(ScanNetworkMenuButton, context);
        ToolTipService.SetToolTip(ScanNetworkMenuButton, $"Choose scan network\n{context}");
        var status = string.Join(" · ", new[] { IsScanProgressShown ? null : _scanMessage, _snapshotError, _inventoryError, _backupError, _discoveryMessage, _windowsNotificationMessage, targetWarning }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        ScanStatusText.Text = status;
        ScanStatusText.Visibility = string.IsNullOrWhiteSpace(status) ? Visibility.Collapsed : Visibility.Visible;
        var detail = IsScanProgressShown ? _scanProgressDetail : null;
        ToolTipService.SetToolTip(ScanStatusText, detail);
        AutomationProperties.SetHelpText(ScanStatusText, detail ?? string.Empty);
        var progress = IsScanProgressShown ? _scanProgressMessage : null;
        var actionDetail = progress is not null ? $"{progress}\n{detail}" : _scanMessage ?? "Stop scan";
        ToolTipService.SetToolTip(CancelButton, $"Stop scan\n{actionDetail}");
        AutomationProperties.SetHelpText(CancelButton, actionDetail);
        OverviewPage.ShowScanProgress(progress, detail);
        DevicesPage.ShowScanProgress(progress, detail);
        ScanMessages.IsOpen = !string.IsNullOrWhiteSpace(status);
        ScanMessages.Visibility = ScanMessages.IsOpen ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowScanProgressMessage(string message, LanScanProgress progress)
    {
        _scanProgressBase = message;
        _scanProgressDetail = ScanProgressPresentation.Detail(progress);
        RefreshScanProgressMessage();
    }

    private void RefreshScanProgressMessage() =>
        _scanMessage = _scanProgressMessage =
            $"{_scanProgressBase} · {ScanProgressPresentation.Elapsed(_scanElapsed.Elapsed)}";

    private void StartScanElapsed()
    {
        if (!_scanElapsedInitialized)
        {
            _scanElapsedTimer.Tick += (_, _) =>
            {
                if (!IsScanProgressShown) return;
                RefreshScanProgressMessage();
                UpdateScanStatus();
            };
            Closed += (_, _) => StopScanElapsed();
            _scanElapsedInitialized = true;
        }

        _scanElapsed.Restart();
        _scanElapsedTimer.Start();
    }

    private void StopScanElapsed()
    {
        _scanElapsedTimer.Stop();
        _scanElapsed.Stop();
        _scanProgressBase = _scanProgressMessage = _scanProgressDetail = null;
    }

    private async void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        if (NetworkPicker.SelectedItem is not LanNetwork network)
        {
            return;
        }

        try
        {
            if (_networkActivityCoordinator.ActiveKind is null or NetworkActivityKind.NetworkHealthMonitor
                || _networkActivityCoordinator.IsPreemptible)
                network = RefreshScanNetwork(network);
        }
        catch (Exception exception) when (exception is NetworkInformationException or InvalidOperationException)
        {
            _scanMessage = $"Unable to scan the selected LAN: {exception.Message}";
            UpdateScanStatus();
            return;
        }
        var outcome = await _scanExecution.RunAsync(new ScanRequest(ScanTrigger.Manual, network));
        if (outcome.Status == ScanRunStatus.Busy)
        {
            _scanMessage = outcome.BlockingActivity == NetworkActivityKind.InternetSpeedTest
                ? "A Cloudflare speed test is active or stopping. Wait for it to finish before starting a LAN scan."
                : "Another network measurement is in progress. Wait for it to finish before retrying.";
            UpdateScanStatus();
        }
    }

    // Scheduled requests share the manual scan path and always target the currently selected LAN. Outside UI
    // review they first confirm that the adapter still reports that subnet, so a disconnected LAN is retried
    // with backoff instead of being scanned and reported as empty.
    private Task<ScanRunOutcome> RunScheduledScanAsync(CancellationToken cancellationToken)
    {
        if (NetworkPicker.SelectedItem is not LanNetwork network)
        {
            return Task.FromResult(new ScanRunOutcome(ScanRunStatus.Unavailable) { Message = "No LAN is selected." });
        }

        if (_networkActivityCoordinator.ActiveKind is null or NetworkActivityKind.NetworkHealthMonitor
            || _networkActivityCoordinator.IsPreemptible)
        {
            try
            {
                network = RefreshScanNetwork(network);
            }
            catch (Exception exception) when (exception is NetworkInformationException or InvalidOperationException)
            {
                return Task.FromResult(new ScanRunOutcome(ScanRunStatus.Unavailable)
                {
                    Message = $"The selected LAN is unavailable: {exception.Message}"
                });
            }
        }

        return _scanExecution.RunAsync(new ScanRequest(ScanTrigger.Scheduled, network), cancellationToken);
    }

    private LanNetwork RefreshScanNetwork(LanNetwork selected)
    {
        if (IsUiReview) return selected;
        var available = _networkDiscovery.GetAvailableNetworks();
        LanNetwork current;
        try
        {
            current = NetworkDiscoveryService.RefreshSelectedNetwork(available, selected);
        }
        catch (InvalidOperationException)
        {
            NetworkPicker.ItemsSource = available;
            NetworkPicker.SelectedItem = null;
            throw;
        }
        if (current != selected)
        {
            NetworkPicker.ItemsSource = available;
            NetworkPicker.SelectedItem = current;
        }
        return current;
    }

    void IScanExecutionSteps.BeginScan(ScanRequest request, CancellationTokenSource cancellation)
    {
        var focusScanAction = ScanButton.FocusState != FocusState.Unfocused;
        _isScanning = true;
        _scanQuickPhaseDone = false;
        StopStartupScanReminder();
        _overviewRunAllowsPositiveState = false;
        _scanTrigger = request.Trigger;
        _scanCancelledByUser = false;
        _initialResultsPublished = false;
        _scanDiscoveryBaseline = _persistedInventory;
        RetainInventoryEvidence();
        ToolsPage.InvalidateImportAnalysis("A scan started. Wait for it to finish and analyze again.");
        DevicesPage.SetInteractionsEnabled(false);
        UpdateEmptyState();
        ScanButton.IsEnabled = false;
        NetworkPicker.IsEnabled = false;
        ScanNetworkMenuButton.Flyout.Hide();
        CancelButton.IsEnabled = true;
        CancelButton.Visibility = Visibility.Visible;
        ScanProgressArea.Visibility = Visibility.Visible;
        _scanCancellation = cancellation;

        var total = SubnetCalculator.GetUsableHostCount(request.Network.PrefixLength);
        ScanProgressBar.Maximum = total;
        ScanProgressBar.Value = 0;
        StartScanPulse();
        StartScanElapsed();
        _retainedResultsMessage = _displayedScan is not null
            ? " · Displaying retained results; unresolved statuses are from the previous scan" : string.Empty;
        var initialProgress = new LanScanProgress(LanScanPhase.FirstPass, 0, total);
        ShowScanProgressMessage($"{ScanProgressPrefix}{ScanProgressPresentation.Message(initialProgress)}{_retainedResultsMessage}",
            initialProgress);
        UpdateScanStatus();
        if (focusScanAction) CancelButton.Focus(FocusState.Programmatic);
        _discoveryMessage = null;
    }

    string? IScanExecutionSteps.CaptureNetworkIdentity(LanNetwork network) => GetScanNetworkIdentity(network);

    Task<IReadOnlyList<ScanResult>> IScanExecutionSteps.ScanAsync(ScanRequest request, CancellationToken cancellationToken) =>
        ScanWithCheckpointsAsync(request, null, cancellationToken);

    Task<IReadOnlyList<ScanResult>> IScanExecutionSteps.ScanAsync(ScanRequest request,
        Func<IReadOnlyList<ScanResult>, ScanCheckpointState, Task> checkpoint, CancellationToken cancellationToken) =>
        ScanWithCheckpointsAsync(request, checkpoint, cancellationToken);

    Task<IReadOnlyList<ScanResult>> IScanExecutionSteps.ScanAsync(ScanRequest request, ScanCallbacks callbacks,
        CancellationToken cancellationToken) =>
        ScanWithCheckpointsAsync(request, callbacks.Checkpoint, cancellationToken, callbacks);

    void IScanExecutionSteps.QuickPhaseCompleted(ScanRequest request)
    {
        var restoreFocus = CancelButton.FocusState != FocusState.Unfocused;
        _scanQuickPhaseDone = true;
        NetworkPicker.IsEnabled = true;
        CancelButton.IsEnabled = false;
        CancelButton.Visibility = Visibility.Collapsed;
        // The border measures foreground progress only; background status stays in the page stage text.
        ScanProgressArea.Visibility = Visibility.Collapsed;
        StopScanPulse();
        UpdateScanStatus();
        if (restoreFocus && ScanButton.Visibility == Visibility.Visible) ScanButton.Focus(FocusState.Programmatic);
    }

    async Task IScanExecutionSteps.SaveMeasurementsAsync(ScanRequest request, Guid scanId, ScanMeasurements measurements)
    {
        if (IsUiReview && string.IsNullOrEmpty(ReviewInventoryPath)) return;
        try
        {
            await _inventoryStore.SaveScanMeasurementsAsync(scanId, request.Network.Cidr, request.Trigger.ToString(),
                DateTimeOffset.UtcNow, measurements);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            // A checkpoint or inventory error from the same storage failure stays the primary visible message.
            _inventoryError ??= $"Scan measurements could not be saved: {exception.Message}";
        }
    }

    // Addresses with saved observations on this subnet get the quick ARP/retry and spaced sleep retries.
    private IReadOnlySet<System.Net.IPAddress> KnownScanAddresses(LanNetwork network)
    {
        var data = CurrentDeviceData;
        var addresses = data.Devices.Values.SelectMany(device => device.Observations)
            .Where(item => item.Subnet == network.Cidr).Select(item => item.Address)
            .Concat(data.LatestScan is { } latest && latest.Subnet == network.Cidr
                ? latest.Results.Where(result => result.Status == HostStatus.Alive).Select(result => result.AddressText)
                : []);
        return addresses.Select(text => System.Net.IPAddress.TryParse(text, out var address) ? address : null)
            .OfType<System.Net.IPAddress>().ToHashSet();
    }

    private async Task<IReadOnlyList<ScanResult>> ScanWithCheckpointsAsync(ScanRequest request,
        Func<IReadOnlyList<ScanResult>, ScanCheckpointState, Task>? checkpoint, CancellationToken cancellationToken,
        ScanCallbacks? callbacks = null)
    {
        var network = request.Network;
        var total = SubnetCalculator.GetUsableHostCount(network.PrefixLength);
        var retainedResults = _retainedResultsMessage;
        var resultProgress = new ScanResultBuffer();
        var cancellation = _scanCancellation;
        var scanProgress = new Progress<LanScanProgress>(progress =>
        {
            if (!_isScanning || _scanCancellation != cancellation || cancellationToken.IsCancellationRequested
                || _initialResultsPublished && _currentScanSnapshot?.State != ScanCheckpointState.Pending)
            {
                return;
            }
            PresentScanProgress(progress, retainedResults);
        });

        // The disposable UI test holds only its refresh until it has observed retained results.
        if (IsUiReview && Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_SCAN_HOLD") is { Length: > 0 } holdPath)
        {
            var fixturePath = holdPath + ".progress";
            if (File.Exists(holdPath) && File.Exists(fixturePath))
            {
                var fixture = System.Text.Json.JsonSerializer.Deserialize<ScanProgress>(File.ReadAllText(fixturePath));
                if (fixture.Total <= 0 || fixture.Completed < 0 || fixture.Completed > fixture.Total)
                    throw new InvalidOperationException("The UI-review progress fixture is invalid.");
                PresentScanProgress(new LanScanProgress(LanScanPhase.FirstPass, fixture.Completed, fixture.Total), retainedResults);
            }
            var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
            while (File.Exists(holdPath))
            {
                if (DateTimeOffset.UtcNow >= deadline)
                    throw new InvalidOperationException("The UI-review scan hold was not released within 30 seconds.");
                await Task.Delay(50, cancellationToken);
            }
            PresentScanProgress(new LanScanProgress(LanScanPhase.FirstPass, 0, total), retainedResults);
        }
        if (IsUiReview && Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_SCAN_RESULTS") is { Length: > 0 } completedFixturePath)
        {
            var fixtureStore = new ScanSnapshotStore(completedFixturePath);
            var fixture = await fixtureStore.LoadAsync(cancellationToken)
                ?? throw new InvalidOperationException("The UI-review completed-scan fixture is missing.");
            if (checkpoint is not null
                && Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_CHECKPOINT_HOLD") is { Length: > 0 } checkpointHold)
            {
                await checkpoint(fixture.Results, ScanCheckpointState.Pending);
                if (callbacks is not null) await callbacks.QuickPhaseCompleted();
                PresentScanProgress(new LanScanProgress(LanScanPhase.Background, 0, 1), retainedResults);
                var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
                while (File.Exists(checkpointHold))
                {
                    if (DateTimeOffset.UtcNow >= deadline)
                        throw new InvalidOperationException("The UI-review checkpoint hold was not released within 30 seconds.");
                    await Task.Delay(50, cancellationToken);
                }
                fixture = await fixtureStore.LoadAsync(cancellationToken)
                    ?? throw new InvalidOperationException("The UI-review final checkpoint fixture is missing.");
                await checkpoint(fixture.Results, ScanCheckpointState.Complete);
            }
            return fixture.Results;
        }

        await _scanner.ScanAsync(network, resultProgress, scanProgress, cancellationToken,
            checkpoint is null ? null : (results, state) => checkpoint(PrepareScannerResults(results), state),
            KnownScanAddresses(network),
            // Real UI-review loopback scans keep Scan LAN unavailable until completion, because native suites treat an
            // enabled Scan LAN as a finished scan; the checkpoint-hold fixture above exercises the handoff instead.
            IsUiReview ? null : callbacks?.QuickPhaseCompleted, callbacks?.Measurements);
        return PrepareScannerResults(resultProgress.Results);
    }

    private static IReadOnlyList<ScanResult> PrepareScannerResults(IReadOnlyList<ScanResult> results) =>
        results.Select(result => IsUiReview && System.Net.IPAddress.IsLoopback(result.Address)
            ? result with { MacAddress = System.Net.NetworkInformation.PhysicalAddress.Parse("020000000001") }
            : result).ToArray();

    Task<ScanSaveResult> IScanExecutionSteps.SaveCheckpointAsync(ScanRequest request, ScanSnapshot snapshot) =>
        SaveScanCheckpointAsync(snapshot);

    async Task<ScanSaveResult> IScanExecutionSteps.SaveAsync(
        ScanRequest request, IReadOnlyList<ScanResult> results, string? networkId, bool networkChanged, TimeSpan duration)
    {
        if (networkChanged)
            _inventoryError = "The Windows network profile changed during this scan. Observations are unscoped and no devices are marked Offline.";
        var saved = await SaveCompletedScanAsync(request.Network, results, networkId, duration);
        _scanMessage = null;
        if (networkId is null)
            _discoveryMessage = "New-device alerts and baseline establishment are disabled for this scan because network identity is unavailable.";
        return saved;
    }

    void IScanExecutionSteps.EndScan(ScanRequest request, ScanRunOutcome outcome)
    {
        _overviewRunAllowsPositiveState = outcome.Status == ScanRunStatus.Completed;
        if (outcome.Status == ScanRunStatus.Completed) _backupScheduler?.Schedule();
        if (_initialResultsPublished && _currentScanSnapshot is { State: ScanCheckpointState.Pending } pending)
        {
            // A failed incomplete-state write still leaves a durable Pending checkpoint, never a running scan.
            _currentScanSnapshot = pending with { State = ScanCheckpointState.Incomplete };
            _displayedScan = new OverviewScanContext(pending.Subnet, pending.CompletedAt, ScanDisplayStatus.Incomplete);
            RetainInventoryEvidence();
        }
        var scheduled = request.Trigger == ScanTrigger.Scheduled;
        if (outcome.Status == ScanRunStatus.Cancelled && outcome.QuickPhaseCompleted)
            _scanMessage = $"Background checks for {request.Network.Cidr} stopped · unconfirmed devices keep their saved status";
        else if (outcome.Status == ScanRunStatus.Cancelled)
            _scanMessage = !scheduled
                ? $"Scan of {request.Network.Cidr} cancelled{_retainedResultsMessage}"
                : _scanCancelledByUser
                    ? $"Scheduled scan of {request.Network.Cidr} cancelled{_retainedResultsMessage}"
                    : $"Scheduled scan of {request.Network.Cidr} stopped{_retainedResultsMessage}";
        else if (outcome.Status == ScanRunStatus.SaveFailed)
            _scanMessage = $"Scan persistence failed: {outcome.Message}";
        else if (outcome.Status == ScanRunStatus.Failed)
            _scanMessage = scheduled
                ? $"Unable to complete scheduled scan of {request.Network.Cidr}: {outcome.Message}{_retainedResultsMessage}"
                : $"Unable to scan {request.Network.Cidr}: {outcome.Message}{_retainedResultsMessage}";

        var restoreFocus = _restoreScanActionFocus || CancelButton.FocusState != FocusState.Unfocused;
        _restoreScanActionFocus = false;
        _isScanning = false;
        _scanQuickPhaseDone = false;
        foreach (var row in _allResults) row.SetPendingConfirmation(null);
        _scanDiscoveryBaseline = null;
        DevicesPage.SetInteractionsEnabled(true);
        UpdateEmptyState();
        UpdatePeopleRoomsPages();
        _scanCancellation = null;
        NetworkPicker.IsEnabled = true;
        CancelButton.IsEnabled = false;
        CancelButton.Visibility = Visibility.Collapsed;
        ScanProgressArea.Visibility = Visibility.Collapsed;
        StopScanPulse();
        StopScanElapsed();
        UpdateScanStatus();
        if (restoreFocus && ScanButton.Visibility == Visibility.Visible
            && ScanActions.Visibility == Visibility.Visible)
            ScanButton.Focus(FocusState.Programmatic);
        if (outcome.Discoveries.Count > 0) PresentDiscoveries(outcome.Discoveries);
    }

    private void PresentScanProgress(LanScanProgress progress, string retainedResults)
    {
        ScanProgressBar.Maximum = progress.Total;
        ScanProgressBar.Value = progress.Completed;
        ShowScanProgressMessage(_initialResultsPublished
            ? $"{ScanProgressPrefix}Initial results shown · {ScanProgressPresentation.Message(progress)} · Unresolved statuses retained from the previous scan"
            : $"{ScanProgressPrefix}{ScanProgressPresentation.Message(progress)}{retainedResults}", progress);
        UpdateScanStatus();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        _restoreScanActionFocus = CancelButton.FocusState != FocusState.Unfocused;
        _scanCancelledByUser = true;
        _scanCancellation?.Cancel();
        StopScanPulse();
        CancelButton.IsEnabled = false;
        _scanMessage = "Cancelling..." + (_displayedScan is not null ? " · Displaying retained results" : string.Empty);
        UpdateScanStatus();
    }
}
