using FingVibe.App;
using FingVibe.Core.Models;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class ScanProgressPresentationTests
{
    [Theory]
    [InlineData(204, 36, 4)]
    [InlineData(44, 36, 4)]
    [InlineData(6, 6, 1)]
    public void BorderProgressUsesTheRoundedStrokeCenterline(double width, double height, double radius)
    {
        var expected = 2 * (width - 4 + height - 4 - 4 * radius) + 2 * Math.PI * radius;
        var perimeter = ScanProgressPresentation.BorderLength(width, height);
        Assert.Equal(expected, perimeter, 8);
        Assert.Equal(expected * 0.9, ScanProgressPresentation.FilledWidth(90, 100, perimeter), 8);
    }

    [Fact]
    public void UnmeasuredBorderHasNoProgressLength() =>
        Assert.Equal(0, ScanProgressPresentation.BorderLength(0, 0));

    [Theory]
    [InlineData(0, 254, 1000, 0)]
    [InlineData(127, 254, 1000, 500)]
    [InlineData(5, 100, 1000, 50)]
    [InlineData(90, 100, 1000, 900)]
    [InlineData(234, 254, 1016, 936)]
    [InlineData(254, 254, 1000, 1000)]
    [InlineData(300, 254, 1000, 1000)]
    [InlineData(-1, 254, 1000, 0)]
    [InlineData(0, 0, 1000, 0)]
    [InlineData(127, 254, 0, 0)]
    public void BorderFillRetainsTheMeasuredFraction(double completed, double maximum, double width, double expected)
    {
        Assert.Equal(expected, ScanProgressPresentation.FilledWidth(completed, maximum, width), 8);
    }

    [Theory]
    [InlineData(LanScanPhase.FirstPass, 0, 254, "Finding devices: 0 of 254 addresses checked")]
    [InlineData(LanScanPhase.FirstPass, 254, 254, "Finding devices: 254 of 254 addresses checked")]
    [InlineData(LanScanPhase.QuickConfirm, 0, 16, "Finding devices: rechecking previously seen devices, 0 of 16 checked")]
    [InlineData(LanScanPhase.QuickConfirm, 16, 16, "Finding devices: rechecking previously seen devices, 16 of 16 checked")]
    [InlineData(LanScanPhase.Background, 0, 241, "Checking in background: 0 of 241 checks done")]
    [InlineData(LanScanPhase.Background, 120, 241, "Checking in background: 120 of 241 checks done")]
    public void ProgressMessageNamesTheUserFacingStageAndItsOwnCount(LanScanPhase phase, int completed, int total, string expected)
    {
        var message = ScanProgressPresentation.Message(new LanScanProgress(phase, completed, total));

        Assert.Equal(expected, message);
        Assert.DoesNotMatch(@"\(\d/\d\)|ARP|ICMP", message);
    }

    [Theory]
    [InlineData(LanScanPhase.FirstPass, 12, 254, "ICMP ping: 12/254 addresses")]
    [InlineData(LanScanPhase.QuickConfirm, 3, 16, "Fresh ARP and one ping retry: 3/16 previously seen addresses")]
    [InlineData(LanScanPhase.Background, 40, 241, "Device details, one ARP per never-seen address and spaced retries for sleeping devices: 40/241")]
    public void ProgressDetailKeepsProtocolCounters(LanScanPhase phase, int completed, int total, string expected)
    {
        Assert.Equal(expected, ScanProgressPresentation.Detail(new LanScanProgress(phase, completed, total)));
    }

    [Theory]
    [InlineData(0, "0:00 elapsed")]
    [InlineData(9.9, "0:09 elapsed")]
    [InlineData(65, "1:05 elapsed")]
    [InlineData(3725, "62:05 elapsed")]
    [InlineData(-3, "0:00 elapsed")]
    public void ElapsedTimeIsShownWithoutAnEstimate(double seconds, string expected)
    {
        Assert.Equal(expected, ScanProgressPresentation.Elapsed(TimeSpan.FromSeconds(seconds)));
    }
}
