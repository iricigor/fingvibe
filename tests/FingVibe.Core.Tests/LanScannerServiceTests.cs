using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading.Channels;
using FingVibe.App;
using FingVibe.Core.Models;
using FingVibe.Core.Networking;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class LanScannerServiceTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    // A /29 has six usable addresses: 192.0.2.1 through 192.0.2.6.
    private static readonly LanNetwork Network = new(
        "Ethernet", IPAddress.Parse("192.0.2.5"), IPAddress.Parse("192.0.2.0"), 29, true, IPAddress.Parse("192.0.2.1"));

    private static readonly string[] Addresses = Enumerable.Range(1, 6).Select(host => $"192.0.2.{host}").ToArray();

    private readonly ObservedTime _time = new(new DateTimeOffset(2026, 11, 6, 8, 0, 0, TimeSpan.Zero));
    private readonly ScriptedIcmp _icmp = new();
    private readonly RecordingEnricher _enricher = new();
    private readonly Recorder<ScanResult> _results = new();
    private readonly Recorder<LanScanProgress> _progress = new();
    private readonly ConcurrentDictionary<string, int> _arpCalls = new();
    private Func<IPAddress, LanNetwork, CancellationToken, Task<PhysicalAddress?>> _arp =
        (_, _, _) => Task.FromResult<PhysicalAddress?>(null);

    private LanScannerService Scanner(int timeoutMilliseconds = 700, int maximumConcurrency = 64) =>
        new(timeoutMilliseconds, maximumConcurrency, _enricher,
            (_, _) => Task.FromResult(new ScanDiscovery(
                new Dictionary<IPAddress, IReadOnlyList<SsdpDeviceInfo>>(),
                new Dictionary<IPAddress, MdnsDeviceInfo>())),
            _icmp.SendAsync, _time, (address, network, token) =>
            {
                _arpCalls.AddOrUpdate(address.ToString(), 1, (_, count) => count + 1);
                return _arp(address, network, token);
            });

    private static IReadOnlySet<IPAddress> Known(params int[] hosts) =>
        hosts.Select(host => IPAddress.Parse($"192.0.2.{host}")).ToHashSet();

    // Advances fake time in one-second steps until the scan finishes, as a real clock would.
    private async Task<T> RunToEndAsync<T>(Task<T> scan, int maximumSeconds = 300)
    {
        for (var second = 0; second < maximumSeconds && !scan.IsCompleted; second++)
        {
            await Task.Delay(5);
            _time.Advance(TimeSpan.FromSeconds(1));
        }
        return await scan.WaitAsync(Timeout);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (!condition()) await Task.Delay(5, timeout.Token);
    }

    private sealed class Checkpoints
    {
        public Recorder<(IReadOnlyList<ScanResult> Results, ScanCheckpointState State)> Items { get; } = new();

        public Task Save(IReadOnlyList<ScanResult> results, ScanCheckpointState state)
        {
            Items.Report((results, state));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void QuickPhaseUsesSixtyFourPingsAndSlowPhaseSpacesSleepRetries()
    {
        Assert.Equal(700, LanScannerService.DefaultTimeoutMilliseconds);
        Assert.Equal(64, LanScannerService.DefaultMaximumConcurrency);
        Assert.Equal(32, FreshArpProbe.MaximumConcurrency);
        Assert.Equal(TimeSpan.FromSeconds(1), LanScannerService.QuickRetryPause);
        Assert.Equal([TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(45), TimeSpan.FromMinutes(2)],
            LanScannerService.SleepRetryOffsets);
    }

    [Fact]
    public async Task QuickPhasePublishesPresenceBeforeDetailsAndNeverSeenMissesGetOneBackgroundArpOnly()
    {
        _icmp.Respond = (address, _) => address is "192.0.2.1" or "192.0.2.2" ? ScriptedIcmp.Reply() : ScriptedIcmp.Miss();
        var checkpoints = new Checkpoints();
        int? enrichedAtHandoff = null, arpAtHandoff = null;

        // No time advances: with no previously seen addresses there is no pause, retry or sleep wait.
        var summary = await Scanner().ScanAsync(Network, _results, _progress, checkpoint: checkpoints.Save,
            quickPhaseCompleted: () =>
            {
                enrichedAtHandoff = _enricher.Enriched.Count;
                arpAtHandoff = _arpCalls.Count;
                return Task.CompletedTask;
            }).WaitAsync(Timeout);

        Assert.Equal(new ScanSummary(6, 2, 4), summary);
        Assert.Equal(0, enrichedAtHandoff);
        Assert.Equal(0, arpAtHandoff);
        Assert.Equal(Enumerable.Repeat(1, 6), Addresses.Select(_icmp.AttemptsFor));
        Assert.Equal(Addresses.Skip(2), _arpCalls.Keys.Order());
        Assert.All(_arpCalls.Values, count => Assert.Equal(1, count));

        var quick = checkpoints.Items.Items.First();
        Assert.Equal(ScanCheckpointState.Pending, quick.State);
        Assert.Equal(["192.0.2.1", "192.0.2.2"], quick.Results.Select(result => result.AddressText).Order());
        Assert.All(quick.Results, result =>
        {
            Assert.True(result.DetailsPending);
            Assert.Null(result.DeviceName);
            Assert.Equal(3, result.RoundtripTimeMilliseconds);
        });
        var final = checkpoints.Items.Items.Last();
        Assert.Equal(ScanCheckpointState.Complete, final.State);
        Assert.Single(checkpoints.Items.Items, item => item.State == ScanCheckpointState.Complete);
        Assert.All(final.Results, result =>
        {
            Assert.False(result.DetailsPending);
            Assert.Equal($"device-{result.Address.GetAddressBytes()[3]}", result.DeviceName);
        });
        Assert.Equal(Addresses.Skip(2), _results.Items.Where(result => result.Status == HostStatus.Unreachable)
            .Select(result => result.AddressText).Order());
        Assert.Equal([LanScanPhase.FirstPass, LanScanPhase.Background], _progress.Items.Select(item => item.Phase).Distinct());
    }

    [Fact]
    public async Task OnlyPreviouslySeenMissesGetQuickArpAndOneShortRetryBeforeTheHandoff()
    {
        var mac = PhysicalAddress.Parse("001122334499");
        _icmp.Respond = (address, attempt) => address == "192.0.2.1" || address == "192.0.2.3" && attempt == 2
            ? ScriptedIcmp.Reply() : ScriptedIcmp.Miss();
        _arp = (address, network, _) =>
        {
            Assert.Equal(Network, network);
            return Task.FromResult(address.ToString() == "192.0.2.4" ? mac : null);
        };
        var checkpoints = new Checkpoints();
        IReadOnlyDictionary<string, int>? arpAtHandoff = null;

        var summary = await RunToEndAsync(Scanner().ScanAsync(Network, _results, _progress, checkpoint: checkpoints.Save,
            knownAddresses: Known(3, 4), quickPhaseCompleted: () =>
            {
                arpAtHandoff = new Dictionary<string, int>(_arpCalls);
                return Task.CompletedTask;
            }));

        Assert.Equal(new ScanSummary(6, 3, 3), summary);
        Assert.Equal(["192.0.2.3", "192.0.2.4"], arpAtHandoff!.Keys.Order());
        Assert.Equal(["192.0.2.2", "192.0.2.3", "192.0.2.4", "192.0.2.5", "192.0.2.6"], _arpCalls.Keys.Order());
        Assert.All(_arpCalls.Values, count => Assert.Equal(1, count));
        Assert.Equal([1, 1, 2, 1, 1, 1], Addresses.Select(_icmp.AttemptsFor));

        var quick = checkpoints.Items.Items.First();
        Assert.Equal(["192.0.2.1", "192.0.2.3", "192.0.2.4"], quick.Results.Select(result => result.AddressText).Order());
        var arpOnly = Assert.Single(quick.Results, result => result.AddressText == "192.0.2.4");
        Assert.Equal(mac, arpOnly.MacAddress);
        Assert.Null(arpOnly.RoundtripTimeMilliseconds);
        Assert.Equal(new LanScanProgress(LanScanPhase.QuickConfirm, 0, 2),
            _progress.Items.First(item => item.Phase == LanScanPhase.QuickConfirm));

        var final = checkpoints.Items.Items.Last();
        Assert.Equal(ScanCheckpointState.Complete, final.State);
        Assert.Equal(mac, Assert.Single(final.Results, result => result.AddressText == "192.0.2.4").MacAddress);
        Assert.Null(Assert.Single(_enricher.Ttls, item => item.Address == "192.0.2.4").Ttl);
    }

    [Fact]
    public async Task SleepingKnownDevicesAreRetriedAtSpacedOffsetsAndAbsenceIsFinalOnlyAtTheEnd()
    {
        _icmp.Respond = (address, attempt) => address == "192.0.2.1" || address == "192.0.2.2" && attempt == 4
            ? ScriptedIcmp.Reply() : ScriptedIcmp.Miss();
        var checkpoints = new Checkpoints();
        var scan = Scanner().ScanAsync(Network, _results, _progress, checkpoint: checkpoints.Save, knownAddresses: Known(2));

        await _progress.WaitForAsync(item => item.Phase == LanScanPhase.QuickConfirm);
        await AdvancePastQuickRetryPauseAsync();
        Assert.Equal(new LanScanProgress(LanScanPhase.Background, 0, 8),
            await _progress.WaitForAsync(item => item.Phase == LanScanPhase.Background));
        await WaitUntilAsync(() => _arpCalls.Count == 5);
        Assert.Equal(2, _icmp.AttemptsFor("192.0.2.2"));

        _time.Advance(TimeSpan.FromSeconds(14));
        await Task.Delay(50);
        Assert.Equal(2, _icmp.AttemptsFor("192.0.2.2"));
        _time.Advance(TimeSpan.FromSeconds(1));
        await WaitUntilAsync(() => _icmp.AttemptsFor("192.0.2.2") == 3);
        Assert.Equal(2, _arpCalls["192.0.2.2"]);

        _time.Advance(TimeSpan.FromSeconds(29));
        await Task.Delay(50);
        Assert.Equal(3, _icmp.AttemptsFor("192.0.2.2"));
        Assert.False(scan.IsCompleted);
        Assert.DoesNotContain(checkpoints.Items.Items, item => item.State == ScanCheckpointState.Complete);
        Assert.DoesNotContain(_results.Items, item => item.Status == HostStatus.Unreachable);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(new ScanSummary(6, 2, 4), await scan.WaitAsync(Timeout));
        Assert.Equal(4, _icmp.AttemptsFor("192.0.2.2"));
        Assert.Equal(1, _icmp.AttemptsFor("192.0.2.3"));
        var final = checkpoints.Items.Items.Last();
        Assert.Equal(ScanCheckpointState.Complete, final.State);
        Assert.Equal("device-2", Assert.Single(final.Results, result => result.AddressText == "192.0.2.2").DeviceName);
        Assert.Equal(8, _progress.Items.Where(item => item.Phase == LanScanPhase.Background).Max(item => item.Completed));
    }

    [Fact]
    public async Task CancellationDuringTheSlowPhaseKeepsTheQuickCheckpointWithoutAbsenceOrMoreRetries()
    {
        _icmp.Respond = (address, _) => address == "192.0.2.1" ? ScriptedIcmp.Reply() : ScriptedIcmp.Miss();
        using var cancellation = new CancellationTokenSource();
        var checkpoints = new Checkpoints();
        var scan = Scanner().ScanAsync(Network, _results, _progress, cancellation.Token, checkpoints.Save, Known(2));

        await _progress.WaitForAsync(item => item.Phase == LanScanPhase.QuickConfirm);
        await AdvancePastQuickRetryPauseAsync();
        await _progress.WaitForAsync(item => item.Phase == LanScanPhase.Background);
        cancellation.Cancel();
        _time.Advance(TimeSpan.FromMinutes(5));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scan.WaitAsync(Timeout));
        Assert.Equal(2, _icmp.AttemptsFor("192.0.2.2"));
        Assert.Equal(ScanCheckpointState.Pending, checkpoints.Items.Items.First().State);
        Assert.DoesNotContain(checkpoints.Items.Items, item => item.State == ScanCheckpointState.Complete);
        Assert.DoesNotContain(_results.Items, item => item.Status == HostStatus.Unreachable);
    }

    [Fact]
    public async Task MeasurementsRecordMethodAttemptStageStepsAndMissedKnownAddresses()
    {
        var mac = PhysicalAddress.Parse("001122334499");
        _icmp.Respond = (address, attempt) => address == "192.0.2.1" || address == "192.0.2.3" && attempt == 2
            ? ScriptedIcmp.Reply() : ScriptedIcmp.Miss();
        _arp = (address, _, _) => Task.FromResult(address.ToString() == "192.0.2.5" ? mac : null);
        var measurements = new ScanMeasurementRecorder();

        await RunToEndAsync(Scanner().ScanAsync(Network, _results, _progress, knownAddresses: Known(3, 6),
            measurements: measurements));

        var recorded = measurements.Snapshot();
        Assert.True(recorded.Completed);
        Assert.Equal(6, recorded.TotalAddresses);
        Assert.Equal(2, recorded.KnownAddresses);
        Assert.Equal(64, recorded.Settings.PingConcurrency);
        Assert.Equal(LanScannerService.SleepRetryOffsets, recorded.Settings.SleepRetryOffsets);
        Assert.NotNull(recorded.QuickPhaseDuration);
        Assert.True(recorded.Duration >= recorded.QuickPhaseDuration);
        Assert.Equal(
            [("192.0.2.1", DetectionMethod.Icmp, 1, ScanStage.Quick),
                ("192.0.2.3", DetectionMethod.Icmp, 2, ScanStage.Quick),
                ("192.0.2.5", DetectionMethod.Arp, 1, ScanStage.Slow)],
            recorded.Detections.Select(item => (item.Address.ToString(), item.Method, item.Attempt, item.Stage))
                .OrderBy(item => item.Item1));
        Assert.Equal(["192.0.2.6"], recorded.MissedKnownAddresses.Select(address => address.ToString()));
        Assert.Equal([ScanStep.QuickPing, ScanStep.QuickConfirm, ScanStep.ServiceDiscovery, ScanStep.Details,
                ScanStep.BackgroundArp, ScanStep.SleepRetry],
            recorded.Steps.Select(step => step.Step).Distinct().Order());
        Assert.Equal([1, 2, 3], recorded.Steps.Where(step => step.Step == ScanStep.SleepRetry).Select(step => step.Round));
        var quickPing = Assert.Single(recorded.Steps, step => step.Step == ScanStep.QuickPing);
        Assert.Equal((6, 1), (quickPing.Checked, quickPing.Confirmed));
        var background = Assert.Single(recorded.Steps, step => step.Step == ScanStep.BackgroundArp);
        Assert.Equal((3, 1), (background.Checked, background.Confirmed));
    }

    [Fact]
    public async Task UnexpectedProbeErrorsFailTheScanInsteadOfCountingAsMisses()
    {
        _icmp.Respond = (_, _) => Task.FromException<IcmpEchoReply>(new InvalidOperationException("adapter failed"));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Scanner().ScanAsync(Network, _results, _progress));
        Assert.Equal("adapter failed", error.Message);
        Assert.Empty(_results.Items);
    }

    [Fact]
    public async Task TransientPingExceptionsAreOrdinaryMisses()
    {
        _icmp.Respond = (address, _) => address == "192.0.2.1" ? ScriptedIcmp.Reply() : ScriptedIcmp.PingFailure();
        Assert.Equal(new ScanSummary(6, 1, 5), await Scanner().ScanAsync(Network, _results, _progress).WaitAsync(Timeout));
    }

    [Theory]
    [InlineData("000000000000")]
    [InlineData("FFFFFFFFFFFF")]
    [InlineData("010000000001")]
    [InlineData("001122")]
    public async Task InvalidFreshArpMacFailsExplicitly(string mac)
    {
        _arp = (_, _, _) => Task.FromResult<PhysicalAddress?>(PhysicalAddress.Parse(mac));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Scanner().ScanAsync(Network, _results, _progress));
        Assert.Empty(_results.Items);
    }

    [Fact]
    public async Task UnexpectedArpFailuresFailExplicitlyInsteadOfBecomingMisses()
    {
        _arp = (_, _, _) => Task.FromException<PhysicalAddress?>(new InvalidOperationException("ARP adapter failure"));
        var checkpoints = new Checkpoints();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Scanner().ScanAsync(Network, _results, _progress, checkpoint: checkpoints.Save));
        Assert.Equal("ARP adapter failure", error.Message);
        Assert.Empty(_results.Items);
        Assert.DoesNotContain(checkpoints.Items.Items, item => item.State == ScanCheckpointState.Complete);
    }

    [Fact]
    public async Task CancellationDuringBackgroundArpDrainsAllProbesWithoutStartingQueuedAddresses()
    {
        var network = Network with { PrefixLength = 26 };
        var started = new Recorder<IPAddress>();
        var completed = new Recorder<IPAddress>();
        var release = new TaskCompletionSource<PhysicalAddress?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var lastReply = new TaskCompletionSource<PhysicalAddress?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var lastAddress = IPAddress.Parse("192.0.2.1");
        var inFlight = 0;
        _arp = async (address, selectedNetwork, _) =>
        {
            Assert.Equal(network, selectedNetwork);
            Interlocked.Increment(ref inFlight);
            started.Report(address);
            try
            {
                // A blocking native call cannot finish cancellation before Windows returns.
                return await (address.Equals(lastAddress) ? lastReply.Task : release.Task);
            }
            finally
            {
                Interlocked.Decrement(ref inFlight);
                completed.Report(address);
            }
        };
        using var cancellation = new CancellationTokenSource();
        var checkpoints = new Checkpoints();
        var scan = Scanner().ScanAsync(network, _results, _progress, cancellation.Token, checkpoints.Save);
        try
        {
            for (var index = 0; index < 32; index++)
                await started.WaitForAsync(_ => true);
            Assert.Equal(32, Volatile.Read(ref inFlight));
            Assert.Contains(lastAddress, started.Items);

            cancellation.Cancel();
            Assert.False(scan.IsCompleted);
            release.SetResult(PhysicalAddress.Parse("001122334455"));
            for (var index = 0; index < 31; index++)
                await completed.WaitForAsync(_ => true);
            Assert.Equal(1, Volatile.Read(ref inFlight));
            Assert.False(scan.IsCompleted);

            lastReply.SetResult(PhysicalAddress.Parse("001122334455"));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scan.WaitAsync(Timeout));
            Assert.Equal(0, Volatile.Read(ref inFlight));
            Assert.Equal(32, started.Items.Count);
            Assert.Equal(62, _icmp.Attempts.Count);
            Assert.Empty(_results.Items);
            Assert.Empty(_enricher.Enriched);
            Assert.Equal(ScanCheckpointState.Pending, Assert.Single(checkpoints.Items.Items).State);
            Assert.All(_progress.Items, item => Assert.True(item.Phase is LanScanPhase.FirstPass or LanScanPhase.Background));
        }
        finally
        {
            cancellation.Cancel();
            release.TrySetResult(null);
            lastReply.TrySetResult(null);
            try { await scan.WaitAsync(Timeout); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        }
    }

    [Theory]
    [InlineData(nameof(ScanTrigger.Manual), 1)]
    [InlineData(nameof(ScanTrigger.Scheduled), 1)]
    [InlineData(nameof(ScanTrigger.Manual), 256)]
    [InlineData(nameof(ScanTrigger.Scheduled), 256)]
    public async Task BackgroundArpUsesThirtyTwoWorkersAndRefillsSlotsIndependentlyOfPingConcurrency(
        string triggerName, int maximumConcurrency)
    {
        var network = Network with { PrefixLength = 26 };
        var started = new Recorder<IPAddress>();
        var release = new TaskCompletionSource<PhysicalAddress?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstReply = new TaskCompletionSource<PhysicalAddress?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstAddress = IPAddress.Parse("192.0.2.2");
        var mac = PhysicalAddress.Parse("001122334499");
        var inFlight = 0;
        var peak = 0;
        _icmp.Respond = (address, _) => address == "192.0.2.1" ? ScriptedIcmp.Reply() : ScriptedIcmp.Miss();
        _arp = async (address, selectedNetwork, _) =>
        {
            Assert.Equal(network, selectedNetwork);
            var current = Interlocked.Increment(ref inFlight);
            int previous;
            while (current > (previous = Volatile.Read(ref peak))
                && Interlocked.CompareExchange(ref peak, current, previous) != previous) { }
            started.Report(address);
            try
            {
                return await (address.Equals(firstAddress) ? firstReply.Task : release.Task);
            }
            finally
            {
                Interlocked.Decrement(ref inFlight);
            }
        };
        var steps = new ScannerSteps(Scanner(maximumConcurrency: maximumConcurrency));
        var execution = new ScanExecution(new NetworkActivityCoordinator(), steps);
        using var cancellation = new CancellationTokenSource();
        var run = execution.RunAsync(new ScanRequest(Enum.Parse<ScanTrigger>(triggerName), network), cancellation.Token);
        try
        {
            for (var index = 0; index < 32; index++)
                await started.WaitForAsync(_ => true);
            Assert.Equal(32, Volatile.Read(ref inFlight));
            Assert.Equal(62, _icmp.Attempts.Count);
            Assert.InRange(_icmp.PeakConcurrency, 1, maximumConcurrency);
            Assert.Single(steps.Handoffs.Items);
            Assert.Empty(steps.Saves);

            firstReply.SetResult(mac);
            Assert.NotEqual(firstAddress, await started.WaitForAsync(_ => true));
            Assert.Equal(33, started.Items.Count);
            Assert.Equal(32, Volatile.Read(ref inFlight));

            release.SetResult(mac);
            Assert.Equal(ScanRunStatus.Completed, (await run.WaitAsync(Timeout)).Status);
            Assert.Equal(32, peak);
            Assert.Equal(Enumerable.Range(2, 61).Select(host => $"192.0.2.{host}").Order(),
                started.Items.Select(address => address.ToString()).Order());
            Assert.All(_icmp.Attempts, attempt => Assert.Equal(1, attempt.Attempt));
            var saved = Assert.Single(steps.Saves);
            Assert.Equal(62, saved.Count);
            Assert.All(saved.Where(result => result.AddressText != "192.0.2.1"), result =>
            {
                Assert.Equal(mac, result.MacAddress);
                Assert.Null(result.RoundtripTimeMilliseconds);
            });
            Assert.Equal([LanScanPhase.FirstPass, LanScanPhase.Background],
                steps.Progress.Items.Select(item => item.Phase).Distinct());
        }
        finally
        {
            cancellation.Cancel();
            firstReply.TrySetResult(null);
            release.TrySetResult(null);
            await run.WaitAsync(Timeout);
        }
    }

    [Fact]
    public async Task QuickPhaseRejectsOtherRequestsButTheSlowPhaseYieldsToANewScan()
    {
        _icmp.Respond = (address, _) => address == "192.0.2.1" ? ScriptedIcmp.Reply() : ScriptedIcmp.Miss();
        var coordinator = new NetworkActivityCoordinator();
        var steps = new ScannerSteps(Scanner()) { Known = Known(2) };
        var execution = new ScanExecution(coordinator, steps);
        var first = execution.RunAsync(new ScanRequest(ScanTrigger.Manual, Network));

        await steps.Progress.WaitForAsync(item => item.Phase == LanScanPhase.QuickConfirm);
        Assert.False(coordinator.IsPreemptible);
        Assert.Equal(ScanRunStatus.Busy, (await execution.RunAsync(new ScanRequest(ScanTrigger.Scheduled, Network))).Status);

        await AdvancePastQuickRetryPauseAsync();
        await steps.Handoffs.WaitForAsync(_ => true);
        Assert.True(coordinator.IsPreemptible);
        var second = execution.RunAsync(new ScanRequest(ScanTrigger.Scheduled, Network));

        var stopped = await first.WaitAsync(Timeout);
        Assert.Equal(ScanRunStatus.Cancelled, stopped.Status);
        Assert.True(stopped.QuickPhaseCompleted);
        var (_, stoppedMeasurements) = Assert.Single(steps.Measurements);
        Assert.False(stoppedMeasurements.Completed);
        Assert.Equal(["192.0.2.2"], stoppedMeasurements.MissedKnownAddresses.Select(address => address.ToString()));

        var completed = await RunToEndAsync(second);
        Assert.Equal(ScanRunStatus.Completed, completed.Status);
        Assert.True(completed.QuickPhaseCompleted);
        Assert.Equal(2, steps.Measurements.Count);
        Assert.Single(steps.Saves);
        Assert.Equal([ScanRunStatus.Cancelled, ScanRunStatus.Completed], steps.Ended.Select(outcome => outcome.Status));
    }

    [Fact]
    public async Task WindowCloseStopsTheSlowPhaseAndRefusesTheScanWaitingForItsLease()
    {
        _icmp.Respond = (address, _) => address == "192.0.2.1" ? ScriptedIcmp.Reply() : ScriptedIcmp.Miss();
        var coordinator = new NetworkActivityCoordinator();
        var steps = new ScannerSteps(Scanner()) { Known = Known(2) };
        var execution = new ScanExecution(coordinator, steps);
        var first = execution.RunAsync(new ScanRequest(ScanTrigger.Manual, Network));
        await steps.Progress.WaitForAsync(item => item.Phase == LanScanPhase.QuickConfirm);
        await AdvancePastQuickRetryPauseAsync();
        await steps.Handoffs.WaitForAsync(_ => true);

        var waiting = execution.RunAsync(new ScanRequest(ScanTrigger.Manual, Network));
        await execution.StopAsync().WaitAsync(Timeout);

        Assert.Equal(ScanRunStatus.Cancelled, (await first.WaitAsync(Timeout)).Status);
        Assert.Equal(ScanRunStatus.Cancelled, (await waiting.WaitAsync(Timeout)).Status);
        Assert.Single(steps.Ended);
        Assert.Single(steps.Measurements);
        Assert.Null(coordinator.ActiveKind);
        Assert.Equal(ScanRunStatus.Cancelled,
            (await execution.RunAsync(new ScanRequest(ScanTrigger.Scheduled, Network))).Status);
    }

    private sealed class ScriptedIcmp
    {
        private readonly ConcurrentDictionary<string, int> _counts = new();
        private int _inFlight;
        private int _peakConcurrency;

        public ConcurrentQueue<(string Address, int Attempt, int Timeout)> Attempts { get; } = new();

        public Func<string, int, Task<IcmpEchoReply>> Respond { get; set; } = (_, _) => Miss();

        public int PeakConcurrency => Volatile.Read(ref _peakConcurrency);

        public static Task<IcmpEchoReply> Reply() => Task.FromResult(new IcmpEchoReply(IPStatus.Success, 3, 64));

        public static Task<IcmpEchoReply> Miss(IPStatus status = IPStatus.TimedOut) =>
            Task.FromResult(new IcmpEchoReply(status, 0, null));

        public static Task<IcmpEchoReply> PingFailure() =>
            Task.FromException<IcmpEchoReply>(new PingException("transient ping failure"));

        public int AttemptsFor(string address) => _counts.GetValueOrDefault(address);

        public async Task<IcmpEchoReply> SendAsync(IPAddress address, int timeoutMilliseconds)
        {
            var text = address.ToString();
            var attempt = _counts.AddOrUpdate(text, 1, (_, count) => count + 1);
            Attempts.Enqueue((text, attempt, timeoutMilliseconds));
            var inFlight = Interlocked.Increment(ref _inFlight);
            int peak;
            while (inFlight > (peak = Volatile.Read(ref _peakConcurrency))
                && Interlocked.CompareExchange(ref _peakConcurrency, inFlight, peak) != peak)
            {
            }

            try
            {
                return await Respond(text, attempt);
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }
    }

    private sealed class RecordingEnricher : IScanResultEnricher
    {
        public ConcurrentQueue<IPAddress> Enriched { get; } = new();
        public ConcurrentQueue<(string Address, int? Ttl)> Ttls { get; } = new();

        public Task<ScanEnrichment> EnrichAsync(
            IPAddress address, Task<ScanDiscovery> discoveryTask, CancellationToken cancellationToken, int? responseTtl = null)
        {
            Enriched.Enqueue(address);
            Ttls.Enqueue((address.ToString(), responseTtl));
            var host = address.GetAddressBytes()[3];
            return Task.FromResult(new ScanEnrichment(
                $"device-{host}", PhysicalAddress.Parse($"0011223344{host:X2}"), "Example", []));
        }
    }

    // The scanner reports the quick-confirm phase before it arms the retry pause; advancing earlier would never fire it.
    private async Task AdvancePastQuickRetryPauseAsync()
    {
        await _time.Timers.WaitForAsync(due => due == LanScannerService.QuickRetryPause);
        _time.Advance(LanScannerService.QuickRetryPause);
    }

    private sealed class ObservedTime(DateTimeOffset start) : FakeTimeProvider(start)
    {
        public Recorder<TimeSpan> Timers { get; } = new();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            Timers.Report(dueTime);
            return timer;
        }
    }

    private sealed class Recorder<T> : IProgress<T>
    {
        private readonly Channel<T> _channel = Channel.CreateUnbounded<T>();

        public ConcurrentQueue<T> Items { get; } = new();

        public void Report(T value)
        {
            Items.Enqueue(value);
            _channel.Writer.TryWrite(value);
        }

        public async Task<T> WaitForAsync(Func<T, bool> predicate)
        {
            using var timeout = new CancellationTokenSource(Timeout);
            while (true)
            {
                var value = await _channel.Reader.ReadAsync(timeout.Token);
                if (predicate(value)) return value;
            }
        }
    }


    // Runs the real scanner and result buffer through the shared execution path, as MainWindow does.
    private sealed class ScannerSteps(LanScannerService scanner) : IScanExecutionSteps
    {
        private readonly ConcurrentQueue<IReadOnlyList<ScanResult>> _saves = new();
        private readonly ConcurrentQueue<ScanRunOutcome> _ended = new();
        private readonly ConcurrentQueue<(Guid ScanId, ScanMeasurements Measurements)> _measurements = new();

        public IReadOnlySet<IPAddress>? Known { get; init; }

        public Recorder<LanScanProgress> Progress { get; } = new();

        public Recorder<ScanRequest> Handoffs { get; } = new();

        public CancellationTokenSource? Cancellation { get; private set; }

        public IReadOnlyList<IReadOnlyList<ScanResult>> Saves => _saves.ToArray();

        public IReadOnlyList<ScanRunOutcome> Ended => _ended.ToArray();

        public IReadOnlyList<(Guid ScanId, ScanMeasurements Measurements)> Measurements => _measurements.ToArray();

        public void BeginScan(ScanRequest request, CancellationTokenSource cancellation) => Cancellation = cancellation;

        public string? CaptureNetworkIdentity(LanNetwork network) => "network-a";

        public async Task<IReadOnlyList<ScanResult>> ScanAsync(ScanRequest request, CancellationToken cancellationToken)
        {
            var buffer = new ScanResultBuffer();
            await scanner.ScanAsync(request.Network, buffer, Progress, cancellationToken, knownAddresses: Known);
            return buffer.Results;
        }

        public async Task<IReadOnlyList<ScanResult>> ScanAsync(ScanRequest request, ScanCallbacks callbacks,
            CancellationToken cancellationToken)
        {
            var buffer = new ScanResultBuffer();
            await scanner.ScanAsync(request.Network, buffer, Progress, cancellationToken, callbacks.Checkpoint, Known,
                callbacks.QuickPhaseCompleted, callbacks.Measurements);
            return buffer.Results;
        }

        public void QuickPhaseCompleted(ScanRequest request) => Handoffs.Report(request);

        public Task SaveMeasurementsAsync(ScanRequest request, Guid scanId, ScanMeasurements measurements)
        {
            _measurements.Enqueue((scanId, measurements));
            return Task.CompletedTask;
        }

        public Task<ScanSaveResult> SaveAsync(
            ScanRequest request, IReadOnlyList<ScanResult> results, string? networkId, bool networkChanged, TimeSpan duration)
        {
            _saves.Enqueue(results);
            return Task.FromResult(new ScanSaveResult([]));
        }

        public void EndScan(ScanRequest request, ScanRunOutcome outcome) => _ended.Enqueue(outcome);
    }
}
