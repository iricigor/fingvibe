using System.Diagnostics;
using FingVibe.App.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FingVibe.App;

public sealed partial class MainWindow : Window
{
    private readonly NetworkActivityCoordinator _networkActivityCoordinator = new();
    private bool _allowWindowClose;
    private bool _closingAfterNetworkActivity;

    private static readonly bool IsUiReview =
        Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW") == "1";

    public MainWindow()
    {
        _periodicScans = new PeriodicScanScheduler(RunScheduledScanAsync, CreatePeriodicScanTimeProvider());
        _periodicScanController = new PeriodicScanController(_periodicScans, LoadPeriodicScanSettings());
        _networkMonitorScheduler = new NetworkMonitorScheduler(
            RunNetworkMonitorAsync, CreateNetworkMonitorTimeProvider(), () => _networkHealth.NextInterval);
        _networkMonitorController = new NetworkMonitorController(
            _networkMonitorScheduler, LoadNetworkMonitorSettings());
        InitializeComponent();
        InitializeNavigationPane();
        InitializeBuildIdentity();
        InitializeTitleBar();
        InitializeScanAction();
        InitializeUpdates();
        InitializeIspLogo();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Scanner.ico"));
        ToolsPage.ActivityCoordinator = _networkActivityCoordinator;
        ToolsPage.DestinationChanged += ToolsPage_DestinationChanged;
        ToolsPage.NetworkOverviewRequested += NetworkOverviewRequested;
        ToolsPage.ServiceStatusOverviewChanged += (_, overview) => NetworkPage.ShowServiceStatus(overview);
        MainNavigation.PaneOpened += (_, _) => UpdateToolsNavigationExpansion();
        MainNavigation.PaneClosing += (_, _) =>
        {
            ToolsNavItem.IsExpanded = false;
            NetworkNavItem.IsExpanded = false;
        };
        MainNavigation.DisplayModeChanged += (_, _) => UpdateToolsNavigationExpansion();
        ToolsPage.ConfigureSqlEditor(IsUiReview && string.IsNullOrEmpty(ReviewInventoryPath) ? null : InventoryPath);
        InitializeBackups();
        _scanExecution = new ScanExecution(_networkActivityCoordinator, this);
        this.AppWindow.Closing += MainWindow_Closing;
        InitializeAppearance();
        InitializeHeaderArtwork();
        InitializeDeviceTableSettings();
        InitializePeopleRoomsViews();
        InitializePeriodicScans();
        InitializeNetworkMonitorIndicator();
        InitializeNetworkMonitoring();
        InitializeDiscoveryNotifications();
        InitializeUsageCategories();
        Closed += (_, _) => _devicePortScanCancellation?.Cancel();
        Closed += (_, _) => DevicePage.SetActivityActive(false);
        Closed += (_, _) => NetworkActivityPage.SetActivityActive(false);
        Closed += (_, _) => PersonDetailPage.SetActivityActive(false);

        DevicesPage.SetResults(_visibleResults);
        UpdateSortGlyphs();
        MainNavigation.SelectedItem = OverviewNavItem;
        InitializeOverview();
    }

    private async void MainWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowWindowClose
            || (!ToolsPage.HasActiveTest && _devicePortScanCancellation is null
                && !_periodicScanController.IsActive && !_networkMonitorController.IsActive && !_isScanning
                && _updateCloseScheduler?.IsScheduled != true && _pendingSpeedHistory.IsCompleted))
        {
            _updateCloseScheduler?.Dispose();
            StopUpdates();
            _backupScheduler?.Dispose();
            return;
        }

        args.Cancel = true;
        if (_closingAfterNetworkActivity)
        {
            return;
        }

        _closingAfterNetworkActivity = true;
        try
        {
            // Stop scheduling first so no scheduled scan can start while other activity winds down.
            _scanCancellation?.Cancel();
            await Task.WhenAll(
                _periodicScanController.ShutdownAsync(),
                _networkMonitorController.ShutdownAsync());
            await _scanExecution.StopAsync();
            await StopDevicePortScanAsync();
            await ToolsPage.StopForWindowCloseAsync();
            await _pendingSpeedHistory;
            await TryInstallScheduledUpdateOnCloseAsync();
        }
        catch (Exception exception)
        {
            Debug.WriteLine(exception);
        }
        finally
        {
            _updateCloseScheduler?.Dispose();
            StopUpdates();
            _backupScheduler?.Dispose();
            _allowWindowClose = true;
            Close();
        }
    }

    private async void RootGrid_Loaded(object sender, RoutedEventArgs e)
    {
        if (MainNavigation.SettingsItem is NavigationViewItem settingsItem)
        {
            settingsItem.Content = "Settings";
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(settingsItem, "Settings");
        }
        if (_updates is not null) ApplyUpdateIndicator(_updates.State);

        await RestoreInventoryAsync();
        ScheduleStartupBackup();
        await RestoreSavedScanAsync();
        _inventoryReady = true;
        OpenPendingDiscoveryNotification();
        UpdatePeopleRoomsPages();
        UpdatePeopleRoomFilters();
        await LoadNetworkIncidentHistoryAsync();
        await InitializeNetworkAsync();
        await ActivatePeriodicScansAsync();
        await ActivateNetworkMonitoringAsync();
    }

    private void MainNavigation_SelectionChanged(
        NavigationView sender,
        NavigationViewSelectionChangedEventArgs args)
    {
        if (_syncingNavigationSelection)
        {
            return;
        }

        if (args.IsSettingsSelected)
        {
            SettingsPage.ShowPreferences();
            ShowPage(SettingsPage);
        }
        else if (args.SelectedItem is NavigationViewItem { Tag: string tag })
        {
            if (tag.StartsWith(ToolTagPrefix, StringComparison.Ordinal))
            {
                _ = OpenToolAsync(tag[ToolTagPrefix.Length..]);
            }
            else if (tag == "RoomMap")
            {
                OpenRoomMap(RoomMapOrigin.PeopleRooms);
            }
            else
            {
                var wasTools = ToolsPage.Visibility == Visibility.Visible;
                ShowPage(GetPage(tag));
                // Choosing the Tools parent from one of its tools returns to the landing page.
                if (tag == "Tools" && wasTools) _ = ToolsPage.ShowAsync(ToolDestination.Landing);
            }
        }
    }

    private void MainNavigation_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.IsSettingsInvoked)
        {
            SettingsPage.ShowPreferences();
        }
        // Re-invoking the selected Devices item returns from a device page without a selection change.
        if (args.InvokedItemContainer == DevicesNavItem && DevicePage.Visibility == Visibility.Visible)
        {
            ShowPage(DevicesPage);
        }
        else if (args.InvokedItemContainer == PeopleRoomsNavItem
                 && (PersonDetailPage.Visibility == Visibility.Visible
                     || RoomDetailPage.Visibility == Visibility.Visible
                     || RoomMapPage.Visibility == Visibility.Visible))
        {
            ShowPage(PeopleRoomsPage);
            DispatcherQueue.TryEnqueue(UpdateToolsNavigationExpansion);
        }
        else if (args.InvokedItemContainer == PeopleRoomsNavItem)
        {
            DispatcherQueue.TryEnqueue(UpdateToolsNavigationExpansion);
        }
        else if (args.InvokedItemContainer == NetworkNavItem)
        {
            ShowPage(NetworkPage);
            DispatcherQueue.TryEnqueue(UpdateToolsNavigationExpansion);
        }
        else if (args.InvokedItemContainer == DevicesNavItem)
        {
            DispatcherQueue.TryEnqueue(UpdateToolsNavigationExpansion);
        }
        else if (args.InvokedItemContainer == DeviceReviewNavItem && DevicePage.Visibility == Visibility.Visible)
        {
            OpenDeviceReview();
        }
        else if (args.InvokedItemContainer == ToolsNavItem)
        {
            if (RoomMapPage.Visibility == Visibility.Visible) ShowPage(ToolsPage);
            else if (ToolsPage.Visibility == Visibility.Visible && IsNetworkDestination(ToolsPage.CurrentDestination))
                _ = ToolsPage.ShowAsync(ToolDestination.Landing);
            // Invoking a parent toggles its subtabs; while Tools is open they stay visible.
            DispatcherQueue.TryEnqueue(UpdateToolsNavigationExpansion);
        }
    }

    private const string ToolTagPrefix = "Tool:";
    private bool _syncingNavigationSelection;

    // Network health and Service status are hosted by ToolsPage but navigate under Network.
    private static bool IsNetworkDestination(ToolDestination destination) =>
        destination is ToolDestination.NetworkHealth or ToolDestination.ServiceStatus;

    private async Task OpenToolAsync(string tool)
    {
        var destination = Enum.Parse<ToolDestination>(tool);
        if (ToolsPage.Visibility != Visibility.Visible) ShowPage(ToolsPage);
        await ToolsPage.ShowAsync(destination);
    }

    /// <summary>Reflects the current location in the sidebar without navigating again.</summary>
    private void SyncNavigationSelection(object item)
    {
        if (ReferenceEquals(MainNavigation.SelectedItem, item)) return;
        _syncingNavigationSelection = true;
        try { MainNavigation.SelectedItem = item; }
        finally { _syncingNavigationSelection = false; }
    }

    private void ToolsPage_DestinationChanged(object? sender, ToolDestination destination) =>
        // Resuming a tool can happen inside the Tools parent's SelectionChanged; selecting a subtab re-entrantly lets
        // NavigationView re-assert the parent afterwards, which would return the page to the landing view.
        DispatcherQueue.TryEnqueue(SyncToolsNavigationSelection);

    private void SyncToolsNavigationSelection()
    {
        if (ToolsPage.Visibility != Visibility.Visible) return;
        SyncNavigationSelection(ToolsPage.CurrentDestination switch
        {
            ToolDestination.SqlEditor => SqlEditorToolNavItem,
            ToolDestination.FingImport => FingImportToolNavItem,
            ToolDestination.SpeedTest => SpeedTestToolNavItem,
            ToolDestination.RouteMap => RouteMapToolNavItem,
            ToolDestination.NetworkHealth => NetworkHealthToolNavItem,
            ToolDestination.ServiceStatus => ServiceStatusToolNavItem,
            ToolDestination.DatabaseBackups => DatabaseBackupsToolNavItem,
            _ => ToolsNavItem
        });
        UpdateToolsNavigationExpansion();
    }

    private bool IsToolsLocation => ToolsPage.Visibility == Visibility.Visible
        && !IsNetworkDestination(ToolsPage.CurrentDestination);

    private void UpdateToolsNavigationExpansion()
    {
        // Native flyouts own expansion in compact/minimal modes; do not close the active parent's flyout.
        var inline = MainNavigation.IsPaneOpen
            && MainNavigation.DisplayMode == NavigationViewDisplayMode.Expanded;
        if (inline || !IsToolsLocation)
            ToolsNavItem.IsExpanded = IsToolsLocation && inline;
        var networkLocation = NetworkPage.Visibility == Visibility.Visible
            || NetworkActivityPage.Visibility == Visibility.Visible
            || (ToolsPage.Visibility == Visibility.Visible && IsNetworkDestination(ToolsPage.CurrentDestination));
        if (inline || !networkLocation)
            NetworkNavItem.IsExpanded = networkLocation && inline;
        var devicesLocation = DevicesPage.Visibility == Visibility.Visible || DeviceReviewPage.Visibility == Visibility.Visible
            || DevicePage.Visibility == Visibility.Visible && !_deviceDetailsFromRoomMap;
        if (inline || !devicesLocation)
            DevicesNavItem.IsExpanded = devicesLocation && inline;
        // Room map is a People & rooms subtab whichever page opened it.
        var peopleRoomsLocation = PeopleRoomsPage.Visibility == Visibility.Visible
            || PersonDetailPage.Visibility == Visibility.Visible
            || RoomDetailPage.Visibility == Visibility.Visible
            || RoomMapPage.Visibility == Visibility.Visible;
        if (inline || !peopleRoomsLocation)
            PeopleRoomsNavItem.IsExpanded = peopleRoomsLocation && inline;
    }

    private UIElement GetPage(string tag) => tag switch
    {
        "Network" => NetworkPage,
        "NetworkActivity" => NetworkActivityPage,
        "Devices" => DevicesPage,
        "DeviceReview" => DeviceReviewPage,
        "PeopleRooms" => PeopleRoomsPage,
        "Tools" => ToolsPage,
        _ => OverviewPage
    };

    private void ShowPage(UIElement page)
    {
        if (page != DevicePage)
        {
            _devicePortScanCancellation?.Cancel();
            // A Device Details address choice never changes the member Devices shows.
            ResetDeviceTarget(_selectedDeviceRow);
        }
        if (ToolsPage.Visibility == Visibility.Visible && page != ToolsPage)
        {
            _ = ToolsPage.StopForNavigationAsync();
        }

        foreach (var candidate in new UIElement[]
                 {
                     OverviewPage, NetworkPage, NetworkActivityPage, DevicesPage, DeviceReviewPage, DevicePage, PeopleRoomsPage,
                     PersonDetailPage, RoomDetailPage, RoomMapPage, ToolsPage, SettingsPage
                 })
        {
            candidate.Visibility = candidate == page ? Visibility.Visible : Visibility.Collapsed;
        }

        if (page == ToolsPage) ToolsPage.Open();
        if (page == DeviceReviewPage) UpdateOverview();
        if (page == RoomMapPage)
        {
            UpdateRoomMapPage();
        }
        UpdateToolsNavigationExpansion();
        UpdateDeviceActivity();
        DevicePage.SetActivityActive(page == DevicePage);
        UpdateNetworkActivity();
        NetworkActivityPage.SetActivityActive(page == NetworkActivityPage);
        UpdateEquipmentActivity();
        PersonDetailPage.SetActivityActive(page == PersonDetailPage);
        _ = RefreshUsageCategoriesAsync(force: true);
        UpdateScanStatus();
    }

    private void ViewNetworkButton_Click(object sender, RoutedEventArgs e) =>
        MainNavigation.SelectedItem = NetworkNavItem;

    private void NetworkHealthRequested(object? sender, EventArgs e) =>
        MainNavigation.SelectedItem = NetworkHealthToolNavItem;

    private void NetworkActivityRequested(object? sender, EventArgs e) =>
        MainNavigation.SelectedItem = NetworkActivityNavItem;

    private void ServiceStatusRequested(object? sender, EventArgs e) =>
        MainNavigation.SelectedItem = ServiceStatusToolNavItem;

    private void NetworkActivityBackRequested(object? sender, EventArgs e) =>
        NetworkOverviewRequested(sender, NetworkSection.Activity);

    private void NetworkOverviewRequested(object? sender, NetworkSection section)
    {
        MainNavigation.SelectedItem = NetworkNavItem;
        ShowPage(NetworkPage);
        NetworkPage.FocusEntry(section);
    }

    private void BackToDevicesButton_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceDetailsFromReview)
        {
            _deviceDetailsFromReview = false;
            OpenDeviceReview(DeviceReviewPage.SelectedIdentity);
            return;
        }
        if (_deviceDetailsFromRoomMap)
        {
            _deviceDetailsFromRoomMap = false;
            ReturnToRoomMap();
            return;
        }
        ShowPage(DevicesPage);
    }

}
