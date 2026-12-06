namespace FingVibe.App;

internal static class OverviewVisualPresentation
{
    internal static string DownloadText(double bitsPerSecond) => $"{SpeedRating.FormatMbps(SpeedRating.DisplayMbps(bitsPerSecond))} Mbps";

    internal static double[] TableColumnWidths(double available, double device, double firstSeen)
    {
        var ageWidth = Math.Min(firstSeen, available / 3);
        var deviceWidth = Math.Min(device, (available - ageWidth) * 0.6);
        return [deviceWidth, ageWidth, available - ageWidth - deviceWidth];
    }

    internal static int PreviewRowCount(int total, double availableHeight, double rowHeight, double footerHeight)
    {
        if (total == 0) return 0;
        if (total * rowHeight <= availableHeight) return total;
        return Math.Min(total, (int)Math.Max(0, Math.Floor((availableHeight - footerHeight) / rowHeight)));
    }

    internal static IReadOnlyList<(double X, double Y)> SpeedPoints(IReadOnlyList<double> values, double width, double labelHeight)
    {
        if (values.Count == 0) return [];
        var min = values.Min();
        var range = values.Max() - min;
        return values.Select((value, index) => (
            width * (index + 1) / (values.Count + 1),
            labelHeight + 18 + (range == 0 ? 9 : 18 * (1 - (value - min) / range)))).ToArray();
    }

    internal static (byte R, byte G, byte B)? DominantColor(byte[] bgra)
    {
        var bins = new Dictionary<int, (int Count, long R, long G, long B)>();
        for (var index = 0; index + 3 < bgra.Length; index += 4)
        {
            var b = bgra[index];
            var g = bgra[index + 1];
            var r = bgra[index + 2];
            if (bgra[index + 3] < 192 || Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) < 32)
                continue; // Transparent edges and neutral backgrounds should not drown out the brand color.
            var key = (r / 32 << 6) | (g / 32 << 3) | b / 32;
            bins.TryGetValue(key, out var bin);
            bins[key] = (bin.Count + 1, bin.R + r, bin.G + g, bin.B + b);
        }
        if (bins.Count == 0) return null;
        var dominant = bins.Values.MaxBy(bin => bin.Count);
        return ((byte)(dominant.R / dominant.Count), (byte)(dominant.G / dominant.Count), (byte)(dominant.B / dominant.Count));
    }
}
