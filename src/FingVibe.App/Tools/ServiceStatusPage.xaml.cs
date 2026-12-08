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
/// its status page in the browser; its status symbol opens details inside the provider row.
/// Reports needing attention are promoted above the complete provider directory.
/// </summary>
public sealed partial class ServiceStatusPage : UserControl
{
    private const double NarrowDirectoryWidth = 860;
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
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _focusGuard;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _ageTimer;
    private readonly List<(string EntryId, TextBlock Text)> _providerTimes = [];
    private readonly Dictionary<string, Expander> _providerExpanders = new(StringComparer.Ordinal);
    private bool? _narrow;
    private string? _selectedId;
    private string? _expandedProvider;
    private Expander? _detailsOwner;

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

    private void ReportList_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var narrow = e.NewSize.Width < NarrowDirectoryWidth * _uiSettings.TextScaleFactor;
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
        if (rows.Any(ServiceStatusPresentation.NeedsAttention) && !_accessibility.HighContrast)
            SummaryText.Foreground = ToneBrush(ServiceStatusTone.Attention);
        else
            SummaryText.ClearValue(TextBlock.ForegroundProperty);
        CoverageText.Text = _model.Snapshot?.RetrievedAt is null
            ? "Reports have not been retrieved yet."
            : ServiceStatusPresentation.DirectorySummary(rows);
        RenderEntries();
    }

    private void RenderEntries()
    {
        if (_detailsOwner is { } owner) owner.Content = null;
        else if (DetailsPanel.Parent is Panel panel) panel.Children.Remove(DetailsPanel);
        _detailsOwner = null;
        EntriesPanel.Children.Clear();
        AttentionPanel.Children.Clear();
        _providerExpanders.Clear();
        _providerTimes.Clear();
        var rows = _model.AllRows;
        var attention = rows.Where(ServiceStatusPresentation.NeedsAttention)
            .OrderBy(row => row.State == ProviderReportState.Incident ? 0 : 1).ToList();
        AttentionSection.Visibility = attention.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var row in attention) AttentionPanel.Children.Add(AttentionCard(row));
        foreach (var group in rows.GroupBy(row => row.Entry.Provider))
        {
            var providerRows = group.ToList();
            var expander = new Expander
            {
                Style = RowStyle("ServiceStatusProviderStyle"),
                Header = _narrow == true ? NarrowProvider(group.Key, providerRows) : WideProvider(group.Key, providerRows)
            };
            AutomationProperties.SetAutomationId(expander, $"ServiceStatusProviderReports-{group.Key}");
            AutomationProperties.SetName(expander, $"{group.Key} provider reports");
            expander.Expanding += (_, _) => ShowDetails(expander,
                providerRows.FirstOrDefault(row => row.Entry.Id == _selectedId)
                ?? providerRows.FirstOrDefault(ServiceStatusPresentation.NeedsAttention) ?? providerRows[0]);
            expander.Collapsed += (_, _) =>
            {
                if (_expandedProvider == group.Key) _expandedProvider = null;
            };
            _providerExpanders.Add(group.Key, expander);
            EntriesPanel.Children.Add(expander);
        }
        var selected = rows.FirstOrDefault(row => row.Entry.Id == _selectedId);
        if (selected is not null && _expandedProvider == selected.Entry.Provider)
        {
            ShowDetails(_providerExpanders[selected.Entry.Provider], selected);
        }
        else RenderDetails(null);
    }

    private Grid WideProvider(string provider, IReadOnlyList<ServiceStatusRow> rows)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        foreach (var width in new[]
        {
            new GridLength(160), new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star)
        })
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        }
        grid.Children.Add(ProviderIdentity(provider));
        foreach (var row in rows)
        {
            var pair = ServiceCell(row);
            Grid.SetColumn(pair, row.Entry.Category == ServiceStatusCategory.Consumer ? 1 : 2);
            grid.Children.Add(pair);
        }
        return grid;
    }

    private Grid NarrowProvider(string provider, IReadOnlyList<ServiceStatusRow> rows)
    {
        var grid = new Grid { RowSpacing = 8 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(ProviderIdentity(provider));
        foreach (var row in rows)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var cell = ServiceCell(row);
            Grid.SetRow(cell, grid.RowDefinitions.Count - 1);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private Border ServiceCell(ServiceStatusRow row)
    {
        var cell = new Grid { ColumnSpacing = 8, VerticalAlignment = VerticalAlignment.Center };
        cell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        cell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cell.Children.Add(StateButton(row));
        var link = ServiceLink(row);
        link.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(link, 1);
        cell.Children.Add(link);
        if (ProviderTime(row) is { } time)
        {
            Grid.SetColumn(time, 2);
            cell.Children.Add(time);
        }
        var message = MessageButton(row);
        Grid.SetRow(message, 1);
        Grid.SetColumn(message, 1);
        Grid.SetColumnSpan(message, 2);
        cell.Children.Add(message);
        var chip = new Border { Style = RowStyle("ServiceStatusChipStyle"), Child = cell };
        AutomationProperties.SetAutomationId(chip, $"ServiceStatusChip-{row.Entry.Id}");
        if (row.Tone != ServiceStatusTone.Neutral && !_accessibility.HighContrast)
        {
            var color = ToneBrush(row.Tone).Color;
            chip.BorderBrush = new SolidColorBrush(color) { Opacity = 0.4 };
            chip.Background = new SolidColorBrush(color) { Opacity = 0.06 };
        }
        return chip;
    }

    private Border ProviderBadge(string provider) => new()
    {
        Style = RowStyle("ServiceStatusProviderBadgeStyle"),
        VerticalAlignment = VerticalAlignment.Center,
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

    private Grid ProviderIdentity(string provider)
    {
        var identity = new Grid { ColumnSpacing = 8, VerticalAlignment = VerticalAlignment.Center };
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var badge = ProviderBadge(provider);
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
            Content = LinkContent(name, icon)
        };
        AutomationProperties.SetName(link, $"{row.LinkLabel} for {row.Entry.Provider} {row.Entry.Service} (opens in browser)");
        AutomationProperties.SetAutomationId(link, $"ServiceStatusLink-{row.Entry.Id}");
        ToolTipService.SetToolTip(link, row.Link.AbsoluteUri);
        RevealLinkIconOnInteraction(link, icon);
        return link;
    }

    private static Grid LinkContent(TextBlock name, FontIcon icon)
    {
        var content = new Grid { ColumnSpacing = 6 };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.Children.Add(name);
        Grid.SetColumn(icon, 1);
        content.Children.Add(icon);
        return content;
    }

    private TextBlock? ProviderTime(ServiceStatusRow row, bool attentionCard = false)
    {
        if (row.ProviderTime is not { } time) return null;
        var text = new TextBlock
        {
            Text = time, Style = RowStyle("ServiceStatusSecondaryTextStyle"), FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap
        };
        AutomationProperties.SetAutomationId(text,
            $"ServiceStatus{(attentionCard ? "AttentionTime" : "Time")}-{row.Entry.Id}");
        _providerTimes.Add((row.Entry.Id, text));
        return text;
    }

    private Border AttentionCard(ServiceStatusRow row)
    {
        var narrow = _narrow == true;
        var layout = new Grid { ColumnSpacing = 16, RowSpacing = 8 };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(180) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.Children.Add(ProviderBadge(row.Entry.Provider));
        var identity = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        var select = new Button
        {
            Content = new TextBlock { Text = row.Entry.Service, Style = RowStyle("ServiceStatusServiceNameStyle") },
            Style = RowStyle("ServiceStatusStateButtonStyle")
        };
        AutomationProperties.SetName(select, $"Show details for {row.Entry.Provider} {row.Entry.Service}: {row.Headline}");
        AutomationProperties.SetAutomationId(select, $"ServiceStatusAttentionSelect-{row.Entry.Id}");
        select.Click += (_, _) => SelectService(row.Entry.Id);
        identity.Children.Add(select);
        identity.Children.Add(new TextBlock
        {
            Text = row.Entry.Provider, FontSize = 12, Style = RowStyle("ServiceStatusSecondaryTextStyle")
        });
        Grid.SetColumn(identity, 1);
        layout.Children.Add(identity);
        var message = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var headline = Headline(row);
        AutomationProperties.SetAutomationId(headline, $"ServiceStatusAttentionHeadline-{row.Entry.Id}");
        message.Children.Add(headline);
        var detail = new TextBlock
        {
            Text = row.State == ProviderReportState.Incident ? row.Detail : RecoveryText(row) ?? row.Detail,
            Style = RowStyle("ServiceStatusSecondaryTextStyle"),
            TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1
        };
        ToolTipService.SetToolTip(message, $"{row.Headline}\n{detail.Text}\n{row.TimestampLine}");
        message.Children.Add(detail);
        Grid.SetColumn(message, 2);
        layout.Children.Add(message);
        var actions = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        if (ProviderTime(row, attentionCard: true) is { } age) actions.Children.Add(age);
        var link = new HyperlinkButton
        {
            NavigateUri = row.Link, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left,
            Content = LinkContent(new TextBlock { Text = "Open official report" },
                new FontIcon { Style = (Style)Application.Current.Resources["ExternalLinkIconStyle"] })
        };
        AutomationProperties.SetName(link, $"Open official report for {row.Entry.Provider} {row.Entry.Service} (opens in browser)");
        AutomationProperties.SetAutomationId(link, $"ServiceStatusAttentionLink-{row.Entry.Id}");
        ToolTipService.SetToolTip(link, row.Link.AbsoluteUri);
        actions.Children.Add(link);
        Grid.SetColumn(actions, 3);
        layout.Children.Add(actions);
        if (narrow)
        {
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumnSpan(identity, 3);
            Grid.SetColumn(message, 0);
            Grid.SetColumnSpan(message, 3);
            Grid.SetRow(message, 1);
            Grid.SetRow(actions, 1);
        }
        var card = new Border
        {
            Style = (Style)Application.Current.Resources["ScannerSummaryCardStyle"],
            BorderThickness = new Thickness(3, 1, 1, 1), Padding = new Thickness(16, 10, 16, 10), Child = layout
        };
        if (!_accessibility.HighContrast) card.BorderBrush = ToneBrush(ServiceStatusTone.Attention);
        AutomationProperties.SetAutomationId(card, $"ServiceStatusAttentionCard-{row.Entry.Id}");
        return card;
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
        FrameworkElement symbol;
        if (row.Tone == ServiceStatusTone.Good)
        {
            var checkmark = Headline(row);
            AutomationProperties.SetAutomationId(checkmark, $"ServiceStatusReport-{row.Entry.Id}");
            symbol = checkmark;
        }
        else
        {
            symbol = Dot(row.Tone);
        }
        var button = new Button
        {
            Style = RowStyle("ServiceStatusStateButtonStyle"), Content = symbol,
            Width = 20 * _uiSettings.TextScaleFactor, Height = 24 * _uiSettings.TextScaleFactor,
            VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center
        };
        AutomationProperties.SetName(button, $"Show details for {row.Entry.Provider} {row.Entry.Service}: {row.Headline}");
        AutomationProperties.SetAutomationId(button, $"ServiceStatusState-{row.Entry.Id}");
        ToolTipService.SetToolTip(button, $"{row.Headline} · {row.TimestampLine} · Show details");
        button.Click += (_, _) => SelectService(row.Entry.Id);
        return button;
    }

    private Button MessageButton(ServiceStatusRow row)
    {
        var line = new Grid { ColumnSpacing = 4 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var category = new TextBlock
        {
            Text = row.Entry.Category == ServiceStatusCategory.Consumer ? "Consumer" : "Business / infrastructure",
            Style = RowStyle("ServiceStatusSecondaryTextStyle"), FontSize = 12, TextWrapping = TextWrapping.NoWrap
        };
        AutomationProperties.SetAutomationId(category, $"ServiceStatusCategory-{row.Entry.Id}");
        line.Children.Add(category);
        if (row.Tone != ServiceStatusTone.Good)
        {
            category.Text += " ·";
            var headline = Headline(row);
            headline.FontSize = 12;
            Grid.SetColumn(headline, 1);
            AutomationProperties.SetAutomationId(headline, $"ServiceStatusReport-{row.Entry.Id}");
            line.Children.Add(headline);
        }
        var button = new Button
        {
            Style = RowStyle("ServiceStatusStateButtonStyle"), Content = line,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(button, $"Show details for {row.Entry.Provider} {row.Entry.Service}: {row.Headline}");
        AutomationProperties.SetAutomationId(button, $"ServiceStatusMessage-{row.Entry.Id}");
        ToolTipService.SetToolTip(button, $"{row.Headline} · {row.TimestampLine} · Show details");
        button.Click += (_, _) => SelectService(row.Entry.Id);
        return button;
    }

    private void SelectService(string entryId)
    {
        var row = _model.AllRows.Single(row => row.Entry.Id == entryId);
        ShowDetails(_providerExpanders[row.Entry.Provider], row);
        DetailsPanel.StartBringIntoView();
    }

    private void ShowDetails(Expander expander, ServiceStatusRow row)
    {
        foreach (var other in _providerExpanders.Values)
            if (other != expander) other.IsExpanded = false;
        if (_detailsOwner != expander)
        {
            if (_detailsOwner is { } owner) owner.Content = null;
            expander.Content = DetailsPanel;
            _detailsOwner = expander;
        }
        _selectedId = row.Entry.Id;
        _expandedProvider = row.Entry.Provider;
        RenderDetails(row);
        expander.IsExpanded = true;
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
        var recovery = RecoveryText(row);
        DetailsRecovery.Text = recovery ?? "";
        DetailsRecovery.Visibility = recovery is null ? Visibility.Collapsed : Visibility.Visible;
        DetailsLink.NavigateUri = row.Link;
        DetailsLinkText.Text = row.LinkLabel == "View incident" ? "View incident" : "Open status page";
        AutomationProperties.SetName(DetailsLink, $"{DetailsLinkText.Text} for {row.Entry.Provider} {row.Entry.Service} (opens in browser)");
        ToolTipService.SetToolTip(DetailsLink, row.Link.AbsoluteUri);
    }

    private static string? RecoveryText(ServiceStatusRow row) => row.State switch
    {
        ProviderReportState.Unavailable or ProviderReportState.Malformed =>
            "Service status is unknown; this is not evidence of an outage. Use Refresh reports to retry.",
        ProviderReportState.Stale => "This report is not current. Use Refresh reports to retry.",
        _ => null
    };

    // Healthy statuses use a quiet checkmark; attention states retain their full headline.
    private TextBlock Headline(ServiceStatusRow row)
    {
        var style = row.Tone == ServiceStatusTone.Good ? "ServiceStatusQuietHeadlineStyle" : "ServiceStatusPrimaryHeadlineStyle";
        var headline = new TextBlock
        {
            Text = row.CompactHeadline, Style = RowStyle(style), VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1
        };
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
