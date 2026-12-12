using System.Net;

namespace FingVibe.Core.Models;

public enum ScanStage
{
    Quick,
    Slow
}

public enum ScanStep
{
    QuickPing,
    QuickConfirm,
    ServiceDiscovery,
    Details,
    BackgroundArp,
    SleepRetry
}

public enum DetectionMethod
{
    Icmp,
    Arp,
    ServiceDiscovery
}

public sealed record ScanMeasurementSettings(
    int PingConcurrency,
    int PingTimeoutMilliseconds,
    int ArpConcurrency,
    TimeSpan QuickRetryPause,
    IReadOnlyList<TimeSpan> SleepRetryOffsets);

// Times are measured from the start of the scan. Round distinguishes repeated steps such as sleep retries.
public sealed record ScanStepMeasurement(
    ScanStep Step, int Round, TimeSpan Started, TimeSpan Ended, int Checked, int Confirmed);

// Attempt counts probes of the same method for that address within this scan, starting at 1.
public sealed record ScanDetection(
    IPAddress Address, DetectionMethod Method, int Attempt, ScanStage Stage, TimeSpan Elapsed, long? LatencyMilliseconds);

public sealed record ScanMeasurements(
    ScanMeasurementSettings Settings,
    int TotalAddresses,
    int KnownAddresses,
    TimeSpan? QuickPhaseDuration,
    TimeSpan Duration,
    bool Completed,
    IReadOnlyList<ScanStepMeasurement> Steps,
    IReadOnlyList<ScanDetection> Detections,
    IReadOnlyList<IPAddress> MissedKnownAddresses);

// Collects measurements while one scan runs. Recording never influences scan decisions.
public sealed class ScanMeasurementRecorder
{
    private readonly object _sync = new();
    private readonly List<ScanStepMeasurement> _steps = [];
    private readonly Dictionary<IPAddress, ScanDetection> _detections = new();
    private ScanMeasurementSettings? _settings;
    private int _totalAddresses;
    private int _knownAddresses;
    private TimeSpan? _quickPhaseDuration;
    private TimeSpan _duration;
    private bool _completed;
    private IReadOnlyList<IPAddress> _missedKnown = [];

    internal void Start(ScanMeasurementSettings settings, int totalAddresses, int knownAddresses)
    {
        lock (_sync)
        {
            _settings = settings;
            _totalAddresses = totalAddresses;
            _knownAddresses = knownAddresses;
        }
    }

    internal void Step(ScanStepMeasurement step)
    {
        lock (_sync) _steps.Add(step);
    }

    // Only the first detection of an address is kept; later updates of the same device are enrichment.
    internal void Detected(ScanDetection detection)
    {
        lock (_sync) _detections.TryAdd(detection.Address, detection);
    }

    internal void QuickPhaseEnded(TimeSpan elapsed)
    {
        lock (_sync) _quickPhaseDuration = elapsed;
    }

    internal void Finish(TimeSpan elapsed, bool completed, IReadOnlyList<IPAddress> missedKnown)
    {
        lock (_sync)
        {
            _duration = elapsed;
            _completed = completed;
            _missedKnown = missedKnown;
        }
    }

    public bool HasStarted
    {
        get { lock (_sync) return _settings is not null; }
    }

    public ScanMeasurements Snapshot()
    {
        lock (_sync)
        {
            if (_settings is null) throw new InvalidOperationException("No scan measurements were recorded.");
            return new ScanMeasurements(_settings, _totalAddresses, _knownAddresses, _quickPhaseDuration, _duration,
                _completed, _steps.ToArray(),
                _detections.Values.OrderBy(item => item.Elapsed).ThenBy(item => item.Address.ToString(), StringComparer.Ordinal)
                    .ToArray(),
                _missedKnown);
        }
    }
}
