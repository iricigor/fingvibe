using System.Globalization;
using FingVibe.Core.RouteMap;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace FingVibe.App;

public sealed partial class RouteMapPage : UserControl
{
    private static readonly bool IsUiReview = Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW") == "1";
    private static readonly Uri LiteLicenseUri = new("https://db-ip.com/db/lite.php");
    private readonly AsyncSurfaceSession _session = new();
    private readonly CdnClassifier _cdn = CdnClassifier.LoadBundled();
    private readonly RouteDestinationCatalog _destinations = IsUiReview ? RouteMapReviewFixture.Destinations : RouteDestinationCatalog.LoadBundled();
    private DbIpDatabaseStore? _store;
    private CancellationTokenSource? _traceCancellation;
    private Task? _traceTask;
    private CancellationTokenSource? _downloadCancellation;
    private Task? _downloadTask;
    private bool _foregroundDownload;
    private bool _backgroundRefreshAttempted;
    private bool _declinedDownload;
    private IDisposable? _lease;
    private RouteAnalysis? _analysis;
    private AsyncSurfaceSession.Request? _liveRequest;
    private string? _lastDestination;
    private string? _rejectedInput;
    private string _cancelMessage = "Trace cancelled. Hops measured so far are shown.";

    public RouteMapPage()
    {
        InitializeComponent();
        _session.StateChanged += (_, _) => AutomationProperties.SetItemStatus(HopList, _session.Status);
        AutomationProperties.SetItemStatus(HopList, _session.Status);
        foreach (var overlay in new FrameworkElement[] { SwitchesOverlay, ZoomPanel, ScaleOverlay }) MapView.Overlays.Add(overlay);
    }

    private void MapOverlay_SizeChanged(object sender, SizeChangedEventArgs e) => MapView.OverlaysChanged();

    public event EventHandler? BackRequested;

    internal NetworkActivityCoordinator? ActivityCoordinator { get; set; }

    public bool HasActiveTest => _traceTask is { IsCompleted: false } || _lease is not null
        || _foregroundDownload && _downloadTask is { IsCompleted: false };

    public static Visibility VisibleWhen(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    public static Visibility ShowIf(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility HideIf(bool value) => ShowIf(!value);

    private DbIpDatabaseStore Store => _store ??= new DbIpDatabaseStore();

    internal void Open()
    {
        UpdateDatabaseCard();
        DestinationBox.Focus(FocusState.Programmatic);
        StartBackgroundRefreshIfDue();
    }

    public Task StopForNavigationAsync() => StopAsync("Trace cancelled because you left the page. Hops measured so far are shown.");

    public Task StopForWindowCloseAsync() => StopAsync("Trace cancelled because FingVibe is closing.");

    private async Task StopAsync(string message)
    {
        _cancelMessage = message;
        _traceCancellation?.Cancel();
        _downloadCancellation?.Cancel();
        foreach (var task in new[] { _traceTask, _downloadTask })
        {
            if (task is null) continue;
            try
            {
                await task;
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private void BackButton_Click(object sender, RoutedEventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);

    private async void TraceButton_Click(object sender, RoutedEventArgs e)
    {
        if (_traceCancellation is { } cancellation)
        {
            _cancelMessage = "Trace cancelled. Hops measured so far are shown.";
            cancellation.Cancel();
        }
        else await StartTraceAsync();
    }

    private void DestinationBox_SizeChanged(object sender, SizeChangedEventArgs e) => TraceProgress.Width = e.NewSize.Width;

    private void DestinationBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        // AutoSuggestBox may deliver TextChanged after Trace validated the same text.
        if (sender.Text != _rejectedInput)
        {
            _rejectedInput = null;
            InputErrorText.Visibility = Visibility.Collapsed;
            StatusText.Visibility = Visibility.Visible;
        }
        UpdateTraceButtonText();
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        var rows = RouteMapPresentation.SuggestionRows(_destinations.Search(sender.Text));
        sender.ItemsSource = rows.Count == 0 ? null : rows;
    }

    private void DestinationBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (args.SelectedItem is RouteSuggestionRow row) sender.Text = row.Hostname;
    }

    private async void DestinationBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        // Choosing a suggestion only fills the box; Enter on typed text or Trace starts the trace.
        if (args.ChosenSuggestion is RouteSuggestionRow row)
        {
            sender.Text = row.Hostname;
            sender.ItemsSource = null;
            return;
        }
        sender.ItemsSource = null;
        await StartTraceAsync();
    }

    private async Task StartTraceAsync()
    {
        if (HasActiveTest) return;
        if (!RouteDestination.TryParse(DestinationBox.Text, out var destination, out var error))
        {
            _rejectedInput = DestinationBox.Text;
            InputErrorText.Text = error;
            InputErrorText.Visibility = Visibility.Visible;
            StatusText.Visibility = Visibility.Collapsed;
            DestinationBox.Focus(FocusState.Programmatic);
            return;
        }
        InputErrorText.Visibility = Visibility.Collapsed;
        StatusText.Visibility = Visibility.Visible;
        if (ActivityCoordinator is null)
        {
            StatusText.Text = "Route map is unavailable because network activity coordination is not ready.";
            return;
        }

        IRouteGeoLookup? lookup = null;
        if (!IsUiReview)
        {
            if (!Store.IsInstalled && !_declinedDownload)
            {
                var choice = await ConfirmDownloadAsync(offerTraceWithout: true);
                if (choice == ContentDialogResult.None) return;
                if (choice == ContentDialogResult.Primary)
                {
                    await RunDownloadAsync(DbIpDatabaseStore.AllKinds.Where(kind => !Store.GetInfo(kind).Installed).ToArray(), foreground: true);
                    if (DownloadWasCancelled) return;
                }
                else
                {
                    _declinedDownload = true;
                }
            }
            lookup = Store;
        }

        var lease = await ActivityCoordinator.AcquireAsync(NetworkActivityKind.RouteTrace);
        if (lease is null)
        {
            StatusText.Text = ActivityCoordinator.ActiveKind == NetworkActivityKind.LanScan
                ? "A LAN scan is in progress. Wait for it to finish, then trace again."
                : $"{Capitalize(NetworkMonitorPresentation.ActivityName(ActivityCoordinator.ActiveKind))} is in progress. Wait for it to finish, then trace again.";
            return;
        }
        _lease = lease;
        var request = _session.Start(destination);
        if (request is null)
        {
            ReleaseLease();
            return;
        }
        _cancelMessage = "Trace cancelled. Hops measured so far are shown.";
        _traceCancellation = new CancellationTokenSource();
        _traceTask = RunTraceAsync(request, destination, lookup, _traceCancellation.Token);
        await _traceTask;
    }

    private bool DownloadWasCancelled { get; set; }

    private async Task RunTraceAsync(AsyncSurfaceSession.Request request, string destination, IRouteGeoLookup? lookup,
        CancellationToken cancellationToken)
    {
        SetRunning(true);
        ClearResults();
        _liveRequest = request;
        var fixture = IsUiReview ? ReviewFixture(destination) : null;
        IRouteProbe probe = fixture is null ? new IcmpRouteProbe() : fixture;
        IRouteResolver resolver = fixture is null ? new DnsRouteResolver() : fixture;
        lookup = fixture ?? lookup;
        var hops = new List<RouteHop>();
        try
        {
            StatusText.Text = $"Resolving {destination}...";
            var target = await resolver.ResolveAsync(destination, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (target is null)
            {
                _liveRequest = null;
                _session.Complete(request, AsyncSurfaceState.Error, () =>
                    StatusText.Text = $"Couldn't resolve {destination} to an IPv4 address. Check the name and your internet connection, then trace again.");
                return;
            }

            LiveAddress.Text = destination == target.ToString() ? string.Empty : target.ToString();
            StatusText.Text = $"Tracing {destination}...";
            var progress = new Progress<RouteHop>(hop =>
            {
                if (!ReferenceEquals(_liveRequest, request)) return;
                hops.Add(hop);
                TraceProgress.Value = hop.Number;
                StatusText.Text = $"Tracing {destination} · hop {hop.Number} of {RouteTracer.MaximumHops}";
                var partial = RouteAnalyzer.Analyze(new RouteTraceResult(destination, target, hops.ToArray(), RouteTraceOutcome.NotReached), lookup, _cdn);
                ShowRows(partial);
            });
            var result = await new RouteTracer(probe).TraceAsync(destination, target, progress, cancellationToken);
            _liveRequest = null;
            var analysis = RouteAnalyzer.Analyze(result, lookup, _cdn);
            if (result.Outcome == RouteTraceOutcome.Cancelled)
            {
                ShowResult(analysis);
                _session.Cancel();
                StatusText.Text = _cancelMessage;
                return;
            }
            _session.Complete(request, result.Hops.Count == 0 ? AsyncSurfaceState.Empty : AsyncSurfaceState.Ready, () =>
            {
                ShowResult(analysis);
                StatusText.Text = result.Outcome == RouteTraceOutcome.Reached
                    ? $"Trace complete. Reached {target} in {result.Hops.Count} {(result.Hops.Count == 1 ? "hop" : "hops")}."
                    : $"Trace complete. {target} did not answer within {RouteTracer.MaximumHops} hops.";
            });
        }
        catch (OperationCanceledException)
        {
            _liveRequest = null;
            _session.Cancel();
            StatusText.Text = _cancelMessage;
        }
        finally
        {
            ReleaseLease();
            _traceCancellation?.Dispose();
            _traceCancellation = null;
            _lastDestination = destination;
            SetRunning(false);
        }
    }

    private static RouteMapReviewFixture ReviewFixture(string destination)
    {
        var name = RouteMapReviewFixture.Names.FirstOrDefault(fixture =>
            RouteMapReviewFixture.Create(fixture).Destination == destination) ?? "multi-country";
        var delay = int.TryParse(Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_ROUTE_MAP_DELAY"),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out var milliseconds) ? milliseconds : 15;
        return RouteMapReviewFixture.Create(name, TimeSpan.FromMilliseconds(Math.Clamp(milliseconds, 0, 5000)));
    }

    private void ReleaseLease()
    {
        _lease?.Dispose();
        _lease = null;
    }

    private void SetRunning(bool running)
    {
        TraceButton.Style = (Style)Application.Current.Resources[running ? "DefaultButtonStyle" : "AccentButtonStyle"];
        UpdateTraceButtonText();
        LiveAddress.Text = string.Empty;
        MapWaiting.Visibility = ShowIf(running);
        if (!running && _analysis is null)
        {
            MapEmptyText.Text = "No route to display.";
            MapEmptyText.Visibility = Visibility.Visible;
        }
        TraceProgress.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        TraceProgress.Value = 0;
        DatabaseUpdateButton.IsEnabled = !running && _downloadTask is not { IsCompleted: false };
    }

    private void UpdateTraceButtonText()
    {
        var same = _lastDestination is not null && RouteDestination.TryParse(DestinationBox.Text, out var current, out _)
            && current == _lastDestination;
        TraceButtonText.Text = _traceCancellation is not null ? "Cancel trace" : same ? "Trace again" : "Trace";
    }

    private void ClearResults()
    {
        _analysis = null;
        HopList.ItemsSource = null;
        HopListEmptyText.Visibility = Visibility.Visible;
        RouteHeader.Visibility = Visibility.Collapsed;
        MapView.SetRoute(null);
        MapEmptyText.Visibility = Visibility.Collapsed;
        ExcludeOverlay.Visibility = Visibility.Collapsed;
        HopSummary.Visibility = Visibility.Collapsed;
        CdnNote.Visibility = Visibility.Collapsed;
        SuspiciousNote.Visibility = Visibility.Collapsed;
        SilentHopsText.Visibility = Visibility.Collapsed;
        CdnFootnote.Visibility = Visibility.Collapsed;
    }

    private void ShowResult(RouteAnalysis analysis)
    {
        _analysis = analysis;
        RouteHeader.Visibility = Visibility.Visible;
        RouteTitleText.Text = RouteMapPresentation.Title(analysis);
        RouteStatusText.Text = RouteMapPresentation.Status(analysis.Trace);
        RouteStatusDot.Fill = (Brush)Application.Current.Resources[analysis.Trace.Outcome switch
        {
            RouteTraceOutcome.Reached => "SystemFillColorSuccessBrush",
            RouteTraceOutcome.NotReached => "SystemFillColorCautionBrush",
            _ => "SystemFillColorNeutralBrush"
        }];
        TracedAddressText.Text = RouteMapPresentation.TracedAddress(analysis.Trace);
        ShowRows(analysis);
        ExcludeOverlay.Visibility = ShowIf(analysis.Suspicious.Count != 0);
        MapView.SetOptions(ExcludeSuspiciousSwitch.IsOn, SmoothCornersSwitch.IsOn);
        MapView.SetRoute(analysis);
        var mapped = analysis.MappedHops(ExcludeSuspiciousSwitch.IsOn).Count;
        MapEmptyText.Text = IsUiReview || Store.IsInstalled
            ? "No hop on this route could be located, so there is nothing to map. The list shows every measured hop."
            : "Download the location databases to map this route. The list shows every measured hop.";
        MapEmptyText.Visibility = mapped == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshNotes();
    }

    private void ShowRows(RouteAnalysis analysis)
    {
        var selected = (HopList.SelectedItem as RouteHopRow)?.Number;
        var rows = analysis.Hops.Select(hop => RouteMapPresentation.Row(hop, ExcludeSuspiciousSwitch.IsOn)).ToList();
        HopList.ItemsSource = rows;
        HopSummary.Text = $"{rows.Count} measured · {rows.Count(row => row.IsAnswered)} replied";
        HopSummary.Visibility = ShowIf(rows.Count != 0);
        HopListEmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (selected is { } number) HopList.SelectedItem = rows.FirstOrDefault(row => row.Number == number);
        CdnFootnote.Visibility = rows.Any(row => row.CdnTag is not null) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshNotes()
    {
        if (_analysis is not { } analysis) return;
        var excluded = ExcludeSuspiciousSwitch.IsOn;
        var title = RouteMapPresentation.SuspiciousTitle(analysis, excluded);
        SuspiciousNote.Visibility = title is null ? Visibility.Collapsed : Visibility.Visible;
        SuspiciousTitleText.Text = title ?? string.Empty;
        SuspiciousDetailsPanel.Children.Clear();
        foreach (var line in RouteMapPresentation.SuspiciousDetails(analysis, excluded))
            SuspiciousDetailsPanel.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
        var cdn = RouteMapPresentation.CdnExplanation(analysis);
        CdnNote.Visibility = cdn is null ? Visibility.Collapsed : Visibility.Visible;
        CdnNoteText.Text = cdn ?? string.Empty;
        var silent = RouteMapPresentation.SilentHopsNote(analysis.Trace);
        SilentHopsText.Visibility = silent is null ? Visibility.Collapsed : Visibility.Visible;
        SilentHopsText.Text = silent ?? string.Empty;
    }

    private void MapSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        MapView.SetOptions(ExcludeSuspiciousSwitch.IsOn, SmoothCornersSwitch.IsOn);
        if (_analysis is null) return;
        ShowRows(_analysis);
        RefreshNotes();
        MapEmptyText.Visibility = _analysis.MappedHops(ExcludeSuspiciousSwitch.IsOn).Count == 0
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void HopList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        MapView.SelectHop((HopList.SelectedItem as RouteHopRow)?.Number);

    private void HopList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.Item is RouteHopRow row) AutomationProperties.SetName(args.ItemContainer, row.AccessibleText);
    }

    private void ZoomInButton_Click(object sender, RoutedEventArgs e) => MapView.ZoomIn();

    private void ZoomOutButton_Click(object sender, RoutedEventArgs e) => MapView.ZoomOut();

    private void FitRouteButton_Click(object sender, RoutedEventArgs e) => MapView.FitRoute();

    private void MapView_ViewportChanged(object? sender, EventArgs e)
    {
        var closest = MapView.IsAtClosestZoom;
        ZoomInButton.IsEnabled = !closest;
        ZoomOutButton.IsEnabled = !MapView.IsAtWorldZoom;
        ClosestZoomBadge.Visibility = closest ? Visibility.Visible : Visibility.Collapsed;
        var (km, pixels) = MapView.ScaleBar(120);
        ScaleBar.Width = Math.Max(1, pixels);
        ScaleText.Text = $"{km.ToString("N0", CultureInfo.CurrentCulture)} km";
        AutomationProperties.SetName(ScaleText, $"Scale: {ScaleText.Text}. The map is about {MapView.AcrossKm.ToString("N0", CultureInfo.CurrentCulture)} km across.");
    }

    private void RouteMapPage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var stacked = e.NewSize.Width < 1000;
        var stackAction = e.NewSize.Width < 600;
        Grid.SetRow(TraceButton, stackAction ? 1 : 0);
        Grid.SetColumn(TraceButton, stackAction ? 0 : 1);
        DestinationActions.RowSpacing = stackAction ? 6 : 0;
        DestinationActions.ColumnSpacing = stackAction ? 0 : 8;
        HopsColumn.Width = stacked ? new GridLength(0) : new GridLength(360);
        RouteBody.ColumnSpacing = stacked ? 0 : 16;
        Grid.SetColumn(DatabasePanel, stacked ? 0 : 1);
        Grid.SetRow(DatabasePanel, stacked ? 1 : 0);
        DatabasePanel.Margin = stacked ? new Thickness(0, 12, 0, 0) : new Thickness(0);
        Grid.SetColumn(HopsCard, stacked ? 0 : 1);
        Grid.SetRow(HopsCard, stacked ? 1 : 0);
        MapFrame.Height = Math.Clamp(e.NewSize.Height - 360, 360, 640);
    }

    private async void DatabaseUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (IsUiReview || _downloadTask is { IsCompleted: false }) return;
        var missing = !Store.IsInstalled;
        if (missing && await ConfirmDownloadAsync(offerTraceWithout: false) != ContentDialogResult.Primary) return;
        var kinds = missing ? DbIpDatabaseStore.AllKinds : Store.DueKinds() is { Count: > 0 } due ? due : DbIpDatabaseStore.AllKinds;
        await RunDownloadAsync(kinds, foreground: true);
    }

    private void DownloadCancelButton_Click(object sender, RoutedEventArgs e) => _downloadCancellation?.Cancel();

    private void StartBackgroundRefreshIfDue()
    {
        if (IsUiReview || _backgroundRefreshAttempted || _downloadTask is { IsCompleted: false } || !Store.IsInstalled) return;
        var due = Store.DueKinds();
        if (due.Count == 0 || UpdateConnectionCost.IsMeteredOrUnknown()) return;
        _backgroundRefreshAttempted = true;
        _ = RunDownloadAsync(due, foreground: false);
    }

    private async Task RunDownloadAsync(IReadOnlyCollection<DbIpDatabaseKind> kinds, bool foreground)
    {
        if (kinds.Count == 0) return;
        _foregroundDownload = foreground;
        DownloadWasCancelled = false;
        DatabaseSummary.Visibility = Visibility.Collapsed;
        DatabaseCard.Visibility = Visibility.Visible;
        _downloadCancellation = new CancellationTokenSource();
        DownloadProgress.Visibility = Visibility.Visible;
        DownloadProgress.Value = 0;
        DownloadCancelButton.Visibility = Visibility.Visible;
        DatabaseUpdateButton.IsEnabled = false;
        DatabaseText.Text = foreground ? "Starting the download from DB-IP..." : "Refreshing the 30-day-old location databases in the background...";
        var progress = new Progress<DbIpDownloadProgress>(item =>
        {
            var name = item.Kind == DbIpDatabaseKind.City ? "IP to City Lite" : "IP to ASN Lite";
            DownloadProgress.Value = item.TotalBytes is > 0 and var total ? (double)item.BytesReceived / total : 0;
            DownloadProgress.IsIndeterminate = item.TotalBytes is null;
            DatabaseText.Text = item.TotalBytes is { } size
                ? $"Downloading {name}: {Megabytes(item.BytesReceived)} of {Megabytes(size)}..."
                : $"Downloading {name}: {Megabytes(item.BytesReceived)}...";
        });
        var task = Store.UpdateAsync(kinds, progress, _downloadCancellation.Token);
        _downloadTask = task;
        string? outcome = null;
        try
        {
            var result = await task;
            outcome = result.Succeeded ? null : "Download failed. The previous databases, if any, are still used.";
        }
        catch (OperationCanceledException)
        {
            DownloadWasCancelled = true;
            if (!foreground) _backgroundRefreshAttempted = false;
            outcome = "Download cancelled. The previous databases, if any, are still used.";
        }
        finally
        {
            _downloadCancellation?.Dispose();
            _downloadCancellation = null;
            _foregroundDownload = false;
            DownloadProgress.Visibility = Visibility.Collapsed;
            DownloadCancelButton.Visibility = Visibility.Collapsed;
            UpdateDatabaseCard(outcome);
        }
        if (_analysis is { } analysis && _traceTask is not { IsCompleted: false })
            ShowResult(RouteAnalyzer.Analyze(analysis.Trace, Store, _cdn));
    }

    private void UpdateDatabaseCard(string? outcome = null)
    {
        DatabaseUpdateButton.IsEnabled = _traceTask is not { IsCompleted: false };
        if (IsUiReview)
        {
            DatabaseText.Text = "UI review uses synthetic locations and network operators. No probes are sent and no database is downloaded.";
            DatabaseUpdateButton.Visibility = Visibility.Collapsed;
            AttributionText.Text = "Synthetic review data · DB-IP Lite databases, CC BY 4.0, are used on real traces · Basemap: Natural Earth (public domain)";
            return;
        }
        var now = DateTimeOffset.UtcNow;
        var city = Store.GetInfo(DbIpDatabaseKind.City);
        var asn = Store.GetInfo(DbIpDatabaseKind.Asn);
        var installed = city.Installed && asn.Installed;
        var status = installed || city.Installed || asn.Installed
            ? RouteMapPresentation.DatabaseStatus(city, asn, now, UpdateConnectionCost.IsMeteredOrUnknown())
            : "Hop locations and network operators come from DB-IP's free Lite databases, stored and looked up only on this PC. "
              + "They're downloaded on first use (about 65 MB, about 130 MB on disk) and refreshed every 30 days.";
        DatabaseText.Text = outcome is null ? status : $"{outcome} {status}";
        var due = city.IsDue(now) || asn.IsDue(now) || city.LastError is not null || asn.LastError is not null;
        var compact = installed && !due && outcome is null && _downloadTask is not { IsCompleted: false };
        var month = new[] { city.BuildDate, asn.BuildDate }.Where(date => date is not null).Max();
        DatabaseEdition.Text = month is { } edition ? $"City & ASN · {edition.ToString("MMM yyyy", CultureInfo.CurrentCulture)}" : "City & ASN";
        DatabaseDetails.Text = status;
        DatabaseSummary.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        DatabaseCard.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        DatabaseUpdateButton.Visibility = due ? Visibility.Visible : Visibility.Collapsed;
        DatabaseUpdateButtonText.Text = installed ? "Update now" : "Download databases";
        AttributionText.Text = (month is { } built
            ? $"DB-IP Lite databases ({built.ToString("MMMM yyyy", CultureInfo.CurrentCulture)}), " : "DB-IP Lite databases, ")
            + "CC BY 4.0, looked up only on this PC · Basemap: Natural Earth (public domain)";
    }

    private async Task<ContentDialogResult> ConfirmDownloadAsync(bool offerTraceWithout)
    {
        var content = new StackPanel { Spacing = 8 };
        foreach (var text in new[]
                 {
                     "Route map estimates hop locations and network operators with DB-IP's free IP to City Lite and IP to ASN Lite databases.",
                     "FingVibe downloads them from download.db-ip.com: about 60 MB and 5 MB compressed, about 130 MB on disk. They're refreshed every 30 days; automatic refreshes use only unmetered connections.",
                     "Lookups happen only on this PC. Traced addresses are never sent to an online lookup service.",
                     "License: Creative Commons Attribution 4.0 (CC BY 4.0). IP Geolocation by DB-IP."
                 })
            content.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        var link = new HyperlinkButton { NavigateUri = LiteLicenseUri, Padding = new Thickness(0, 4, 0, 4) };
        var linkContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        linkContent.Children.Add(new TextBlock { Text = "DB-IP Lite license and details" });
        linkContent.Children.Add(new FontIcon { Style = (Style)Application.Current.Resources["ExternalLinkIconStyle"] });
        link.Content = linkContent;
        AutomationProperties.SetName(link, "DB-IP Lite license and details (opens in browser)");
        content.Children.Add(link);
        var dialog = new ContentDialog
        {
            Title = "Download location databases?",
            Content = new ScrollViewer { Content = content },
            PrimaryButtonText = offerTraceWithout ? "Download and trace" : "Download",
            SecondaryButtonText = offerTraceWithout ? "Trace without locations" : string.Empty,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };
        return await dialog.ShowAsync();
    }

    private static string Megabytes(long bytes) =>
        $"{(bytes / 1_000_000d).ToString("0.0", CultureInfo.CurrentCulture)} MB";

    private static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..];
}
