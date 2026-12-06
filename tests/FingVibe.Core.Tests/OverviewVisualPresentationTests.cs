using FingVibe.App;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class OverviewVisualPresentationTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void PointsLeaveRoomForCurveTailsAndStayEquallySpaced(int count)
    {
        var points = OverviewVisualPresentation.SpeedPoints(Enumerable.Range(1, count).Select(i => i * 1_000_000d).ToArray(), 400, 16);
        Assert.Equal(count, points.Count);
        Assert.True(points[0].X > 0);
        Assert.True(points[^1].X < 400);
        for (var index = 0; index < count; index++)
            Assert.Equal(400d * (index + 1) / (count + 1), points[index].X, 8);
        Assert.All(points, point => Assert.InRange(point.Y, 34, 52));
    }

    [Fact]
    public void EqualAndEnlargedLabelsRemainFiniteWithoutClipping()
    {
        var points = OverviewVisualPresentation.SpeedPoints([0, 0, 0], 400, 40);
        Assert.All(points, point => Assert.Equal(67, point.Y));
        Assert.Empty(OverviewVisualPresentation.SpeedPoints([], 400, 16));
        Assert.Equal("915 Mbps", OverviewVisualPresentation.DownloadText(914_600_000));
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
