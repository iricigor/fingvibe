using FingVibe.Core.Models;
using FingVibe.Core.Storage;
using FingVibe.Core.Formatting;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;

namespace FingVibe.App.Views;

public sealed partial class OverviewPageView : UserControl
{
    private IReadOnlyList<CompletedSpeedTest> _speedResults = [];
    private IReadOnlyList<ManagedPersonListRow> _peopleRows = [];
    public OverviewPageView() => InitializeComponent();
    public event RoutedEventHandler? NetworkRequested;
    public event RoutedEventHandler? OnlineDevicesRequested;
    public event RoutedEventHandler? RetainedDevicesRequested;
    public event RoutedEventHandler? UnlabeledRequested;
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
        LocationText.Text = $"Approximate IP location: {identity?.LocationText ?? "unavailable"}";
    }
    internal void ShowLogo(ImageSource? source)
    {
        ProviderLogo.Source = source;
        ProviderLogo.Visibility = source is null ? Visibility.Collapsed : Visibility.Visible;
    }
    internal void ShowLan(OverviewLanSummary summary, string freshness, string context,
        IReadOnlyList<ManagedPerson> people, bool assignmentsAvailable)
    {
        OverviewFreshnessText.Text = freshness;
        OverviewResultsContextText.Text = summary.Unavailable ?? context;
        OnlineDevicesText.Text = summary.Unavailable is null ? summary.Responders.Count.ToString("N0") : "Unavailable";
        OnlineDevicesCard.IsEnabled = summary.Unavailable is null && summary.Responders.Count > 0;
        RetainedStatusText.Text = summary.Retained.Count == 0 ? "No retained local evidence for this network."
            : $"{summary.Retained.Count:N0} locally observed logical devices · retained latest status: "
                + $"{summary.RetainedOnline:N0} Online · {summary.RetainedOffline:N0} Offline · "
                + $"{summary.RetainedUnknown:N0} Unknown. Retained status is not fresh response evidence.";
        UnlabeledTitle.Text = summary.CanCelebrate ? "All responding devices labeled" : "Devices without labels";
        UnlabeledCount.Text = summary.Unavailable is null ? summary.Unlabeled.Count.ToString("N0") : "Unavailable";
        var unidentified = summary.Responders.Count(row => row.MacAddress is null);
        UnlabeledExplanation.Text = summary.Unavailable ?? (summary.CanCelebrate
            ? $"All {summary.Responders.Count:N0} responding devices have a person or room assigned."
            : $"Of {summary.Responders.Count:N0} responders, {summary.Unlabeled.Count:N0} have neither a person nor a room. "
                + "Partial, old or empty evidence does not establish an all-done state.");
        if (unidentified > 0)
            UnlabeledExplanation.Text += $" {unidentified:N0} responders have MAC unavailable; they cannot receive saved assignments.";
        ReviewUnlabeledButton.Content = summary.CanCelebrate ? "View assignments" : $"Review {summary.Unlabeled.Count:N0} devices";
        ReviewUnlabeledButton.IsEnabled = summary.Unavailable is null && (summary.Unlabeled.Count > 0 || summary.CanCelebrate);
        PeopleNotice.Text = !assignmentsAvailable ? "Saved people and assignments unavailable."
            : people.Count == 0 ? "No saved people. Add people in People & rooms."
            : summary.Unavailable ?? $"{freshness}. Equipment response evidence for the selected network only.";
        var peopleRows = assignmentsAvailable ? people.Select(person =>
        {
            var responses = summary.Responders.Count(row => row.PersonId == person.Id);
            return new ManagedPersonListRow(person, string.Empty,
                summary.Unavailable is not null ? "Unknown evidence"
                : responses > 0 ? $"{responses:N0} device responses" : "No response observed");
        }).ToArray() : [];
        if (!_peopleRows.SequenceEqual(peopleRows))
        {
            _peopleRows = peopleRows;
            PeopleStrip.ItemsSource = peopleRows;
        }
    }
    internal void ShowSpeedHistory(IReadOnlyList<CompletedSpeedTest> results, string? error)
    {
        _speedResults = results;
        var latest = results.LastOrDefault();
        DownloadText.Text = latest is null ? "No completed test" : $"{latest.DownloadBps / 1_000_000:N1} Mbps";
        SpeedContextText.Text = latest is null ? "This PC · Windows chooses the internet route, not the LAN selector."
            : $"{ScanAgeFormatter.FormatAge(DateTimeOffset.UtcNow - latest.CompletedAt)} ago · {latest.CompletedAt.ToLocalTime():g} · {latest.Computer} · {latest.RouteContext}";
        SpeedHistoryNotice.Text = error ?? (results.Count == 0 ? "No completed measurements saved." : "Completed measurements saved locally.");
        DrawSpeedGraph();
    }
    private void DrawSpeedGraph()
    {
        SpeedGraph.Children.Clear();
        if (_speedResults.Count == 0 || SpeedGraph.ActualWidth < 100) return;
        var width = SpeedGraph.ActualWidth;
        var max = Math.Max(1, _speedResults.Max(result => result.DownloadBps));
        var labelWidth = width / _speedResults.Count;
        var labels = _speedResults.Select(result => new TextBlock
        {
            Text = $"{result.DownloadBps / 1_000_000:N1} Mbps",
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            FontSize = 12, Width = labelWidth, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center
        }).ToArray();
        foreach (var label in labels)
        {
            SpeedGraph.Children.Add(label);
            label.Measure(new Size(labelWidth, double.PositiveInfinity));
        }
        var points = _speedResults.Select((result, index) => new Point(
            _speedResults.Count == 1 ? width / 2 : labelWidth / 2 + (width - labelWidth) * index / (_speedResults.Count - 1),
            60 - 30 * result.DownloadBps / max)).ToArray();
        SpeedGraph.Height = Math.Max(100, points.Max(point => point.Y) + 16 + labels.Max(label => label.DesiredSize.Height));
        var accent = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        if (points.Length > 1)
        {
            var figure = new PathFigure { StartPoint = points[0] };
            for (var index = 1; index < points.Length; index++)
            {
                var left = points[index - 1];
                var right = points[index];
                var dx = (right.X - left.X) / 3;
                figure.Segments.Add(new BezierSegment
                {
                    Point1 = new(left.X + dx, left.Y + 5),
                    Point2 = new(right.X - dx, right.Y - 5),
                    Point3 = right
                });
            }
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            SpeedGraph.Children.Add(new Microsoft.UI.Xaml.Shapes.Path { Data = geometry, Stroke = accent, StrokeThickness = 2 });
        }
        for (var index = 0; index < points.Length; index++)
        {
            var dot = new Ellipse { Width = 10, Height = 10, Fill = accent };
            Canvas.SetLeft(dot, points[index].X - 5);
            Canvas.SetTop(dot, points[index].Y - 5);
            SpeedGraph.Children.Add(dot);
            var label = labels[index];
            ToolTipService.SetToolTip(label, $"{_speedResults[index].CompletedAt.ToLocalTime():g} · {_speedResults[index].Computer}");
            Canvas.SetLeft(label, points[index].X - labelWidth / 2);
            Canvas.SetTop(label, points[index].Y + 12);
        }
        AutomationProperties.SetName(SpeedGraph, "Completed download tests, oldest to newest: "
            + string.Join(", ", _speedResults.Select(result => $"{result.DownloadBps / 1_000_000:N1} Mbps")));
    }
    private void OverviewPage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 720;
        Grid.SetColumn(DownloadCard, compact ? 0 : 1);
        Grid.SetRow(DownloadCard, compact ? 1 : 0);
        Grid.SetRow(LanColumn, compact ? 2 : 1);
        Grid.SetColumn(UnlabeledCard, compact ? 0 : 1);
        Grid.SetRow(UnlabeledCard, compact ? 3 : 1);
        foreach (var card in new FrameworkElement[] { InternetCard, DownloadCard, LanColumn, UnlabeledCard })
            Grid.SetColumnSpan(card, compact ? 2 : 1);
        FooterLinks.Orientation = compact ? Orientation.Vertical : Orientation.Horizontal;
        ProviderLogo.Width = compact ? 64 : 96;
    }
    private void SpeedGraph_SizeChanged(object sender, SizeChangedEventArgs e) => DrawSpeedGraph();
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
    private void Devices_Click(object sender, RoutedEventArgs e) => DevicesRequested?.Invoke(this, e);
    private void People_Click(object sender, RoutedEventArgs e) => PeopleRequested?.Invoke(this, e);
    private void RoomMap_Click(object sender, RoutedEventArgs e) => RoomMapRequested?.Invoke(this, e);
    private void SpeedTest_Click(object sender, RoutedEventArgs e) => SpeedTestRequested?.Invoke(this, e);
    private void Person_Click(object sender, RoutedEventArgs e)
    {
        if (sender is HyperlinkButton { Tag: ManagedPerson person }) PersonRequested?.Invoke(this, person);
    }
}
