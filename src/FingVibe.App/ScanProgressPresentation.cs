using FingVibe.Core.Models;

namespace FingVibe.App;

internal static class ScanProgressPresentation
{
    internal static double BorderLength(double width, double height)
    {
        var w = Math.Max(0, width - 4);
        var h = Math.Max(0, height - 4);
        var radius = Math.Min(4, Math.Min(w, h) / 2);
        return 2 * (w + h - 4 * radius) + 2 * Math.PI * radius;
    }

    internal static double FilledWidth(double completed, double maximum, double trackWidth) =>
        Math.Max(0, trackWidth) * Math.Clamp(completed / Math.Max(1, maximum), 0, 1);

    // User-facing stages; neither a phase counter nor an ETA, because remaining work depends on who answers.
    internal static string Message(LanScanProgress progress) => progress.Phase switch
    {
        LanScanPhase.FirstPass => $"Finding devices: {progress.Completed:N0} of {progress.Total:N0} addresses checked",
        LanScanPhase.QuickConfirm =>
            $"Finding devices: rechecking previously seen devices, {progress.Completed:N0} of {progress.Total:N0} checked",
        LanScanPhase.Background => $"Checking in background: {progress.Completed:N0} of {progress.Total:N0} checks done",
        _ => throw new ArgumentOutOfRangeException(nameof(progress), progress.Phase, "Unknown LAN scan phase.")
    };

    // Protocol-level counters stay available as optional detail (tooltip and help text).
    internal static string Detail(LanScanProgress progress) => progress.Phase switch
    {
        LanScanPhase.FirstPass => $"ICMP ping: {progress.Completed:N0}/{progress.Total:N0} addresses",
        LanScanPhase.QuickConfirm =>
            $"Fresh ARP and one ping retry: {progress.Completed:N0}/{progress.Total:N0} previously seen addresses",
        LanScanPhase.Background =>
            $"Device details, one ARP per never-seen address and spaced retries for sleeping devices: {progress.Completed:N0}/{progress.Total:N0}",
        _ => throw new ArgumentOutOfRangeException(nameof(progress), progress.Phase, "Unknown LAN scan phase.")
    };

    internal static string Elapsed(TimeSpan elapsed)
    {
        var whole = elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed;
        return $"{(int)whole.TotalMinutes}:{whole.Seconds:00} elapsed";
    }
}
