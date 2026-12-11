using FingVibe.Core.Models;

namespace FingVibe.App;

internal static class StartupScanPresentation
{
    public static bool IsOld(ScanSnapshot scan, PeriodicScanSettings settings, DateTimeOffset now) =>
        now - scan.CompletedAt >= TimeSpan.FromMinutes(2 * settings.Normalize().IntervalMinutes);

    public static bool IsFresh(ScanSnapshot scan, PeriodicScanSettings settings, DateTimeOffset now) =>
        scan.State == ScanCheckpointState.Complete && scan.CompletedAt <= now && !IsOld(scan, settings, now);

    public static string? ReminderText(ScanSnapshot scan, TimeSpan sinceStartup, DateTimeOffset now) =>
        sinceStartup >= TimeSpan.Zero && sinceStartup < TimeSpan.FromMinutes(1)
            ? $"Scan is old ({DeviceDetailsPresentation.HistoryAge(scan.CompletedAt, now)}). Please run a fresh scan."
            : null;

    public static double PulseOpacity(TimeSpan sinceStartup, bool animationsEnabled)
    {
        var seconds = sinceStartup.TotalSeconds;
        if (!animationsEnabled || seconds < 15 || seconds >= 60 || seconds % 15 >= 3) return 0;
        return 0.4 * (1 - Math.Cos(2 * Math.PI * seconds)) / 2;
    }
}
