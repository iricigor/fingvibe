using FingVibe.Core.Formatting;
using FingVibe.Core.Models;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FingVibe.App;

public sealed partial class NetworkHealthPage
{
    // Hops follow the diagram from left to right so the table reads in the same order as the path.
    private static readonly (string Hop, DiagnosticCheckpoint[] Checkpoints)[] DiagnosticHops =
    [
        ("This PC", [DiagnosticCheckpoint.Loopback, DiagnosticCheckpoint.LocalAddress]),
        ("Home router", [DiagnosticCheckpoint.Gateway, DiagnosticCheckpoint.RouterWan]),
        ("Selected LAN peer", [DiagnosticCheckpoint.LanPeer]),
        ("Upstream hop 2", [DiagnosticCheckpoint.Hop2]),
        ("Windows DNS", [DiagnosticCheckpoint.ConfiguredDns]),
        ("Cloudflare", [DiagnosticCheckpoint.CloudflarePing, DiagnosticCheckpoint.CloudflareDns]),
        ("Google", [DiagnosticCheckpoint.GooglePing, DiagnosticCheckpoint.GoogleDns])
    ];

    private static readonly string[] DiagnosticColumns = ["Check", "Address", "Result", "Latency", "Detail"];

    private void RenderDiagnosticsTable()
    {
        DiagnosticsPanel.Children.Clear();
        var table = new Grid { ColumnSpacing = 16, RowSpacing = 6 };
        AutomationProperties.SetAutomationId(table, "NetworkHealthDiagnosticsTable");
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) })
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        var secondary = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
        for (var column = 0; column < DiagnosticColumns.Length; column++)
            Add(new TextBlock { Text = DiagnosticColumns[column], FontSize = 12, Foreground = secondary, FontWeight = FontWeights.SemiBold }, column);

        foreach (var (hop, checkpoints) in DiagnosticHops)
        {
            var observations = checkpoints.Where(_observations.ContainsKey).Select(item => _observations[item]).ToList();
            if (observations.Count == 0) continue;
            var heading = new TextBlock { Text = hop, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
            AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level4);
            var divider = new Border
            {
                Height = 1, VerticalAlignment = VerticalAlignment.Top,
                Background = (Brush)Application.Current.Resources["CardHeadingDividerBrush"]
            };
            Add(divider, 0, span: DiagnosticColumns.Length);
            Grid.SetRow(heading, Grid.GetRow(divider));
            Grid.SetColumnSpan(heading, DiagnosticColumns.Length);
            table.Children.Add(heading);
            foreach (var observation in observations)
            {
                var check = new TextBlock { Text = CheckName(observation.Checkpoint), TextWrapping = TextWrapping.Wrap };
                // Each row keeps its full one-line description for assistive technology.
                AutomationProperties.SetName(check, $"{Label(observation.Checkpoint)} - {NetworkDiagnosticFormatter.Describe(observation)}");
                Add(check, 0);
                var row = Grid.GetRow(check);
                Cell(new TextBlock { Text = Address(observation), IsTextSelectionEnabled = true }, row, 1);
                Cell(ResultPill(observation.State), row, 2);
                var latency = new TextBlock { Text = observation.RoundtripMilliseconds is { } time ? $"{time} ms" : "—" };
                if (observation.RoundtripMilliseconds is null) latency.Foreground = secondary;
                Cell(latency, row, 3);
                Cell(new TextBlock { Text = Detail(observation), TextWrapping = TextWrapping.Wrap, Foreground = secondary, FontSize = 12 }, row, 4);
            }
        }
        DiagnosticsPanel.Children.Add(table);

        void Add(FrameworkElement element, int column, int span = 1)
        {
            if (column == 0) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Cell(element, table.RowDefinitions.Count - 1, column, span);
        }

        void Cell(FrameworkElement element, int row, int column, int span = 1)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            Grid.SetColumnSpan(element, span);
            if (element.VerticalAlignment == VerticalAlignment.Stretch) element.VerticalAlignment = VerticalAlignment.Center;
            table.Children.Add(element);
        }
    }

    private static Border ResultPill(DiagnosticState state) => new()
    {
        Padding = new Thickness(8, 1, 8, 2),
        CornerRadius = new CornerRadius(10),
        HorizontalAlignment = HorizontalAlignment.Left,
        Background = (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"],
        Child = new TextBlock { Text = StateText(state), FontSize = 12 }
    };

    private static string StateText(DiagnosticState state) => state switch
    {
        DiagnosticState.Untested => "Not tested",
        DiagnosticState.Unanswered => "No answer",
        _ => state.ToString()
    };

    private static string CheckName(DiagnosticCheckpoint checkpoint) => checkpoint switch
    {
        DiagnosticCheckpoint.LanPeer => "Peer ping",
        DiagnosticCheckpoint.Gateway => "LAN IP ping",
        DiagnosticCheckpoint.RouterWan => "WAN IP ping",
        DiagnosticCheckpoint.ConfiguredDns => "DNS lookup",
        DiagnosticCheckpoint.LocalAddress => "LAN IP ping",
        DiagnosticCheckpoint.Loopback => "Loopback ping",
        _ => PortLabel(checkpoint)
    };

    private static string Address(DiagnosticObservation observation) =>
        observation.Checkpoint == DiagnosticCheckpoint.ConfiguredDns
            ? string.IsNullOrWhiteSpace(observation.Target) ? "Windows DNS" : observation.Target
            : NetworkDiagnosticFormatter.CheckpointAddress(observation);

    private static string Detail(DiagnosticObservation observation)
    {
        var detail = observation.Detail?.Trim() ?? "";
        if (observation.Checkpoint != DiagnosticCheckpoint.Hop2 && observation.RespondingAddress is { } responder)
            detail = string.IsNullOrEmpty(detail) ? $"Response from {responder}" : $"{detail} Response from {responder}.";
        return detail;
    }
}
