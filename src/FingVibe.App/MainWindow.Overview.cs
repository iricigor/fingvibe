using FingVibe.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using FingVibe.Core.Storage;

namespace FingVibe.App;

public sealed partial class MainWindow
{
    private OverviewScanContext? _displayedScan;
    private readonly DispatcherTimer _overviewClock = new() { Interval = TimeSpan.FromSeconds(30) };
    private OverviewLanSummary _overviewLan = new([], [], [], false, "Not scanned");
    private SpeedTestHistoryStore? _speedHistory;
    private IReadOnlyList<CompletedSpeedTest> _completedSpeedTests = [];
    private string? _speedHistoryError;
    private readonly SemaphoreSlim _speedHistoryWrites = new(1, 1);
    private bool _overviewRunAllowsPositiveState = true;
    private Task _pendingSpeedHistory = Task.CompletedTask;

    private void InitializeOverview()
    {
        InitializeDeviceReview();
        _overviewClock.Tick += (_, _) => UpdateOverview();
        Closed += (_, _) => _overviewClock.Stop();
        _overviewClock.Start();
        var historyPath = IsUiReview ? Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_SPEED_HISTORY")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FingVibe", "speed-tests.json");
        if (!string.IsNullOrWhiteSpace(historyPath)) _speedHistory = new(historyPath);
        ToolsPage.CompletedSpeedTest += SpeedTestCompleted;
        _pendingSpeedHistory = LoadSpeedHistoryAsync();
        UpdateOverview();
    }

    private void OnlineDevicesCard_Click(object sender, RoutedEventArgs e) =>
        ShowOverviewDevices(_overviewLan.Responders);

    private void OverviewUnlabeledRequested(object sender, RoutedEventArgs e) =>
        OpenDeviceReview();
    private void OverviewRetainedRequested(object sender, RoutedEventArgs e) => ShowOverviewDevices(_overviewLan.Retained);
    private void OverviewDevicesRequested(object sender, RoutedEventArgs e)
    {
        DevicesPage.ClearFilters();
        MainNavigation.SelectedItem = DevicesNavItem;
    }
    private void OverviewPeopleRequested(object sender, RoutedEventArgs e) => MainNavigation.SelectedItem = PeopleRoomsNavItem;
    private void OverviewSpeedRequested(object sender, RoutedEventArgs e) => MainNavigation.SelectedItem = SpeedTestToolNavItem;

    private void ShowOverviewDevices(IReadOnlyList<ScanResultRow> rows)
    {
        DevicesPage.ClearFilters();
        DevicesPage.OverviewIdentities = rows.Select(row => row.IdentityKey).ToHashSet(StringComparer.Ordinal);
        RefreshVisibleResults();
        MainNavigation.SelectedItem = DevicesNavItem;
        ShowPage(DevicesPage);
        DevicesPage.FocusResults();
    }

    private void UpdateOverview()
    {
        if (OverviewPage is null)
        {
            return;
        }

        var network = NetworkPicker.SelectedItem as LanNetwork;
        var hasScan = _displayedScan is not null;
        var scanResponses = _currentScanSnapshot?.Results.Where(result => result.Status == HostStatus.Alive).ToArray() ?? [];
        var freshness = _displayedScan?.Freshness(DateTimeOffset.UtcNow) ?? "Not scanned yet";
        if (hasScan && _liveCompletedAt is null) freshness += " · historical snapshot";
        freshness = _displayedScan is { } context && context.Subnet != network?.Cidr
            ? $"{freshness} ({context.Subnet})"
            : freshness;
        var resultsContext = _displayedScan is { } scan
            ? $"{scan.Describe(network?.Cidr)}{(!_isScanning && scanResponses.Length == 0 ? " No devices answered this scan; active devices may not answer ICMP or ARP." : string.Empty)}"
            : network is null
                ? "Connect to an IPv4 network to scan for devices."
                : "Run your first scan to discover devices.";

        var networkId = network is null ? null : ResolveNetworkIdentity(network, out _);
        var now = DateTimeOffset.UtcNow;
        _overviewLan = OverviewLanSummary.Create(_allResults, _currentScanSnapshot, _displayedScan,
            networkId, network?.Cidr, now,
            !_inventoryReady || _inventoryUnavailable || !_peopleRoomsReady || _peopleRoomsUnavailable);
        if (_isScanning || !_overviewRunAllowsPositiveState || _snapshotError is not null)
            _overviewLan = _overviewLan with { CanCelebrate = false, HasRecentCompleteScan = false };
        UpdateDeviceReview(network, networkId, now, freshness);
        var assignedDevices = GetAssignedDeviceRows();
        PeopleRoomsPage?.ShowPeopleEvidence(_overviewLan, freshness, resultsContext, _peopleRooms, assignedDevices);
        OverviewPage.ShowLan(_overviewLan, freshness, resultsContext, _peopleRooms, assignedDevices,
            _peopleRoomsReady && !_peopleRoomsUnavailable);
        OverviewPage.ShowSpeedHistory(_completedSpeedTests, _speedHistoryError);
        ToolsPage.ShowSpeedHistory(_completedSpeedTests, _speedHistoryError);
        UpdateScanStatus();
    }

    private async Task LoadSpeedHistoryAsync()
    {
        if (_speedHistory is null) return;
        await _speedHistoryWrites.WaitAsync();
        try { _completedSpeedTests = await _speedHistory.LoadAsync(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _speedHistoryError = $"Saved speed history could not be loaded: {SpeedHistoryFailureDetail(exception)} "
                + "Check permissions in %LOCALAPPDATA%\\FingVibe. For unreadable speed-tests.json, close all FingVibe instances, "
                + "back up that file, then restore a valid copy or rename it to start fresh. Invalid history is not overwritten.";
        }
        finally { _speedHistoryWrites.Release(); }
        UpdateOverview();
    }

    private void SpeedTestCompleted(object? sender, CompletedSpeedTest result) =>
        _pendingSpeedHistory = SaveSpeedHistoryAsync(result);

    private async Task SaveSpeedHistoryAsync(CompletedSpeedTest result)
    {
        await _speedHistoryWrites.WaitAsync();
        try
        {
            if (_speedHistory is null) return;
            _completedSpeedTests = await _speedHistory.AppendAsync(result);
            _speedHistoryError = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            _speedHistoryError = $"Completed speed test could not be saved: {SpeedHistoryFailureDetail(exception)} "
                + "Overview and Historical results show only previously saved results. Check free space and folder permissions; "
                + "wait for other FingVibe instances to finish saving. For unreadable speed-tests.json, close all instances "
                + "and back up/restore or rename that file before a new test. This measurement was not saved.";
        }
        finally { _speedHistoryWrites.Release(); }
        UpdateOverview();
    }

    private static string SpeedHistoryFailureDetail(Exception exception)
    {
        var detail = string.IsNullOrWhiteSpace(exception.Message)
            ? $"{exception.GetType().Name} (0x{exception.HResult:X8})." : exception.Message;
        return exception.InnerException is { } inner ? $"{detail} {inner.Message}" : detail;
    }
}
