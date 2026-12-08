using FingVibe.Core.Networking;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace FingVibe.App;

/// <summary>
/// One row per provider with its consumer and business/infrastructure services side by side. A service name opens
/// its status page in the browser; its status line selects it for the details panel below the table.
/// </summary>
public sealed partial class ServiceStatusPage : UserControl
{
    private const double NarrowTableWidth = 860;
    private const double NarrowHeaderWidth = 720;
    private static readonly HttpClient ProviderStatusHttp = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };
    private readonly AccessibilitySettings _accessibility = new();
    private readonly UISettings _uiSettings = new();
    private readonly ServiceStatusPageModel _model = new(
        Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW") == "1"
            ? new ControlledServiceStatusSource(TimeProvider.System)
            : new OfficialServiceStatusSource(ProviderStatusHttp),
        TimeProvider.System);
    private CancellationTokenSource? _load;
    private bool _open;
    private bool _focusPending;
    private bool _userSelected;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _focusGuard;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _ageTimer;
    private readonly List<(string EntryId, TextBlock Text)> _providerTimes = [];
    private bool? _narrow;
    private string? _selectedId;

    public ServiceStatusPage()
    {
        InitializeComponent();
        RevealLinkIconOnInteraction(DetailsLink, DetailsLinkIcon);
        _ageTimer = DispatcherQueue.CreateTimer();
        _ageTimer.Interval = TimeSpan.FromSeconds(30);
        _ageTimer.IsRepeating = true;
        _ageTimer.Tick += (_, _) => UpdateRelativeTimes();
        Loaded += (_, _) => _uiSettings.ColorValuesChanged += ColorsChanged;
        Unloaded += (_, _) =>
        {
            _uiSettings.ColorValuesChanged -= ColorsChanged;
            StopForNavigation();
        };
        ActualThemeChanged += (_, _) => Render();
        Render();
    }

    public event EventHandler? BackRequested;

    /// <summary>Raised after each load so the Network page can summarize the latest provider reports.</summary>
    public event EventHandler<ServiceStatusOverview>? OverviewChanged;

    public ServiceStatusOverview Overview => _model.Overview;

    public async Task OpenAsync()
    {
        _open = true;
        _ageTimer.Start();
        FocusRefreshButton();
        await LoadAsync(refresh: false);
    }

    public void StopForNavigation()
    {
        _open = false;
        _focusPending = false;
        _focusGuard?.Stop();
        _ageTimer.Stop();
        _load?.Cancel();
    }

    private void FocusRefreshButton()
    {
        _focusPending = true;
        TryFocusRefresh();
        // The page (and on a first visit its Tools host) was collapsed until this open, so its template can need
        // several layout passes; meanwhile the shell may move focus away from the link that opened this page.
        // For about a second, restore Refresh focus whenever focus is not already inside this page.
        _focusGuard?.Stop();
        var timer = _focusGuard = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(100);
        var ticks = 0;
        timer.Tick += (_, _) =>
        {
            if (!_open || ++ticks >= 10)
            {
                timer.Stop();
                _focusPending = false;
                return;
            }
            if (!FocusIsInsidePage()) _focusPending = true;
            TryFocusRefresh();
        };
        timer.Start();
    }

    private bool FocusIsInsidePage()
    {
        if (XamlRoot is null || FocusManager.GetFocusedElement(XamlRoot) is not DependencyObject focused) return false;
        for (var current = focused; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, this)) return true;
        }
        return false;
    }

    private bool TryFocusRefresh()
    {
        if (!_focusPending) return true;
        if (!IsLoaded || !RefreshButton.IsEnabled || !RefreshButton.Focus(FocusState.Programmatic)) return false;
        _focusPending = false;
        return true;
    }

    private async Task LoadAsync(bool refresh)
    {
        _load?.Cancel();
        using var load = _load = new CancellationTokenSource();
        RefreshButton.IsEnabled = false;
        RefreshProgress.IsActive = true;
        RetrievalText.Text = "Retrieving...";
        try
        {
            await _model.LoadAsync(refresh, load.Token);
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(_load, load))
            {
                _load = null;
                RefreshButton.IsEnabled = true;
                RefreshProgress.IsActive = false;
                Render();
                OverviewChanged?.Invoke(this, _model.Overview);
                if (_open) TryFocusRefresh();
            }
        }
    }

    private void ColorsChanged(UISettings sender, object args) => DispatcherQueue.TryEnqueue(Render);

    private void BackButton_Click(object sender, RoutedEventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);

    private async void RefreshButton_Click(object sender, RoutedEventArgs e) => await LoadAsync(refresh: true);

    private void PageLayout_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var beside = e.NewSize.Width >= NarrowHeaderWidth * _uiSettings.TextScaleFactor;
        Grid.SetRow(RefreshControls, beside ? 0 : 1);
        Grid.SetColumn(RefreshControls, beside ? 1 : 0);
        Grid.SetColumnSpan(RefreshControls, beside ? 1 : 2);
        RefreshControls.HorizontalAlignment = beside ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        RefreshControls.Margin = new Thickness(0, beside ? 0 : 12, 0, 0);
    }

    private void TableCard_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var narrow = e.NewSize.Width < NarrowTableWidth * _uiSettings.TextScaleFactor;
        if (_narrow == narrow) return;
        _narrow = narrow;
        RenderEntries();
    }

    private void UpdateRelativeTimes()
    {
        if (_load is null) RetrievalText.Text = _model.RetrievalText;
        var rows = _model.AllRows.ToDictionary(row => row.Entry.Id);
        foreach (var (entryId, text) in _providerTimes)
            text.Text = rows[entryId].ProviderTime ?? "";
    }

    private void Render()
    {
        if (_load is null) RetrievalText.Text = _model.RetrievalText;
        RequestErrorText.Text = _model.RequestError ?? "";
        RequestErrorText.Visibility = _model.RequestError is null ? Visibility.Collapsed : Visibility.Visible;
        var rows = _model.AllRows;
        SummaryText.Text = _model.Snapshot?.RetrievedAt is null ? "" : _model.Summary;
        // Only attention colors the summary; an all-clear summary stays quiet like the healthy rows.
        if (rows.Any(ServiceStatusPresentation.NeedsAttention) && !_accessibility.HighContrast)
            SummaryText.Foreground = ToneBrush(ServiceStatusTone.Attention);
        else
            SummaryText.ClearValue(TextBlock.ForegroundProperty);
        RenderEntries();
    }

    private void RenderEntries()
    {
        var narrow = _narrow == true;
        HeaderRow.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        EntriesPanel.Children.Clear();
        _providerTimes.Clear();
        var rows = _model.AllRows;
        // Details open for the user's choice, otherwise for the first service that needs attention; a healthy page
        // has nothing to explain, so no row is highlighted until the user asks.
        if (!_userSelected || rows.All(row => row.Entry.Id != _selectedId))
        {
            _userSelected = false;
            _selectedId = rows.FirstOrDefault(ServiceStatusPresentation.NeedsAttention)?.Entry.Id;
        }
        var groups = rows.GroupBy(row => row.Entry.Provider).ToList();
        for (var index = 0; index < groups.Count; index++)
        {
            var providerRows = groups[index].ToList();
            var selected = providerRows.Any(row => row.Entry.Id == _selectedId);
            var row = narrow ? NarrowProvider(groups[index].Key, providerRows) : WideProvider(groups[index].Key, providerRows);
            row.Style = RowStyle(selected ? "ServiceStatusSelectedRowStyle" : "ServiceStatusRowStyle");
            row.BorderThickness = new Thickness(0, 0, 0, index == groups.Count - 1 ? 0 : 1);
            EntriesPanel.Children.Add(row);
        }
        RenderDetails(rows.FirstOrDefault(row => row.Entry.Id == _selectedId));
    }

    // Name and status share one line per service; columns match the header row so statuses align down the table.
    private Grid WideProvider(string provider, IReadOnlyList<ServiceStatusRow> rows)
    {
        var grid = new Grid { Padding = new Thickness(20, 10, 20, 10), ColumnSpacing = 16 };
        foreach (var width in new[]
        {
            new GridLength(140), new GridLength(200), new GridLength(1, GridUnitType.Star),
            new GridLength(200), new GridLength(1, GridUnitType.Star)
        })
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        }
        grid.Children.Add(ProviderIdentity(provider));
        foreach (var row in rows)
        {
            var column = row.Entry.Category == ServiceStatusCategory.Consumer ? 1 : 3;
            var link = ServiceLink(row);
            link.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(link, column);
            grid.Children.Add(link);
            var state = StateButton(row);
            state.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(state, column + 1);
            grid.Children.Add(state);
        }
        return grid;
    }

    private Grid NarrowProvider(string provider, IReadOnlyList<ServiceStatusRow> rows)
    {
        var grid = new Grid { Padding = new Thickness(16, 12, 16, 12), RowSpacing = 10 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(ProviderIdentity(provider));
        foreach (var row in rows)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var cell = new StackPanel { Spacing = 2 };
            cell.Children.Add(new TextBlock
            {
                Text = row.Entry.Category == ServiceStatusCategory.Consumer ? "Consumer" : "Business / infrastructure",
                FontSize = 12, Style = RowStyle("ServiceStatusSecondaryTextStyle")
            });
            cell.Children.Add(ServiceLink(row));
            cell.Children.Add(StateButton(row));
            Grid.SetRow(cell, grid.RowDefinitions.Count - 1);
            grid.Children.Add(cell);
        }
        return grid;
    }
    private Grid ProviderIdentity(string provider)
    {
        var identity = new Grid { ColumnSpacing = 8, VerticalAlignment = VerticalAlignment.Center };
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var badge = new Border
        {
            Style = RowStyle("ServiceStatusProviderBadgeStyle"),
            Child = new TextBlock
            {
                Text = provider switch
                {
                    "Microsoft" => "MS", "Google" => "G", "Amazon" => "AM",
                    "Cloudflare" => "CF", "Apple" => "AP", "GitHub" => "GH",
                    _ => provider[..1]
                },
                Style = RowStyle("ServiceStatusProviderInitialsStyle"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        AutomationProperties.SetAccessibilityView(badge, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        identity.Children.Add(badge);
        var name = new TextBlock
        {
            Text = provider, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAutomationId(name, $"ServiceStatusProvider-{provider}");
        Grid.SetColumn(name, 1);
        identity.Children.Add(name);
        return identity;
    }

    // The external-link icon sits immediately after the service name so it reads as that service's link.
    private HyperlinkButton ServiceLink(ServiceStatusRow row)
    {
        var name = new TextBlock { Text = row.Entry.Service, Style = RowStyle("ServiceStatusServiceNameStyle") };
        AutomationProperties.SetAutomationId(name, $"ServiceStatusService-{row.Entry.Id}");
        AutomationProperties.SetHelpText(name, row.AccessibleName);
        var icon = new FontIcon { Style = (Style)Application.Current.Resources["ExternalLinkIconStyle"], Opacity = 0 };
        var link = new HyperlinkButton
        {
            NavigateUri = row.Link, Padding = new Thickness(0, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Left,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6,
                Children = { name, icon }
            }
        };
        AutomationProperties.SetName(link, $"{row.LinkLabel} for {row.Entry.Provider} {row.Entry.Service} (opens in browser)");
        AutomationProperties.SetAutomationId(link, $"ServiceStatusLink-{row.Entry.Id}");
        ToolTipService.SetToolTip(link, row.Link.AbsoluteUri);
        RevealLinkIconOnInteraction(link, icon);
        return link;
    }

    private static void RevealLinkIconOnInteraction(HyperlinkButton link, FontIcon icon)
    {
        var pointerOver = false;
        // Opacity reserves the icon's space so hovering does not shift adjacent columns.
        void Update() => icon.Opacity = pointerOver || link.FocusState == FocusState.Keyboard ? 1 : 0;
        link.PointerEntered += (_, _) => { pointerOver = true; Update(); };
        link.PointerExited += (_, _) => { pointerOver = false; Update(); };
        link.PointerCanceled += (_, _) => { pointerOver = false; Update(); };
        link.GotFocus += (_, _) => Update();
        link.LostFocus += (_, _) => Update();
    }

    private Button StateButton(ServiceStatusRow row)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = row.Tone == ServiceStatusTone.Good ? 4 : 8 };
        if (row.Tone != ServiceStatusTone.Good) line.Children.Add(Dot(row.Tone));
        var headline = Headline(row);
        AutomationProperties.SetAutomationId(headline, $"ServiceStatusReport-{row.Entry.Id}");
        line.Children.Add(headline);
        // The provider's own report time keeps freshness visible without opening details.
        if (row.ProviderTime is { } time)
        {
            var timeText = new TextBlock
            {
                Text = time, Style = RowStyle("ServiceStatusSecondaryTextStyle"), VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetAutomationId(timeText, $"ServiceStatusTime-{row.Entry.Id}");
            line.Children.Add(timeText);
            _providerTimes.Add((row.Entry.Id, timeText));
        }
        var button = new Button { Style = RowStyle("ServiceStatusStateButtonStyle"), Content = line };
        AutomationProperties.SetName(button, $"Show details for {row.Entry.Provider} {row.Entry.Service}: {row.Headline}");
        AutomationProperties.SetAutomationId(button, $"ServiceStatusState-{row.Entry.Id}");
        ToolTipService.SetToolTip(button, $"{row.Headline} · {row.TimestampLine} · Show details");
        button.Click += (_, _) =>
        {
            _selectedId = row.Entry.Id;
            _userSelected = true;
            RenderEntries();
            DetailsPanel.StartBringIntoView();
        };
        return button;
    }

    private void RenderDetails(ServiceStatusRow? row)
    {
        DetailsPanel.Visibility = row is null ? Visibility.Collapsed : Visibility.Visible;
        if (row is null) return;
        DetailsTitle.Text = $"{row.Entry.Provider} {row.Entry.Service} - {row.CategoryText}";
        ApplyDot(DetailsDot, row.Tone);
        DetailsHeadline.Text = row.Headline;
        if (UsesThemeColors(row.Tone)) DetailsHeadline.ClearValue(TextBlock.ForegroundProperty);
        else DetailsHeadline.Foreground = ToneBrush(row.Tone);
        DetailsDetail.Text = row.Detail;
        DetailsSource.Text = $"Source: {row.SourceLine} · {row.TimestampLine}";
        var recovery = row.State switch
        {
            ProviderReportState.Unavailable or ProviderReportState.Malformed =>
                "Service status is unknown; this is not evidence of an outage. Use Refresh reports to retry.",
            ProviderReportState.Stale => "This report is not current. Use Refresh reports to retry.",
            _ => null
        };
        DetailsRecovery.Text = recovery ?? "";
        DetailsRecovery.Visibility = recovery is null ? Visibility.Collapsed : Visibility.Visible;
        DetailsLink.NavigateUri = row.Link;
        DetailsLinkText.Text = row.LinkLabel == "View incident" ? "View incident" : "Open status page";
        AutomationProperties.SetName(DetailsLink, $"{DetailsLinkText.Text} for {row.Entry.Provider} {row.Entry.Service} (opens in browser)");
        ToolTipService.SetToolTip(DetailsLink, row.Link.AbsoluteUri);
    }

    // Healthy statuses use a quiet checkmark; attention states retain their full headline.
    private TextBlock Headline(ServiceStatusRow row)
    {
        var style = row.Tone == ServiceStatusTone.Good ? "ServiceStatusQuietHeadlineStyle" : "ServiceStatusPrimaryHeadlineStyle";
        var headline = new TextBlock { Text = row.CompactHeadline, Style = RowStyle(style), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(headline, row.Headline);
        if (row.Tone != ServiceStatusTone.Neutral && !_accessibility.HighContrast) headline.Foreground = ToneBrush(row.Tone);
        return headline;
    }

    private Ellipse Dot(ServiceStatusTone tone)
    {
        var dot = new Ellipse
        {
            Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
        };
        AutomationProperties.SetAccessibilityView(dot, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        ApplyDot(dot, tone);
        return dot;
    }

    // Neutral and high-contrast states use theme styles; color alone never carries the state.
    private void ApplyDot(Ellipse dot, ServiceStatusTone tone)
    {
        dot.ClearValue(Shape.FillProperty);
        if (tone == ServiceStatusTone.Neutral) dot.Style = RowStyle("ServiceStatusNeutralDotStyle");
        else if (_accessibility.HighContrast) dot.Style = RowStyle("ServiceStatusHighContrastDotStyle");
        else
        {
            dot.ClearValue(StyleProperty);
            dot.Fill = ToneBrush(tone);
        }
    }

    private bool UsesThemeColors(ServiceStatusTone tone) => tone == ServiceStatusTone.Neutral || _accessibility.HighContrast;

    private SolidColorBrush ToneBrush(ServiceStatusTone tone)
    {
        var dark = ActualTheme == ElementTheme.Dark;
        return new SolidColorBrush(tone == ServiceStatusTone.Good
            ? dark ? Color.FromArgb(255, 108, 203, 95) : Color.FromArgb(255, 15, 123, 15)
            : dark ? Color.FromArgb(255, 252, 225, 0) : Color.FromArgb(255, 157, 93, 0));
    }

    private Style RowStyle(string key) => (Style)Resources[key];
}
