using System.Net;
using FingVibe.Core.Models;
using FingVibe.Core.Import;
using FingVibe.Core.Networking;
using FingVibe.Core.Storage;
using FingVibe.App.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FingVibe.App;

/// <summary>A hosted destination; Network health and Service status navigate under Network.</summary>
internal enum ToolDestination { Landing, SqlEditor, FingImport, SpeedTest, NetworkHealth, ServiceStatus, DatabaseBackups, RouteMap }

public sealed partial class ToolsPage : UserControl
{
    private Action<string>? _showManagement;
    private bool _resumeImport;

    public event EventHandler<RoomMapOrigin>? RoomMapRequested;
    internal event EventHandler<CompletedSpeedTest>? CompletedSpeedTest;
    internal event EventHandler<ToolDestination>? DestinationChanged;
    internal event EventHandler<NetworkSection>? NetworkOverviewRequested;
    internal event EventHandler<ServiceStatusOverview>? ServiceStatusOverviewChanged;
    internal event EventHandler<bool>? NetworkMonitorChangeRequested;

    public ToolsPage()
    {
        InitializeComponent();
        SpeedTestView.Completed += (_, result) => CompletedSpeedTest?.Invoke(this, result);
        NetworkHealthView.MonitoringChangeRequested += (_, isOn) => NetworkMonitorChangeRequested?.Invoke(this, isOn);
        // Native tools and shortcuts to other sections each fill their own two-column grid in source order.
        foreach (var grid in new[] { ToolsLandingGrid, ToolsShortcutsGrid })
        {
            var index = 0;
            var columns = grid.ColumnDefinitions.Count;
            foreach (var child in grid.Children)
            {
                if (child is not Button card) continue;
                var row = index / columns;
                if (row >= grid.RowDefinitions.Count)
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(card, row);
                Grid.SetColumn(card, index % columns);
                index++;
            }
        }
    }

    internal NetworkActivityCoordinator? ActivityCoordinator
    {
        get => SpeedTestView.ActivityCoordinator;
        set
        {
            SpeedTestView.ActivityCoordinator = value;
            NetworkHealthView.ActivityCoordinator = value;
            RouteMapToolView.ActivityCoordinator = value;
        }
    }

    public bool HasActiveTest => SpeedTestView.HasActiveTest || NetworkHealthView.HasActiveTest || RouteMapToolView.HasActiveTest
        || SqlEditorView.IsRunning;

    internal void ConfigureSqlEditor(string? databasePath) => SqlEditorView.Configure(databasePath);

    internal void ConfigureBackups(InventoryBackupStore? store, InventoryBackupScheduler? scheduler, Action<string?> report) =>
        DatabaseBackupsView.Configure(store, scheduler, report);
    internal void RefreshBackups() => DatabaseBackupsView.Refresh();

    internal void ConfigureImport(Func<DeviceInventoryData> getData, Func<bool> canEdit,
        Func<FingImportAnalysis, Task<string>> import, Action<string> showManagement, nint windowHandle)
    {
        _showManagement = showManagement;
        FingImportView.Configure(getData, canEdit, import, windowHandle);
    }

    internal void InvalidateImportAnalysis(string reason) => FingImportView.InvalidateAnalysis(reason);

    internal void Open()
    {
        if (_resumeImport)
        {
            _resumeImport = false;
            ShowImport();
        }
    }

    public void SetNetworkContext(LanNetwork? network) => NetworkHealthView.SetNetworkContext(network);

    internal void ConfigureNetworkHealth(Func<LanNetwork, Guid?, IReadOnlyList<IPAddress>> peers) =>
        NetworkHealthView.ConfigurePeerCandidates(peers);

    internal void ShowNetworkMonitor(NetworkMonitorView view) => NetworkHealthView.ShowNetworkMonitor(view);

    internal void ShowSpeedHistory(IReadOnlyList<CompletedSpeedTest> results, string? error) =>
        SpeedTestView.ShowSpeedHistory(results, error);

    internal void ShowIncidentHistory(IReadOnlyList<NetworkIncidentRow> rows,
        IReadOnlyDictionary<Guid, NetworkEvidenceView> evidence, string? storageMessage) =>
        NetworkHealthView.ShowIncidentHistory(rows, evidence, storageMessage);

    public async Task StopForNavigationAsync()
    {
        SpeedTestView.Visibility = Visibility.Collapsed;
        RouteMapToolView.Visibility = Visibility.Collapsed;
        NetworkHealthView.Visibility = Visibility.Collapsed;
        ServiceStatusView.StopForNavigation();
        ServiceStatusView.Visibility = Visibility.Collapsed;
        FingImportView.Visibility = Visibility.Collapsed;
        SqlEditorView.Visibility = Visibility.Collapsed;
        DatabaseBackupsView.Close();
        DatabaseBackupsView.Visibility = Visibility.Collapsed;
        ToolsLandingContainer.Visibility = Visibility.Visible;
        await Task.WhenAll(SpeedTestView.StopForNavigationAsync(), NetworkHealthView.StopForNavigationAsync(),
            RouteMapToolView.StopForNavigationAsync(), SqlEditorView.StopAsync());
        SpeedTestView.ResetForNavigation();
    }

    public Task StopForWindowCloseAsync() => Task.WhenAll(
        SpeedTestView.StopForWindowCloseAsync(), NetworkHealthView.StopForWindowCloseAsync(),
        RouteMapToolView.StopForWindowCloseAsync(), SqlEditorView.StopAsync());

    internal ToolDestination CurrentDestination =>
        SqlEditorView.Visibility == Visibility.Visible ? ToolDestination.SqlEditor
        : FingImportView.Visibility == Visibility.Visible ? ToolDestination.FingImport
        : SpeedTestView.Visibility == Visibility.Visible ? ToolDestination.SpeedTest
        : RouteMapToolView.Visibility == Visibility.Visible ? ToolDestination.RouteMap
        : NetworkHealthView.Visibility == Visibility.Visible ? ToolDestination.NetworkHealth
        : ServiceStatusView.Visibility == Visibility.Visible ? ToolDestination.ServiceStatus
        : DatabaseBackupsView.Visibility == Visibility.Visible ? ToolDestination.DatabaseBackups
        : ToolDestination.Landing;

    /// <summary>Shows one Tools destination, stopping any other open tool first, as sidebar subtabs request.</summary>
    internal async Task ShowAsync(ToolDestination destination)
    {
        if (destination == CurrentDestination) return;
        if (CurrentDestination != ToolDestination.Landing) await StopForNavigationAsync();
        switch (destination)
        {
            case ToolDestination.SqlEditor: ShowSqlEditor(); break;
            case ToolDestination.FingImport: ShowImport(); break;
            case ToolDestination.SpeedTest: ShowSpeedTest(); break;
            case ToolDestination.RouteMap: ShowRouteMap(); break;
            case ToolDestination.NetworkHealth: await OpenNetworkHealthAsync(); break;
            case ToolDestination.ServiceStatus: await OpenServiceStatusAsync(); break;
            case ToolDestination.DatabaseBackups: ShowDatabaseBackups(); break;
            default: DestinationChanged?.Invoke(this, ToolDestination.Landing); break;
        }
    }

    private async Task ReturnToLandingAsync(Control card)
    {
        await StopForNavigationAsync();
        DestinationChanged?.Invoke(this, ToolDestination.Landing);
        card.Focus(FocusState.Programmatic);
    }

    private void ShowSqlEditor()
    {
        ToolsLandingContainer.Visibility = Visibility.Collapsed;
        SqlEditorView.Visibility = Visibility.Visible;
        SqlEditorView.Open();
        DestinationChanged?.Invoke(this, ToolDestination.SqlEditor);
    }

    private void SqlEditorCard_Click(object sender, RoutedEventArgs e) => ShowSqlEditor();

    private void ShowDatabaseBackups()
    {
        ToolsLandingContainer.Visibility = Visibility.Collapsed;
        DatabaseBackupsView.Visibility = Visibility.Visible;
        DatabaseBackupsView.Open();
        DestinationChanged?.Invoke(this, ToolDestination.DatabaseBackups);
    }

    private void DatabaseBackupsCard_Click(object sender, RoutedEventArgs e) => ShowDatabaseBackups();

    private async void DatabaseBackupsView_BackRequested(object? sender, EventArgs e) =>
        await ReturnToLandingAsync(DatabaseBackupsCard);

    private async void SqlEditorView_BackRequested(object? sender, EventArgs e) =>
        await ReturnToLandingAsync(SqlEditorCard);

    internal async Task OpenNetworkHealthAsync()
    {
        ToolsLandingContainer.Visibility = Visibility.Collapsed;
        FingImportView.Visibility = Visibility.Collapsed;
        ServiceStatusView.StopForNavigation();
        ServiceStatusView.Visibility = Visibility.Collapsed;
        NetworkHealthView.Visibility = Visibility.Visible;
        DestinationChanged?.Invoke(this, ToolDestination.NetworkHealth);
        await NetworkHealthView.OpenAsync();
    }

    private async void NetworkHealthView_BackRequested(object? sender, EventArgs e)
    {
        await StopForNavigationAsync();
        NetworkOverviewRequested?.Invoke(this, NetworkSection.Health);
    }

    private async Task OpenServiceStatusAsync()
    {
        ToolsLandingContainer.Visibility = Visibility.Collapsed;
        if (NetworkHealthView.Visibility == Visibility.Visible)
        {
            await NetworkHealthView.StopForNavigationAsync();
            NetworkHealthView.Visibility = Visibility.Collapsed;
        }
        ServiceStatusView.Visibility = Visibility.Visible;
        DestinationChanged?.Invoke(this, ToolDestination.ServiceStatus);
        await ServiceStatusView.OpenAsync();
    }

    // Service status is a Network section, so Back always returns to Network whichever entry point opened it.
    private async void ServiceStatusView_BackRequested(object? sender, EventArgs e)
    {
        await StopForNavigationAsync();
        NetworkOverviewRequested?.Invoke(this, NetworkSection.ServiceStatus);
    }

    private void ServiceStatusView_OverviewChanged(object? sender, ServiceStatusOverview overview) =>
        ServiceStatusOverviewChanged?.Invoke(this, overview);

    // Shortcut cards below the separator open pages that belong to other sections.
    private async void NetworkHealthShortcutCard_Click(object sender, RoutedEventArgs e) =>
        await ShowAsync(ToolDestination.NetworkHealth);

    private async void ServiceStatusShortcutCard_Click(object sender, RoutedEventArgs e) =>
        await ShowAsync(ToolDestination.ServiceStatus);

    private void ShowSpeedTest()
    {
        ToolsLandingContainer.Visibility = Visibility.Collapsed;
        SpeedTestView.Visibility = Visibility.Visible;
        SpeedTestView.FocusStartButton();
        DestinationChanged?.Invoke(this, ToolDestination.SpeedTest);
    }

    private void SpeedTestCard_Click(object sender, RoutedEventArgs e) => ShowSpeedTest();

    private async void SpeedTestView_BackRequested(object sender, EventArgs e) =>
        await ReturnToLandingAsync(SpeedTestCard);

    private void ShowRouteMap()
    {
        ToolsLandingContainer.Visibility = Visibility.Collapsed;
        RouteMapToolView.Visibility = Visibility.Visible;
        RouteMapToolView.Open();
        DestinationChanged?.Invoke(this, ToolDestination.RouteMap);
    }

    private void RouteMapCard_Click(object sender, RoutedEventArgs e) => ShowRouteMap();

    private async void RouteMapToolView_BackRequested(object? sender, EventArgs e) =>
        await ReturnToLandingAsync(RouteMapCard);

    private void RoomMapCard_Click(object sender, RoutedEventArgs e) =>
        RoomMapRequested?.Invoke(this, RoomMapOrigin.Tools);

    private void ShowImport()
    {
        ToolsLandingContainer.Visibility = Visibility.Collapsed;
        FingImportView.Visibility = Visibility.Visible;
        FingImportView.Open();
        DestinationChanged?.Invoke(this, ToolDestination.FingImport);
    }

    private void FingImportCard_Click(object sender, RoutedEventArgs e) => ShowImport();

    private async void FingImportView_BackRequested(object? sender, EventArgs e) =>
        await ReturnToLandingAsync(FingImportCard);

    private void FingImportView_ManagementRequested(object? sender, string category)
    {
        _resumeImport = true;
        _showManagement?.Invoke(category);
    }
}