using FingVibe.Core.Models;
using FingVibe.Core.Storage;
using FingVibe.Core.Formatting;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;

namespace FingVibe.App.Views;

public sealed partial class OverviewPageView : UserControl
{
    private IReadOnlyList<CompletedSpeedTest> _speedResults = [];
    private IReadOnlyList<ManagedPersonListRow> _peopleRows = [];
    private IReadOnlyList<OverviewUnlabeledPreview> _unlabeledRows = [];
    private IReadOnlyList<OverviewUnlabeledPreview> _visibleUnlabeledRows = [];
    private readonly HashSet<Grid> _unlabeledRowGrids = [];
    private readonly HashSet<Border> _peopleShades = [];
    private Windows.UI.Color? _providerColor;
    private bool _publicIpHovered;
    public OverviewPageView() => InitializeComponent();
    public event RoutedEventHandler? NetworkRequested;
    public event RoutedEventHandler? OnlineDevicesRequested;
    public event RoutedEventHandler? RetainedDevicesRequested;
    public event RoutedEventHandler? UnlabeledRequested;
    internal event EventHandler<string>? UnlabeledDeviceRequested;
    public event RoutedEventHandler? DevicesRequested;
    public event RoutedEventHandler? PeopleRequested;
    public event RoutedEventHandler? RoomMapRequested;
    public event RoutedEventHandler? SpeedTestRequested;
    public event EventHandler<ManagedPerson>? PersonRequested;

    internal void ShowScanProgress(string? progress, string? detail)
    {
        ScanProgressText.Text = progress ?? string.Empty;
        ScanProgressText.Visibility = progress is null ? Visibility.Collapsed : Visibility.Visible;
        ToolTipService.SetToolTip(ScanProgressText, detail);
        AutomationProperties.SetHelpText(ScanProgressText, detail ?? string.Empty);
    }
    internal void ShowNetwork(string name, string detail)
    {
        NetworkNameText.Text = name;
        OverviewNetworkDetailText.Text = detail;
    }
    internal void ShowPublicIdentity(PublicNetworkIdentity? identity)
    {
        ProviderText.Text = identity?.IspName ?? "Internet identity unavailable";
        PublicIpText.Text = identity?.PublicAddress.ToString() ?? "Unavailable";
        CopyPublicIpButton.IsEnabled = identity is not null;
        UpdateCopyVisibility();
        LocationText.Text = $"Approximate IP location: {identity?.LocationText ?? "unavailable"}";
    }
    internal void ShowLogo(ImageSource? source, Windows.UI.Color? dominantColor = null)
    {
        ProviderLogoBrush.ImageSource = source;
        ProviderLogo.Visibility = source is null ? Visibility.Collapsed : Visibility.Visible;
        ProviderLogoFallback.Visibility = source is null ? Visibility.Visible : Visibility.Collapsed;
        _providerColor = dominantColor;
        RefreshAppearance();
    }
    internal void RefreshAppearance()
    {
        ProviderShading.Fill = _providerColor is { } color
            ? new SolidColorBrush(color) : (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        ProviderShading.Visibility = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast
            ? Visibility.Collapsed : Visibility.Visible;
        foreach (var shade in _peopleShades) UpdatePeopleShade(shade);
        DrawSpeedGraph();
    }
    internal void ShowLan(OverviewLanSummary summary, string freshness, string context,
        PeopleRoomsData peopleRooms, IReadOnlyList<AssignedDeviceListRow> assignedDevices, bool assignmentsAvailable)
    {
        var people = peopleRooms.People;
        OverviewFreshnessText.Text = freshness;
        OverviewResultsContextText.Text = summary.Unavailable ?? context;
        OverviewResultsContextText.Visibility = summary.Unavailable is null ? Visibility.Collapsed : Visibility.Visible;
        ToolTipService.SetToolTip(OverviewFreshnessText, context);
        AutomationProperties.SetHelpText(OverviewFreshnessText, context);
        OnlineDevicesText.Text = summary.Unavailable is null ? summary.Responders.Count.ToString("N0") : "Unavailable";
        OnlineDevicesText.FontSize = summary.Unavailable is null ? 36 : 20;
        OnlineDevicesCard.IsEnabled = summary.Unavailable is null && summary.Responders.Count > 0;
        RetainedStatusText.Text = summary.Retained.Count == 0 ? "No retained local evidence for this network."
            : $"{summary.Retained.Count:N0} locally observed devices";
        RetainedOnlineText.Text = $"Online {summary.RetainedOnline:N0}";
        RetainedOfflineText.Text = $"Offline {summary.RetainedOffline:N0}";
        RetainedUnknownText.Text = $"Unknown {summary.RetainedUnknown:N0}";
        LanStatusBar.Visibility = summary.Retained.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        LanOnlineShare.Width = new GridLength(summary.RetainedOnline, GridUnitType.Star);
        LanOfflineShare.Width = new GridLength(summary.RetainedOffline, GridUnitType.Star);
        LanUnknownShare.Width = new GridLength(summary.RetainedUnknown, GridUnitType.Star);
        ToolTipService.SetToolTip(RetainedStatusText, "Retained status describes each device's latest recorded scan, not continuous live presence.");
        UnlabeledTitle.Text = summary.CanCelebrate ? "All accounted for" : "Unassigned devices";
        UnlabeledIcon.Glyph = summary.CanCelebrate ? "\uE73E" : "\uE8EC";
        UnlabeledCount.Text = summary.Unavailable is not null ? "Unavailable"
            : summary.Unlabeled.Count == 0 && !summary.CanCelebrate ? "—" : summary.Unlabeled.Count.ToString("N0");
        var unidentified = summary.Unlabeled.Count(row => row.UsageIdentity is null);
        UnlabeledExplanation.Text = summary.Unavailable ?? (summary.CanCelebrate
            ? "Devices seen in the last 30 days are assigned or recognized."
            : summary.Unlabeled.Count > 0
                ? "Seen in the last scan · Not assigned or recognized."
                : "No devices from the last scan need review. A recent complete scan with responders and no unresolved devices is needed to confirm completion.");
        if (unidentified > 0)
            UnlabeledExplanation.Text += $" {unidentified:N0} responders cannot be assigned or recognized because their MAC is unavailable.";
        ReviewUnlabeledButton.Content = summary.Unlabeled.Count > 0 ? $"Review {summary.Unlabeled.Count:N0} devices" : "Open device review";
        ReviewUnlabeledButton.IsEnabled = summary.Unavailable is null;
        _unlabeledRows = summary.UnlabeledPreview;
        UnlabeledTableHeader.Visibility = summary.UnlabeledPreview.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowMoreUnlabeledButton.IsEnabled = ReviewUnlabeledButton.IsEnabled;
        UpdateUnlabeledPreview();
        UpdateUnlabeledTableLayout();
        PeopleNotice.Text = !assignmentsAvailable ? "Saved people and assignments unavailable."
            : people.Count == 0 ? "No saved people. Add people in People & rooms."
            : summary.Unavailable ?? $"{freshness}. Equipment response evidence for the selected network only.";
        PeopleNotice.Visibility = !assignmentsAvailable || people.Count == 0 || summary.Unavailable is not null
            ? Visibility.Visible : Visibility.Collapsed;
        var peopleEvidence = $"Assigned equipment responses, not human presence. {PeopleNotice.Text}";
        ToolTipService.SetToolTip(PeopleCard, peopleEvidence);
        AutomationProperties.SetHelpText(PeopleStrip, peopleEvidence);
        var peopleRows = assignmentsAvailable ? summary.PeopleRows(peopleRooms, assignedDevices) : [];
        if (!_peopleRows.SequenceEqual(peopleRows))
        {
            _peopleRows = peopleRows;
            PeopleStrip.ItemsSource = peopleRows;
            UpdatePeopleLayout();
        }
    }
    internal void ShowSpeedHistory(IReadOnlyList<CompletedSpeedTest> results, string? error)
    {
        _speedResults = results;
        var latest = results.LastOrDefault();
        DownloadText.Text = latest is null ? "No completed test" : OverviewVisualPresentation.DownloadText(latest.DownloadBps);
        SpeedContextText.Text = latest is null ? "Run a speed test to save your first download result."
            : $"{ScanAgeFormatter.FormatAge(DateTimeOffset.UtcNow - latest.CompletedAt)} ago · {latest.Computer}";
        var detail = latest is null ? "Older app versions did not save speed-test history. Windows chooses the internet route, not the LAN selector."
            : $"{latest.CompletedAt.ToLocalTime():g} · {latest.Computer} · {latest.RouteContext}";
        ToolTipService.SetToolTip(SpeedContextText, detail);
        AutomationProperties.SetHelpText(SpeedContextText, detail);
        SpeedHistoryNotice.Text = error ?? string.Empty;
        SpeedHistoryNotice.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
        SpeedGraph.Visibility = latest is null ? Visibility.Collapsed : Visibility.Visible;
        ToolTipService.SetToolTip(OpenSpeedTestButton, latest is null ? "Run first speed test" : "Open speed test");
        OpenSpeedTestButton.Content = latest is null ? "Test internet speed" : "Test speed again";
        DrawSpeedGraph();
    }
    private void DrawSpeedGraph()
    {
        SpeedGraph.Children.Clear();
        if (_speedResults.Count == 0 || SpeedGraph.ActualWidth < 100) return;
        var width = SpeedGraph.ActualWidth;
        var labelWidth = width / (_speedResults.Count + 1);
        var labels = _speedResults.Select(result => new TextBlock
        {
            Text = OverviewVisualPresentation.DownloadText(result.DownloadBps),
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            FontSize = 12, Width = labelWidth, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center
        }).ToArray();
        foreach (var label in labels)
        {
            SpeedGraph.Children.Add(label);
            label.Measure(new Size(labelWidth, double.PositiveInfinity));
        }
        var labelHeight = labels.Max(label => label.DesiredSize.Height);
        var points = OverviewVisualPresentation.SpeedPoints(_speedResults.Select(result => result.DownloadBps).ToArray(),
            width, labelHeight).Select(point => new Point(point.X, point.Y)).ToArray();
        var baseline = labelHeight + 18 + OverviewVisualPresentation.SpeedPlotHeight;
        SpeedGraph.Height = Math.Max(120, baseline + 12);
        var accent = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        var anchors = new[] { new Point(0, points[0].Y) }.Concat(points)
            .Append(new Point(width, points[^1].Y)).ToArray();
        PathFigure Curve()
        {
            var figure = new PathFigure { StartPoint = anchors[0] };
            for (var index = 1; index < anchors.Length; index++)
            {
                var left = anchors[index - 1];
                var right = anchors[index];
                var controls = OverviewVisualPresentation.SpeedCurveControls((left.X, left.Y), (right.X, right.Y));
                figure.Segments.Add(new BezierSegment
                {
                    Point1 = new(controls.First.X, controls.First.Y),
                    Point2 = new(controls.Second.X, controls.Second.Y),
                    Point3 = right
                });
            }
            return figure;
        }
        var geometry = new PathGeometry();
        geometry.Figures.Add(Curve());
        var area = Curve();
        area.Segments.Add(new LineSegment { Point = new(width, SpeedGraph.Height) });
        area.Segments.Add(new LineSegment { Point = new(0, SpeedGraph.Height) });
        area.IsClosed = true;
        var areaGeometry = new PathGeometry();
        areaGeometry.Figures.Add(area);
        var accentColor = ((SolidColorBrush)accent).Color;
        var shading = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        shading.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(65, accentColor.R, accentColor.G, accentColor.B), Offset = 0 });
        shading.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, accentColor.R, accentColor.G, accentColor.B), Offset = 1 });
        if (!new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast)
            SpeedGraph.Children.Add(new Microsoft.UI.Xaml.Shapes.Path { Data = areaGeometry, Fill = shading });
        SpeedGraph.Children.Add(new Line
        {
            X1 = 0, X2 = width, Y1 = baseline, Y2 = baseline,
            Stroke = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 3 },
            Opacity = 0.5
        });
        SpeedGraph.Children.Add(new Microsoft.UI.Xaml.Shapes.Path { Data = geometry, Stroke = accent, StrokeThickness = 2 });
        for (var index = 0; index < points.Length; index++)
        {
            var dot = new Ellipse { Width = 10, Height = 10, Fill = accent };
            Canvas.SetLeft(dot, points[index].X - 5);
            Canvas.SetTop(dot, points[index].Y - 5);
            SpeedGraph.Children.Add(dot);
            var label = labels[index];
            ToolTipService.SetToolTip(label, $"{_speedResults[index].CompletedAt.ToLocalTime():g} · {_speedResults[index].Computer}");
            Canvas.SetLeft(label, points[index].X - labelWidth / 2);
            Canvas.SetTop(label, points[index].Y - label.DesiredSize.Height - 8);
        }
        AutomationProperties.SetName(SpeedGraph, "Completed download tests, oldest to newest: "
            + string.Join(", ", _speedResults.Select(result => OverviewVisualPresentation.DownloadText(result.DownloadBps))));
    }
    private void OverviewPage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width - OverviewPage.Padding.Left - OverviewPage.Padding.Right < 720;
        var rowCount = compact ? 4 : 2;
        while (OverviewMetricsGrid.RowDefinitions.Count < rowCount)
            OverviewMetricsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        while (OverviewMetricsGrid.RowDefinitions.Count > rowCount)
            OverviewMetricsGrid.RowDefinitions.RemoveAt(OverviewMetricsGrid.RowDefinitions.Count - 1);
        Grid.SetColumn(DownloadCard, compact ? 0 : 1);
        Grid.SetRow(DownloadCard, compact ? 1 : 0);
        Grid.SetRow(LanColumn, compact ? 2 : 1);
        Grid.SetColumn(UnlabeledCard, compact ? 0 : 1);
        Grid.SetRow(UnlabeledCard, compact ? 3 : 1);
        foreach (var card in new FrameworkElement[] { InternetCard, DownloadCard, LanColumn, UnlabeledCard })
            Grid.SetColumnSpan(card, compact ? 2 : 1);
        var footerRows = compact ? 4 : 1;
        while (FooterLinks.RowDefinitions.Count < footerRows)
            FooterLinks.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        while (FooterLinks.RowDefinitions.Count > footerRows)
            FooterLinks.RowDefinitions.RemoveAt(FooterLinks.RowDefinitions.Count - 1);
        var footerButtons = new[] { FooterNetwork, FooterDevices, FooterPeople, FooterRoomMap };
        for (var index = 0; index < footerButtons.Length; index++)
        {
            Grid.SetColumn(footerButtons[index], compact ? 0 : index);
            Grid.SetRow(footerButtons[index], compact ? index : 0);
            Grid.SetColumnSpan(footerButtons[index], compact ? 4 : 1);
        }
        ProviderLogo.Width = compact ? 64 : 80;
        ProviderLogo.Height = ProviderLogo.Width;
        ProviderLogoFallback.Width = ProviderLogo.Width;
        ProviderLogoFallback.Height = ProviderLogo.Width;
        PeopleEvidenceNote.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumnSpan(PeopleHeading, compact ? 2 : 1);
        UpdateUnlabeledPreview();
    }
    private void PeopleStrip_SizeChanged(object sender, SizeChangedEventArgs e) => UpdatePeopleLayout();

    private void UpdatePeopleLayout()
    {
        if (PeopleStrip.ItemsPanelRoot is not WrapGrid panel || PeopleStrip.ActualWidth <= 0 || _peopleRows.Count == 0)
            return;
        var columns = Math.Min(_peopleRows.Count, Math.Max(1, (int)(PeopleStrip.ActualWidth / 180)));
        panel.ItemWidth = Math.Floor(PeopleStrip.ActualWidth / columns);
    }
    private void SpeedGraph_SizeChanged(object sender, SizeChangedEventArgs e) => DrawSpeedGraph();
    private void PeopleShade_Loaded(object sender, RoutedEventArgs e)
    {
        var shade = (Border)sender;
        _peopleShades.Add(shade);
        UpdatePeopleShade(shade);
    }
    private void PeopleShade_Unloaded(object sender, RoutedEventArgs e) => _peopleShades.Remove((Border)sender);
    private static void UpdatePeopleShade(Border shade) =>
        shade.Opacity = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast ? 0 : 0.18;
    private void UnlabeledCard_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateUnlabeledPreview();
    private void UpdateUnlabeledPreview()
    {
        if (UnlabeledCardLayout is null || LanColumn.ActualHeight <= 0) return;
        var width = UnlabeledCard.ActualWidth - UnlabeledCard.Padding.Left - UnlabeledCard.Padding.Right
            - UnlabeledCard.BorderThickness.Left - UnlabeledCard.BorderThickness.Right;
        if (width <= 0) return;

        UnlabeledCard.MaxHeight = LanColumn.ActualHeight;
        var count = 0;
        if (_unlabeledRows.Count > 0)
        {
            var availableSize = new Size(width, double.PositiveInfinity);
            UnlabeledHeading.Measure(availableSize);
            UnlabeledTableHeader.Measure(availableSize);
            // Measure the actual row template so text scaling, padding and borders stay in sync.
            var sample = new ContentPresenter
            {
                Content = _unlabeledRows[0], ContentTemplate = UnlabeledPreview.ItemTemplate,
                FontFamily = FontFamily, FontSize = FontSize, FlowDirection = FlowDirection, XamlRoot = XamlRoot
            };
            sample.Measure(availableSize);
            ShowMoreUnlabeledButton.Visibility = Visibility.Visible;
            ShowMoreUnlabeledButton.Measure(availableSize);
            var availableHeight = LanColumn.ActualHeight - UnlabeledCard.Padding.Top - UnlabeledCard.Padding.Bottom
                - UnlabeledCard.BorderThickness.Top - UnlabeledCard.BorderThickness.Bottom
                - UnlabeledHeading.DesiredSize.Height - UnlabeledTableHeader.DesiredSize.Height
                - UnlabeledTable.Spacing - 2 * UnlabeledCardLayout.RowSpacing;
            if (sample.DesiredSize.Height > 0)
                count = OverviewVisualPresentation.PreviewRowCount(_unlabeledRows.Count, availableHeight,
                    sample.DesiredSize.Height, ShowMoreUnlabeledButton.DesiredSize.Height);
        }
        var overflow = count < _unlabeledRows.Count;
        ShowMoreUnlabeledButton.Visibility = overflow ? Visibility.Visible : Visibility.Collapsed;
        UnlabeledCard.Height = overflow ? LanColumn.ActualHeight : double.NaN;
        var visibleRows = _unlabeledRows.Take(count).ToArray();
        if (!_visibleUnlabeledRows.SequenceEqual(visibleRows))
        {
            _visibleUnlabeledRows = visibleRows;
            UnlabeledPreview.ItemsSource = _visibleUnlabeledRows;
        }
    }
    private void UnlabeledTable_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateUnlabeledTableLayout();
    private void UnlabeledRow_Loaded(object sender, RoutedEventArgs e)
    {
        _unlabeledRowGrids.Add((Grid)sender);
        UpdateUnlabeledTableLayout();
    }
    private void UnlabeledRow_Unloaded(object sender, RoutedEventArgs e) => _unlabeledRowGrids.Remove((Grid)sender);
    private void UpdateUnlabeledTableLayout()
    {
        if (UnlabeledTableHeader.ActualWidth <= 2 * UnlabeledTableHeader.ColumnSpacing || _unlabeledRows.Count == 0)
            return;
        double Measure(IEnumerable<string> values, TextBlock heading)
        {
            var label = new TextBlock { FontSize = heading.FontSize, FontFamily = heading.FontFamily, FontWeight = heading.FontWeight };
            return values.Append(heading.Text).Max(value =>
            {
                label.Text = value;
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return Math.Ceiling(label.DesiredSize.Width) + 4;
            });
        }
        var headings = UnlabeledTableHeader.Children.OfType<TextBlock>().ToArray();
        var widths = OverviewVisualPresentation.TableColumnWidths(
            UnlabeledTableHeader.ActualWidth - 2 * UnlabeledTableHeader.ColumnSpacing,
            Measure(_unlabeledRows.Select(row => row.Name), headings[0]),
            Measure(_unlabeledRows.Select(row => row.FirstSeen), headings[1]));
        foreach (var grid in _unlabeledRowGrids.Prepend(UnlabeledTableHeader))
            for (var index = 0; index < widths.Length; index++)
            {
                var width = new GridLength(widths[index]);
                if (grid.ColumnDefinitions[index].Width != width)
                    grid.ColumnDefinitions[index].Width = width;
            }
    }
    private void PublicIpRow_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _publicIpHovered = true;
        UpdateCopyVisibility();
    }
    private void PublicIpRow_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        _publicIpHovered = false;
        UpdateCopyVisibility();
    }
    private void CopyPublicIp_FocusChanged(object sender, RoutedEventArgs e) => UpdateCopyVisibility();
    private void UpdateCopyVisibility()
    {
        var visible = CopyPublicIpButton.IsEnabled &&
            (_publicIpHovered || CopyPublicIpButton.FocusState is FocusState.Keyboard or FocusState.Programmatic);
        CopyPublicIpButton.Opacity = visible ? 1 : 0;
        CopyPublicIpButton.IsHitTestVisible = visible;
    }
    private void CopyPublicIp_Click(object sender, RoutedEventArgs e)
    {
        var feedback = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 320 };
        AutomationProperties.SetLiveSetting(feedback, AutomationLiveSetting.Polite);
        try
        {
            var data = new DataPackage();
            data.SetText(PublicIpText.Text);
            Clipboard.SetContent(data);
            Clipboard.Flush();
            feedback.Text = "Public IP copied.";
        }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.COMException
            or UnauthorizedAccessException or InvalidOperationException)
        {
            var detail = string.IsNullOrWhiteSpace(exception.Message)
                ? $"Clipboard unavailable (0x{exception.HResult:X8})." : exception.Message;
            feedback.Text = $"Could not copy public IP: {detail} Try again, or select the address in Network details.";
        }
        new Flyout { Content = feedback }.ShowAt(CopyPublicIpButton);
    }
    private void ViewNetworkButton_Click(object sender, RoutedEventArgs e) => NetworkRequested?.Invoke(this, e);
    private void OnlineDevicesCard_Click(object sender, RoutedEventArgs e) => OnlineDevicesRequested?.Invoke(this, e);
    private void RetainedDevices_Click(object sender, RoutedEventArgs e) => RetainedDevicesRequested?.Invoke(this, e);
    private void ReviewUnlabeled_Click(object sender, RoutedEventArgs e) => UnlabeledRequested?.Invoke(this, e);
    private void ReviewUnlabeledDevice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string identity }) UnlabeledDeviceRequested?.Invoke(this, identity);
    }
    private void Devices_Click(object sender, RoutedEventArgs e) => DevicesRequested?.Invoke(this, e);
    private void People_Click(object sender, RoutedEventArgs e) => PeopleRequested?.Invoke(this, e);
    private void RoomMap_Click(object sender, RoutedEventArgs e) => RoomMapRequested?.Invoke(this, e);
    private void SpeedTest_Click(object sender, RoutedEventArgs e) => SpeedTestRequested?.Invoke(this, e);
    private void Person_Click(object sender, RoutedEventArgs e)
    {
        if (sender is HyperlinkButton { Tag: ManagedPerson person }) PersonRequested?.Invoke(this, person);
    }
}
