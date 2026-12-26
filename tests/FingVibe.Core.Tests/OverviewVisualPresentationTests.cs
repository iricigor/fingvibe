using FingVibe.App;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class OverviewVisualPresentationTests
{
    [Theory]
    [InlineData(0, 100, 20, 32, 0)]
    [InlineData(4, 100, 20, 32, 4)]
    [InlineData(5, 100, 20, 32, 5)]
    [InlineData(6, 100, 20, 32, 3)]
    [InlineData(10, 92, 20, 32, 3)]
    [InlineData(10, 91, 20, 32, 2)]
    [InlineData(10, 40, 20, 32, 0)]
    [InlineData(10, -10, 20, 32, 0)]
    [InlineData(10, 100, 40, 40, 1)]
    public void PreviewFitsCompleteRowsAndReservesFooterOnlyForOverflow(
        int total, double available, double rowHeight, double footerHeight, int expected)
    {
        var count = OverviewVisualPresentation.PreviewRowCount(total, available, rowHeight, footerHeight);
        Assert.Equal(expected, count);
        if (count > 0)
            Assert.True(count * rowHeight + (count < total ? footerHeight : 0) <= available);
    }

    [Fact]
    public void TableColumnsFitMeasuredContentAndRebalanceForLongNamesOrNarrowWindows()
    {
        var shortNames = OverviewVisualPresentation.TableColumnWidths(480, 140, 80);
        var longNames = OverviewVisualPresentation.TableColumnWidths(480, 220, 80);
        Assert.Equal(new[] { 140d, 80, 260 }, shortNames);
        Assert.Equal(new[] { 220d, 80, 180 }, longNames);
        var narrow = OverviewVisualPresentation.TableColumnWidths(240, 220, 80);
        Assert.Equal(240, narrow.Sum(), 8);
        Assert.True(narrow[0] < longNames[0]);
        Assert.True(narrow[2] > 0);
        var enlarged = OverviewVisualPresentation.TableColumnWidths(240, 440, 160);
        Assert.Equal(240, enlarged.Sum(), 8);
        Assert.All(enlarged, width => Assert.True(width > 0));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void PointsLeaveRoomForCurveTailsAndStayEquallySpaced(int count)
    {
        var points = OverviewVisualPresentation.SpeedPoints(Enumerable.Range(1, count).Select(i => i * 1_000_000d).ToArray(), 400, 16);
        Assert.Equal(count, points.Count);
        Assert.True(points[0].X > 0);
        Assert.True(points[^1].X < 400);
        for (var index = 0; index < count; index++)
            Assert.Equal(400d * (index + 1) / (count + 1), points[index].X, 8);
        Assert.All(points, point => Assert.InRange(point.Y, 34, 114));
    }

    [Fact]
    public void EqualAndEnlargedLabelsRemainFiniteWithoutClipping()
    {
        var points = OverviewVisualPresentation.SpeedPoints([0, 0, 0], 400, 40);
        Assert.All(points, point => Assert.Equal(138, point.Y));
        Assert.Empty(OverviewVisualPresentation.SpeedPoints([], 400, 16));
        Assert.Equal("915 Mbps", OverviewVisualPresentation.DownloadText(914_600_000));
    }

    [Fact]
    public void TenfoldDropIsProportionalToZeroBaselineAndVisiblySeparated()
    {
        var points = OverviewVisualPresentation.SpeedPoints([933_000_000, 93_000_000, 94_000_000], 600, 16);
        const double baseline = 114;
        Assert.True(points[1].Y - points[0].Y >= 70);
        Assert.Equal(93d / 933, (baseline - points[1].Y) / (baseline - points[0].Y), 8);
        Assert.Equal(94d / 933, (baseline - points[2].Y) / (baseline - points[0].Y), 8);

        var similar = OverviewVisualPresentation.SpeedPoints([933_000_000, 930_000_000], 600, 16);
        Assert.InRange(similar[1].Y - similar[0].Y, 0, 1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(94_000_000)]
    public void EqualMeasurementsHaveVisibleDecorativeCurvatureWithoutMovingTheDots(double speed)
    {
        var points = OverviewVisualPresentation.SpeedPoints([speed, speed, speed, speed, speed], 600, 16);
        for (var index = 1; index < points.Count; index++)
        {
            var left = points[index - 1];
            var right = points[index];
            var controls = OverviewVisualPresentation.SpeedCurveControls(left, right);
            double CurveY(double t) => Math.Pow(1 - t, 3) * left.Y
                + 3 * Math.Pow(1 - t, 2) * t * controls.First.Y
                + 3 * (1 - t) * t * t * controls.Second.Y + t * t * t * right.Y;
            Assert.Equal(left.Y, CurveY(0));
            Assert.Equal(right.Y, CurveY(1));
            Assert.True(CurveY(0.25) - left.Y >= 4);
            Assert.True(right.Y - CurveY(0.75) >= 4);
        }
    }

    [Fact]
    public void DominantColorIgnoresNeutralAndTransparentBackgroundPixels()
    {
        byte[] logo = [255, 255, 255, 255, 255, 255, 255, 255,
            0, 0, 255, 0, 120, 0, 224, 255, 124, 0, 228, 255, 255, 0, 0, 255];
        Assert.Equal(((byte)226, (byte)0, (byte)122), OverviewVisualPresentation.DominantColor(logo));
        Assert.Null(OverviewVisualPresentation.DominantColor([255, 255, 255, 255]));
    }
}
