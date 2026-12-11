using FingVibe.App;
using FingVibe.Core.Models;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class StartupScanPresentationTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-11T20:00:00Z");

    [Theory]
    [InlineData(15, false)]
    [InlineData(30, true)]
    [InlineData(60, false)]
    [InlineData(120, true)]
    [InlineData(240, false)]
    public void FreshnessUsesTwiceTheConfiguredIntervalRegardlessOfScheduling(int minutes, bool enabled)
    {
        var settings = new PeriodicScanSettings(enabled, minutes);
        var atCutoff = new ScanSnapshot("192.0.2.0/24", Now.AddMinutes(-2 * minutes), []);

        Assert.True(StartupScanPresentation.IsOld(atCutoff, settings, Now));
        Assert.False(StartupScanPresentation.IsFresh(atCutoff, settings, Now));
        Assert.True(StartupScanPresentation.IsFresh(atCutoff with
        {
            CompletedAt = atCutoff.CompletedAt.AddTicks(1)
        }, settings, Now));
        Assert.True(StartupScanPresentation.IsOld(atCutoff with
        {
            CompletedAt = atCutoff.CompletedAt.AddTicks(-1)
        }, settings, Now));
    }

    [Theory]
    [InlineData(ScanCheckpointState.Pending)]
    [InlineData(ScanCheckpointState.Incomplete)]
    public void RecentUnfinishedScansDoNotBecomeFresh(ScanCheckpointState state)
    {
        var scan = new ScanSnapshot("192.0.2.0/24", Now.AddMinutes(-1), []) { State = state };
        Assert.False(StartupScanPresentation.IsFresh(scan, PeriodicScanSettings.Default, Now));
        Assert.False(StartupScanPresentation.IsFresh(scan with
        {
            State = ScanCheckpointState.Complete, CompletedAt = Now.AddMinutes(1)
        }, PeriodicScanSettings.Default, Now));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(14.99, 0)]
    [InlineData(15.5, 0.4)]
    [InlineData(17.5, 0.4)]
    [InlineData(18, 0)]
    [InlineData(29.5, 0)]
    [InlineData(30.5, 0.4)]
    [InlineData(32.5, 0.4)]
    [InlineData(33, 0)]
    [InlineData(45.5, 0.4)]
    [InlineData(47.5, 0.4)]
    [InlineData(48, 0)]
    [InlineData(59.5, 0)]
    [InlineData(60.5, 0)]
    [InlineData(75.5, 0)]
    public void PulseIsBoundedToThreeSecondWindowsInTheFirstMinute(double seconds, double opacity)
    {
        Assert.Equal(opacity, StartupScanPresentation.PulseOpacity(TimeSpan.FromSeconds(seconds), true), 6);
        Assert.Equal(0, StartupScanPresentation.PulseOpacity(TimeSpan.FromSeconds(seconds), false));
    }

    [Theory]
    [InlineData(61, "1 hour ago")]
    [InlineData(540, "9 hours ago")]
    [InlineData(570, "10 hours ago")]
    [InlineData(2880, "2 days ago")]
    [InlineData(57600, "1 month ago")]
    public void ReminderShowsRoundedLargestUnitAndExpiresAtOneMinute(int ageMinutes, string age)
    {
        var scan = new ScanSnapshot("192.0.2.0/24", Now.AddMinutes(-ageMinutes), []);
        Assert.Equal($"Scan is old ({age}). Please run a fresh scan.",
            StartupScanPresentation.ReminderText(scan, TimeSpan.Zero, Now));
        Assert.NotNull(StartupScanPresentation.ReminderText(scan, TimeSpan.FromSeconds(59.99), Now));
        Assert.Null(StartupScanPresentation.ReminderText(scan, TimeSpan.FromMinutes(1), Now));
        Assert.Null(StartupScanPresentation.ReminderText(scan, TimeSpan.FromMinutes(2), Now));
    }
}
