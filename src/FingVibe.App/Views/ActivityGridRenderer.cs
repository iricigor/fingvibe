using FingVibe.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;
using Windows.UI.ViewManagement;
using Colors = Microsoft.UI.Colors;

namespace FingVibe.App.Views;

internal static class ActivityGridRenderer
{
    internal static void RenderCountLegend(TextBlock target, string legend, decimal? maximum,
        ElementTheme theme, UISettings colors, decimal? minimum = null)
    {
        target.Inlines.Clear();
        if (maximum is { } max)
        {
            var contrast = new AccessibilitySettings().HighContrast;
            var values = minimum is { } min ? NetworkActivityPresentation.LegendValues(min, max)
                : max == 0 ? new[] { 0m } : new[] { 0m, max * .25m, max * .5m, max * .75m, max };
            foreach (var value in values)
            {
                var fraction = max > (minimum ?? 0) ? (value - (minimum ?? 0)) / (max - (minimum ?? 0))
                    : value > 0 ? .5m : 0m;
                var sample = new DeviceActivityCell("", "", 0, 1, true,
                    value == 0 ? AnalyticsResponse.DidNotRespond : AnalyticsResponse.Responded, fraction, false, "", "")
                    { IsNetworkCount = minimum is not null };
                target.Inlines.Add(new Run { Text = value == 0 ? "\u25A1 " : "\u25A0 ", Foreground = new SolidColorBrush(contrast
                    ? colors.GetColorValue(UIColorType.Foreground)
                    : value == 0 ? QuietZeroText(theme) : CellColor(sample, false, theme, colors)) });
                target.Inlines.Add(new Run { Text = $"{value:0.#}  " });
            }
        }
        target.Inlines.Add(new Run { Text = legend });
    }

    internal static void RenderLoading(Grid grid, int hours, UISettings colors)
    {
        grid.Children.Clear();
        grid.RowDefinitions.Clear();
        grid.ColumnDefinitions.Clear();
        grid.MinWidth = 0;
        for (var column = 0; column < 24 / hours; column++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var row = 0; row < 3; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
            for (var column = 0; column < 24 / hours; column++)
            {
                var placeholder = new Border { Background = new SolidColorBrush(colors.GetColorValue(UIColorType.Foreground)), Opacity = .12 };
                Grid.SetRow(placeholder, row);
                Grid.SetColumn(placeholder, column);
                grid.Children.Add(placeholder);
            }
        }
    }

    internal static void Render(Grid grid, IReadOnlyList<DeviceActivityCell> cells, ElementTheme theme,
        UISettings colors, string idPrefix, Action<string> select, bool deviceStyle = false,
        IReadOnlyList<DeviceActivityCell>? averageCells = null, ActivityCompareMode? compare = null)
    {
        var hasAverage = averageCells is { Count: > 0 };
        var topAverage = averageCells ?? [];
        var comparisons = hasAverage && compare is { } mode ? ActivityComparer.Compare(topAverage, cells, mode) : null;
        if (hasAverage)
        {
            var all = comparisons;
            cells = cells.Concat(topAverage).ToArray();
            if (all is not null)
                comparisons = all.Skip(topAverage.Count).Concat(all.Take(topAverage.Count)).ToArray();
        }
        var scaleHalf = 0m;
        if (comparisons is not null)
        {
            var measures = cells.Where(cell => cell.Measure is not null).Select(cell => cell.Measure!.Value).ToArray();
            scaleHalf = measures.Length == 0 ? 0m : (measures.Max() - measures.Min()) / 3m;
        }
        var overall = topAverage.Where(cell => cell.Measure is not null).Select(cell => cell.Measure!.Value).ToArray();
        decimal? wholeDay = overall.Length == 0 ? null : overall.Average();
        var focusedIndex = (deviceStyle || cells.FirstOrDefault()?.IsNetworkCount == true) && grid.XamlRoot is { } root
            && FocusManager.GetFocusedElement(root) is Button { Tag: int focusedCellIndex } focused
            && grid.Children.Contains(focused) ? focusedCellIndex : (int?)null;
        grid.Children.Clear();
        grid.RowDefinitions.Clear();
        grid.ColumnDefinitions.Clear();
        if (cells.Count == 0) { grid.MinWidth = 0; return; }
        var columns = 24 / cells[0].Hours;
        var rows = cells.Count / columns;
        var compact = rows - (hasAverage ? 1 : 0) > 7;
        var scale = colors.TextScaleFactor;
        var summary = hasAverage ? 1 : 0;
        grid.MinWidth = (124 + columns * (deviceStyle ? 28 : 36) + summary * 64) * scale;
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120 * scale) });
        for (var column = 0; column < columns; column++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (hasAverage)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64 * scale) });
        for (var row = 0; row <= rows; row++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var header = new Grid { MinHeight = 24 * scale };
        for (var column = 0; column < columns; column++)
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var column = 0; column < columns; column++)
        {
            var hour = column * cells[0].Hours;
            if (hour % 3 != 0 && columns > 12) continue;
            var label = new TextBlock { Text = $"{hour:00}:00", FontSize = 11 };
            Grid.SetColumn(label, column);
            header.Children.Add(label);
        }
        var end = new TextBlock { Text = "24:00", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetColumn(end, columns - 1);
        header.Children.Add(end);
        Grid.SetColumn(header, 1);
        Grid.SetColumnSpan(header, columns);
        grid.Children.Add(header);
        if (hasAverage)
        {
            var avgHeader = new TextBlock { Text = "Avg", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetColumn(avgHeader, columns + 1);
            grid.Children.Add(avgHeader);
        }
        var contrast = new AccessibilitySettings().HighContrast;
        if (hasAverage)
        {
            var lineBrush = new SolidColorBrush(contrast ? colors.GetColorValue(UIColorType.Foreground)
                : theme == ElementTheme.Dark ? Color.FromArgb(255, 150, 150, 135) : Color.FromArgb(255, 110, 110, 95));
            var vertical = new Border
            {
                Width = 1, Background = lineBrush, HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(-3, 0, 0, 0), IsHitTestVisible = false
            };
            Grid.SetColumn(vertical, columns + 1);
            Grid.SetRow(vertical, 1);
            Grid.SetRowSpan(vertical, rows);
            grid.Children.Add(vertical);
            var horizontal = new Border
            {
                Height = 1, Background = lineBrush, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -3, 0, 0), IsHitTestVisible = false
            };
            Grid.SetRow(horizontal, rows);
            Grid.SetColumnSpan(horizontal, columns + 2);
            grid.Children.Add(horizontal);
        }
        var buttons = new List<Button>();
        for (var row = 0; row < rows; row++)
        {
            var isAverageRow = hasAverage && row == rows - 1;
            var rowId = isAverageRow ? "Average" : row.ToString();
            var first = cells[row * columns];
            var rowText = $"{first.RowLabel} {first.RowTotal}".TrimEnd();
            if (first.RowTotal.Length > 0 && Enum.GetValues<DayOfWeek>().Cast<DayOfWeek?>()
                .FirstOrDefault(day => day.ToString()![..3] == first.RowLabel) is { } weekday)
                rowText = $"{weekday} ({first.RowTotal})";
            if (hasAverage)
            {
                var rowValues = cells.Skip(row * columns).Take(columns).Where(cell => cell.Measure is not null)
                    .Select(cell => cell.Measure!.Value).ToArray();
                var text = rowValues.Length == 0 ? "" : rowValues.Average().ToString("0.#");
                if (compare == ActivityCompareMode.SameClock && !isAverageRow && rowValues.Length > 0 && wholeDay is { } whole)
                    text += $"{Environment.NewLine}{ActivityComparer.FormatDelta(rowValues.Average() - whole)}";
                var summaryLabel = new TextBlock
                {
                    Text = text, FontSize = compact ? 11 : 12, TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                };
                ToolTipService.SetToolTip(summaryLabel, isAverageRow
                    ? "Average of this row's available interval values (whole-day average)."
                    : "Average of this day's intervals with evidence; gaps excluded. Second line: difference from the whole-day average.");
                AutomationProperties.SetAutomationId(summaryLabel, $"{idPrefix}-{rowId}-RowAverage");
                Grid.SetRow(summaryLabel, row + 1);
                Grid.SetColumn(summaryLabel, columns + 1);
                grid.Children.Add(summaryLabel);
            }
            var label = new TextBlock { Text = rowText,
                FontSize = compact ? 11 : 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(label, row + 1);
            grid.Children.Add(label);
            for (var column = 0; column < columns; column++)
            {
                var index = row * columns + column;
                var cell = cells[index];
                var background = CellColor(cell, contrast, theme, colors, deviceStyle);
                // Known zero is common (nights, off hours), so its count stays legible but recedes behind positive counts.
                var quietZero = !deviceStyle && !contrast && cell.IsApplicable && !cell.IsFuture
                    && cell.Response == AnalyticsResponse.DidNotRespond;
                var foreground = contrast ? colors.GetColorValue(UIColorType.Foreground)
                    : cell.IsNetworkCount && cell.Response == AnalyticsResponse.Unknown
                        ? theme == ElementTheme.Dark ? Colors.White : Colors.Black
                    : quietZero ? QuietZeroText(theme) : TextColor(background);
                var comparison = comparisons?[index];
                var details = comparison is null ? cell.Details : $"{cell.Details} {comparison.Description}";
                var content = new Grid { MinWidth = 28, MinHeight = compact ? 22 : comparison is null ? 32 : 40,
                    Background = new SolidColorBrush(background), CornerRadius = new CornerRadius(4) };
                var glyph = new TextBlock
                {
                    FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = comparison is null || compact ? VerticalAlignment.Center : VerticalAlignment.Top,
                    Margin = comparison is null || compact ? new Thickness(0) : new Thickness(0, 5, 0, 0),
                    Foreground = new SolidColorBrush(foreground),
                    Opacity = !contrast && cell.IsApplicable && !cell.IsFuture && cell.Response == AnalyticsResponse.Unknown ? .65 : 1
                };
                glyph.Inlines.Add(new Run { Text = cell.Glyph(deviceStyle) });
                if (cell.NeedsEvidenceMarker)
                    glyph.Inlines.Add(new Run { Text = "?", FontSize = 9 });
                AutomationProperties.SetAutomationId(glyph, $"{idPrefix}-{rowId}-{column}-Glyph");
                AutomationProperties.SetAccessibilityView(glyph, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
                content.Children.Add(glyph);
                if (comparison is not null)
                    AddComparison(content, comparison, scaleHalf, compact, foreground, contrast, colors);
                var button = new Button
                {
                    Content = content, Padding = new Thickness(0), CornerRadius = new CornerRadius(4),
                    HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
                    Tag = index, Opacity = deviceStyle && cell.IsFuture && !contrast ? .45 : 1
                };
                if (cell.IsNetworkCount && cell.Response == AnalyticsResponse.Unknown && !contrast)
                {
                    button.Background = new SolidColorBrush(Colors.Transparent);
                    button.BorderBrush = new SolidColorBrush(theme == ElementTheme.Dark
                        ? Color.FromArgb(255, 70, 70, 61) : Color.FromArgb(255, 211, 216, 207));
                }
                AutomationProperties.SetAutomationId(button, $"{idPrefix}-{rowId}-{column}");
                AutomationProperties.SetName(button, details);
                ToolTipService.SetToolTip(button, details);
                button.Click += (_, _) => select(details);
                button.GotFocus += (_, _) =>
                {
                    select(details);
                    button.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
                };
                button.KeyDown += (_, e) => MoveFocus(index, columns, buttons, e);
                buttons.Add(button);
                Grid.SetRow(button, row + 1);
                Grid.SetColumn(button, column + 1);
                grid.Children.Add(button);
            }
        }
        if (focusedIndex is { } selected && selected < buttons.Count)
            buttons[selected].Focus(FocusState.Programmatic);
    }

    private static void AddComparison(Grid content, ActivityComparison comparison, decimal scaleHalf, bool compact,
        Color foreground, bool contrast, UISettings colors)
    {
        var ink = new SolidColorBrush(foreground);
        var bottom = new Grid { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 4, 3) };
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (!compact)
        {
            var deltaText = ActivityComparer.FormatDelta(comparison.Delta);
            // The mirrored invisible copy keeps the track centred whichever side shows the number.
            foreach (var side in new[] { 0, 2 })
            {
                var text = new TextBlock
                {
                    Text = deltaText, FontSize = 9, Foreground = ink, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(side == 0 ? 0 : 3, 0, side == 0 ? 3 : 0, 0),
                    Opacity = side == (comparison.Delta < 0 ? 0 : 2) ? 1 : 0
                };
                Grid.SetColumn(text, side);
                bottom.Children.Add(text);
            }
        }
        var fraction = scaleHalf <= 0 ? 0 : Math.Min(1d, (double)(Math.Abs(comparison.Delta) / scaleHalf));
        var track = new Grid
        {
            Height = 4, VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(track, 1);
        track.ColumnDefinitions.Add(new ColumnDefinition());
        track.ColumnDefinitions.Add(new ColumnDefinition());
        var back = new Border
        {
            Background = new SolidColorBrush(contrast ? colors.GetColorValue(UIColorType.Foreground) : Colors.Black),
            Opacity = contrast ? .35 : .2, CornerRadius = new CornerRadius(2)
        };
        Grid.SetColumnSpan(back, 2);
        track.Children.Add(back);
        if (fraction > 0)
        {
            var half = new Grid();
            var above = comparison.Delta > 0;
            half.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(above ? fraction : 1 - fraction, GridUnitType.Star) });
            half.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(above ? 1 - fraction : fraction, GridUnitType.Star) });
            var bar = new Border
            {
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(contrast ? colors.GetColorValue(UIColorType.Foreground)
                    : above ? Color.FromArgb(255, 255, 215, 94) : Color.FromArgb(255, 158, 196, 255))
            };
            Grid.SetColumn(bar, above ? 0 : 1);
            half.Children.Add(bar);
            Grid.SetColumn(half, above ? 1 : 0);
            track.Children.Add(half);
        }
        bottom.Children.Add(track);
        content.Children.Add(bottom);
    }

    internal static Color CellColor(DeviceActivityCell cell, bool contrast, ElementTheme theme, UISettings colors,
        bool deviceStyle = false)
    {
        if (contrast) return colors.GetColorValue(UIColorType.Background);
        if (!cell.IsApplicable) return theme == ElementTheme.Dark ? Color.FromArgb(255, 32, 32, 32) : Colors.White;
        if (cell.IsNetworkCount && cell.Response == AnalyticsResponse.Unknown) return Colors.Transparent;
        if (cell.Response == AnalyticsResponse.Unknown)
            return deviceStyle ? theme == ElementTheme.Dark ? Color.FromArgb(255, 32, 32, 32) : Colors.White
                : theme == ElementTheme.Dark ? Color.FromArgb(255, 55, 60, 67) : Color.FromArgb(255, 233, 237, 241);
        if (cell.Response == AnalyticsResponse.DidNotRespond)
            return deviceStyle ? Color.FromArgb(255, 230, 174, 66)
                : theme == ElementTheme.Dark ? Color.FromArgb(255, 42, 45, 49) : Color.FromArgb(255, 243, 245, 247);
        var fraction = (double)(cell.Fraction ?? 0);
        var low = theme == ElementTheme.Dark && !cell.IsNetworkCount ? Color.FromArgb(255, 38, 60, 47) : Color.FromArgb(255, 206, 232, 216);
        return Color.FromArgb(255, (byte)(low.R + (21 - low.R) * fraction),
            (byte)(low.G + (114 - low.G) * fraction), (byte)(low.B + (60 - low.B) * fraction));
    }

    private static Color QuietZeroText(ElementTheme theme) =>
        theme == ElementTheme.Dark ? Color.FromArgb(255, 160, 166, 174) : Color.FromArgb(255, 96, 104, 115);

    private static Color TextColor(Color background)
    {
        static double Linear(byte value) => value / 255d <= .04045 ? value / 255d / 12.92 : Math.Pow((value / 255d + .055) / 1.055, 2.4);
        var luminance = .2126 * Linear(background.R) + .7152 * Linear(background.G) + .0722 * Linear(background.B);
        return luminance > .179 ? Colors.Black : Colors.White;
    }

    private static void MoveFocus(int index, int columns, List<Button> buttons, KeyRoutedEventArgs e)
    {
        var next = e.Key switch
        {
            VirtualKey.Left => index - 1, VirtualKey.Right => index + 1,
            VirtualKey.Up => index - columns, VirtualKey.Down => index + columns,
            VirtualKey.Home => index / columns * columns, VirtualKey.End => (index / columns + 1) * columns - 1,
            _ => index
        };
        if (next == index) return;
        e.Handled = true;
        buttons[Math.Clamp(next, 0, buttons.Count - 1)].Focus(FocusState.Keyboard);
    }
}
