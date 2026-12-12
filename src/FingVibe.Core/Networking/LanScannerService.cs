using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using FingVibe.Core.Models;

namespace FingVibe.Core.Networking;

internal readonly record struct IcmpEchoReply(IPStatus Status, long RoundtripTimeMilliseconds, int? Ttl);

public sealed class LanScannerService
{
    internal const int DefaultTimeoutMilliseconds = 700;
    // In #166, 64 concurrent pings lost fewer replies on a home /24 than 256.
    internal const int DefaultMaximumConcurrency = 64;
    internal const int DetailConcurrency = 32;
    internal static readonly TimeSpan QuickRetryPause = TimeSpan.FromSeconds(1);
    // Offsets from the start of the slow phase for retries of previously seen devices that may be asleep.
    internal static readonly IReadOnlyList<TimeSpan> SleepRetryOffsets =
        [TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(45), TimeSpan.FromMinutes(2)];

    private readonly int _timeoutMilliseconds;
    private readonly int _maximumConcurrency;
    private readonly IScanResultEnricher _resultEnricher;
    private readonly Func<IPAddress, CancellationToken, Task<ScanDiscovery>> _discover;
    private readonly Func<IPAddress, int, Task<IcmpEchoReply>> _sendEcho;
    private readonly TimeProvider _timeProvider;
    private readonly Func<IPAddress, LanNetwork, CancellationToken, Task<PhysicalAddress?>> _arp;
    private readonly Func<IPAddress, int, CancellationToken, Task<bool>>? _connect;

    public LanScannerService(
        int timeoutMilliseconds = DefaultTimeoutMilliseconds,
        int maximumConcurrency = DefaultMaximumConcurrency,
        DeviceNameResolver? nameResolver = null,
        SsdpDiscoveryService? ssdpDiscovery = null,
        PortScannerService? portScanner = null,
        MacAddressResolver? macAddressResolver = null,
        IeeeVendorRegistry? vendorRegistry = null,
        IScanResultEnricher? resultEnricher = null,
        MdnsDeviceDiscoveryService? mdnsDiscovery = null)
        : this(
            timeoutMilliseconds,
            maximumConcurrency,
            resultEnricher ?? new ScanResultEnricher(nameResolver, portScanner, macAddressResolver, vendorRegistry),
            CreateDiscovery(ssdpDiscovery ?? new SsdpDiscoveryService(), mdnsDiscovery ?? new MdnsDeviceDiscoveryService()),
            SendPingAsync,
            TimeProvider.System,
            FreshArpProbe.ResolveAsync)
    {
    }

    internal LanScannerService(
        int timeoutMilliseconds,
        int maximumConcurrency,
        IScanResultEnricher resultEnricher,
        Func<IPAddress, CancellationToken, Task<ScanDiscovery>> discover,
        Func<IPAddress, int, Task<IcmpEchoReply>> sendEcho,
        TimeProvider timeProvider,
        Func<IPAddress, LanNetwork, CancellationToken, Task<PhysicalAddress?>>? arp = null,
        Func<IPAddress, int, CancellationToken, Task<bool>>? connect = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeoutMilliseconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumConcurrency);
        _timeoutMilliseconds = timeoutMilliseconds;
        _maximumConcurrency = maximumConcurrency;
        _resultEnricher = resultEnricher;
        _discover = discover;
        _sendEcho = sendEcho;
        _timeProvider = timeProvider;
        _arp = arp ?? ((_, _, _) => Task.FromResult<PhysicalAddress?>(null));
        _connect = connect;
    }

    // Quick phase: one ping of every address, service-discovery responders, then fresh ARP plus one short ping retry
    // for previously seen addresses only. It checkpoints presence without slow details and calls quickPhaseCompleted.
    // Slow phase: device details, one fresh ARP per never-seen miss and spaced retries for sleeping known devices.
    // Unreachable results and the Complete checkpoint are produced only when the slow phase finishes.
    public async Task<ScanSummary> ScanAsync(
        LanNetwork network,
        IProgress<ScanResult> resultProgress,
        IProgress<LanScanProgress>? scanProgress = null,
        CancellationToken cancellationToken = default,
        Func<IReadOnlyList<ScanResult>, ScanCheckpointState, Task>? checkpoint = null,
        IReadOnlySet<IPAddress>? knownAddresses = null,
        Func<Task>? quickPhaseCompleted = null,
        ScanMeasurementRecorder? measurements = null)
    {
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(resultProgress);
        cancellationToken.ThrowIfCancellationRequested();

        var total = SubnetCalculator.GetUsableHostCount(network.PrefixLength);
        var addresses = SubnetCalculator.EnumerateUsableHosts(network.NetworkAddress, network.PrefixLength).ToArray();
        var known = addresses.Select(address => knownAddresses?.Contains(address) == true).ToArray();
        var confirmed = new ScanResult?[addresses.Length];
        var ttls = new int?[addresses.Length];
        var arpMacs = new PhysicalAddress?[addresses.Length];
        var icmpAttempts = new int[addresses.Length];
        var arpAttempts = new int[addresses.Length];
        var alive = 0;
        var completed = false;
        var started = _timeProvider.GetTimestamp();
        measurements?.Start(new ScanMeasurementSettings(_maximumConcurrency, _timeoutMilliseconds,
            FreshArpProbe.MaximumConcurrency, QuickRetryPause, SleepRetryOffsets), total, known.Count(item => item));
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cancellationToken = lifetime.Token;
        var discoveryTask = _discover(network.LocalAddress, cancellationToken);
        using var enrichmentSlots = new SemaphoreSlim(DetailConcurrency, DetailConcurrency);
        using var checkpointGate = new SemaphoreSlim(1, 1);
        var verifier = new AdvertisedEndpointVerifier(_connect);

        try
        {
            // Quick phase.
            var tally = new StepTally(ScanStep.QuickPing, Elapsed());
            var pinged = 0;
            await ForEachAsync(Enumerable.Range(0, addresses.Length).ToArray(), _maximumConcurrency, cancellationToken,
                async (index, token) =>
                {
                    await PingAsync(index, ScanStage.Quick, detailed: false, tally, token).ConfigureAwait(false);
                    scanProgress?.Report(new LanScanProgress(LanScanPhase.FirstPass, Interlocked.Increment(ref pinged), total));
                }).ConfigureAwait(false);
            Record(tally, addresses.Length);

            // A fresh, validated mDNS/SSDP reply from the address itself is presence evidence even without ICMP or
            // ARP. Only scanned subnet addresses are admitted, once each, with no measured latency.
            var discovery = await discoveryTask.ConfigureAwait(false);
            tally = new StepTally(ScanStep.ServiceDiscovery, Elapsed());
            var advertised = Remaining().Where(index => IsServiceDiscoveryResponder(discovery, addresses[index])).ToArray();
            await ForEachAsync(advertised, DetailConcurrency, cancellationToken, async (index, token) =>
            {
                var result = await PresenceAsync(index, TimeSpan.Zero, null, null, token).ConfigureAwait(false);
                Confirm(index, result, DetectionMethod.ServiceDiscovery, 1, ScanStage.Quick, tally);
            }).ConfigureAwait(false);
            Record(tally, advertised.Length);

            var knownMisses = Remaining().Where(index => known[index]).ToArray();
            if (knownMisses.Length > 0)
            {
                tally = new StepTally(ScanStep.QuickConfirm, Elapsed());
                var confirmedCount = 0;
                scanProgress?.Report(new LanScanProgress(LanScanPhase.QuickConfirm, 0, knownMisses.Length));
                await AllAsync(cancellationToken,
                    token => ForEachAsync(knownMisses, FreshArpProbe.MaximumConcurrency, token, async (index, itemToken) =>
                    {
                        await ArpAsync(index, ScanStage.Quick, detailed: false, tally, itemToken).ConfigureAwait(false);
                        scanProgress?.Report(new LanScanProgress(LanScanPhase.QuickConfirm,
                            Interlocked.Increment(ref confirmedCount), knownMisses.Length));
                    }),
                    async token =>
                    {
                        await Task.Delay(QuickRetryPause, _timeProvider, token).ConfigureAwait(false);
                        await ForEachAsync(knownMisses.Where(index => Volatile.Read(ref confirmed[index]) is null).ToArray(),
                            _maximumConcurrency, token,
                            (index, itemToken) => PingAsync(index, ScanStage.Quick, detailed: false, tally, itemToken))
                            .ConfigureAwait(false);
                    }).ConfigureAwait(false);
                Record(tally, knownMisses.Length);
            }

            measurements?.QuickPhaseEnded(Elapsed());
            await CheckpointAsync(ScanCheckpointState.Pending).ConfigureAwait(false);
            if (quickPhaseCompleted is not null) await quickPhaseCompleted().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            // Slow phase.
            var details = Enumerable.Range(0, addresses.Length)
                .Where(index => Volatile.Read(ref confirmed[index]) is { DetailsPending: true }).ToArray();
            var neverSeen = Remaining().Where(index => !known[index]).ToArray();
            var sleeping = Remaining().Where(index => known[index]).ToArray();
            var rounds = sleeping.Length > 0 ? SleepRetryOffsets.Count : 0;
            var slowTotal = details.Length + neverSeen.Length + rounds;
            var slowDone = 0;
            var slowStarted = _timeProvider.GetTimestamp();
            void Tick() => scanProgress?.Report(new LanScanProgress(LanScanPhase.Background,
                Interlocked.Increment(ref slowDone), slowTotal));
            scanProgress?.Report(new LanScanProgress(LanScanPhase.Background, 0, slowTotal));

            await AllAsync(cancellationToken,
                async token =>
                {
                    if (details.Length == 0) return;
                    var step = new StepTally(ScanStep.Details, Elapsed());
                    await ForEachAsync(details, DetailConcurrency, token, async (index, itemToken) =>
                    {
                        var current = Volatile.Read(ref confirmed[index])!;
                        var enriched = await EnrichAsync(addresses[index], network, discoveryTask, enrichmentSlots,
                            itemToken, current.ProbeDuration, current.RoundtripTimeMilliseconds, ttls[index], verifier,
                            arpMacs[index]).ConfigureAwait(false);
                        itemToken.ThrowIfCancellationRequested();
                        Volatile.Write(ref confirmed[index], enriched);
                        resultProgress.Report(enriched);
                        Tick();
                    }).ConfigureAwait(false);
                    Record(step, details.Length);
                    await CheckpointAsync(ScanCheckpointState.Pending).ConfigureAwait(false);
                },
                async token =>
                {
                    if (neverSeen.Length == 0) return;
                    var step = new StepTally(ScanStep.BackgroundArp, Elapsed());
                    await ForEachAsync(neverSeen, FreshArpProbe.MaximumConcurrency, token, async (index, itemToken) =>
                    {
                        await ArpAsync(index, ScanStage.Slow, detailed: true, step, itemToken).ConfigureAwait(false);
                        Tick();
                    }).ConfigureAwait(false);
                    Record(step, neverSeen.Length);
                    await CheckpointAsync(ScanCheckpointState.Pending).ConfigureAwait(false);
                },
                async token =>
                {
                    for (var round = 0; round < rounds; round++)
                    {
                        var pending = sleeping.Where(index => Volatile.Read(ref confirmed[index]) is null).ToArray();
                        if (pending.Length == 0)
                        {
                            for (; round < rounds; round++) Tick();
                            return;
                        }
                        var wait = SleepRetryOffsets[round] - _timeProvider.GetElapsedTime(slowStarted);
                        if (wait > TimeSpan.Zero) await Task.Delay(wait, _timeProvider, token).ConfigureAwait(false);
                        var step = new StepTally(ScanStep.SleepRetry, Elapsed(), round + 1);
                        pending = pending.Where(index => Volatile.Read(ref confirmed[index]) is null).ToArray();
                        await ForEachAsync(pending, FreshArpProbe.MaximumConcurrency, token, (index, itemToken) =>
                            Task.WhenAll(
                                PingAsync(index, ScanStage.Slow, detailed: true, step, itemToken),
                                ArpAsync(index, ScanStage.Slow, detailed: true, step, itemToken))).ConfigureAwait(false);
                        Record(step, pending.Length);
                        Tick();
                        await CheckpointAsync(ScanCheckpointState.Pending).ConfigureAwait(false);
                    }
                }).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            foreach (var index in Remaining())
                resultProgress.Report(new ScanResult(addresses[index], HostStatus.Unreachable, null, TimeSpan.Zero));
            await CheckpointAsync(ScanCheckpointState.Complete).ConfigureAwait(false);
            completed = true;
            return new ScanSummary(total, alive, total - alive);
        }
        finally
        {
            measurements?.Finish(Elapsed(), completed,
                Remaining().Where(index => known[index]).Select(index => addresses[index]).ToArray());
            lifetime.Cancel();
            try { await discoveryTask.ConfigureAwait(false); }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        }

        TimeSpan Elapsed() => _timeProvider.GetElapsedTime(started);

        int[] Remaining() => Enumerable.Range(0, addresses.Length)
            .Where(index => Volatile.Read(ref confirmed[index]) is null).ToArray();

        void Record(StepTally step, int checkedCount) => measurements?.Step(new ScanStepMeasurement(
            step.Step, step.Round, step.Started, Elapsed(), checkedCount, step.Confirmed));

        bool Confirm(int index, ScanResult result, DetectionMethod method, int attempt, ScanStage stage, StepTally step)
        {
            if (Interlocked.CompareExchange(ref confirmed[index], result, null) is not null) return false;
            Interlocked.Increment(ref alive);
            Interlocked.Increment(ref step.Confirmed);
            measurements?.Detected(new ScanDetection(addresses[index], method, attempt, stage, Elapsed(),
                result.RoundtripTimeMilliseconds));
            resultProgress.Report(result);
            return true;
        }

        async Task CheckpointAsync(ScanCheckpointState state)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (checkpoint is null) return;
            await checkpointGate.WaitAsync().ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await checkpoint(confirmed.OfType<ScanResult>().ToArray(), state)
                    .ConfigureAwait(false);
            }
            finally { checkpointGate.Release(); }
        }

        async Task<ScanResult> PresenceAsync(int index, TimeSpan duration, long? latency, PhysicalAddress? mac,
            CancellationToken token)
        {
            var identity = await _resultEnricher.IdentifyAsync(addresses[index], mac, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return new ScanResult(addresses[index], HostStatus.Alive, latency, duration, null, mac ?? identity.MacAddress,
                identity.VendorName, [],
                DeviceClassifier.ApplyNetworkContext(DeviceClassification.Unknown, addresses[index], network))
            {
                DetailsPending = true
            };
        }

        async Task PingAsync(int index, ScanStage stage, bool detailed, StepTally step, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var attempt = Interlocked.Increment(ref icmpAttempts[index]);
            var stopwatch = Stopwatch.StartNew();
            IcmpEchoReply reply;
            try
            {
                reply = await _sendEcho(addresses[index], _timeoutMilliseconds).ConfigureAwait(false);
            }
            catch (PingException)
            {
                return;
            }
            stopwatch.Stop();
            token.ThrowIfCancellationRequested();
            if (reply.Status != IPStatus.Success || Volatile.Read(ref confirmed[index]) is not null) return;
            var ttl = addresses[index].Equals(network.GatewayAddress) ? null : reply.Ttl;
            ttls[index] = ttl;
            var result = detailed
                ? await EnrichAsync(addresses[index], network, discoveryTask, enrichmentSlots, token, stopwatch.Elapsed,
                    reply.RoundtripTimeMilliseconds, ttl, verifier).ConfigureAwait(false)
                : await PresenceAsync(index, stopwatch.Elapsed, reply.RoundtripTimeMilliseconds, null, token)
                    .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Confirm(index, result, DetectionMethod.Icmp, attempt, stage, step);
        }

        async Task ArpAsync(int index, ScanStage stage, bool detailed, StepTally step, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var attempt = Interlocked.Increment(ref arpAttempts[index]);
            var stopwatch = Stopwatch.StartNew();
            var mac = await _arp(addresses[index], network, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (mac is null) return;
            if (!MacAddressResolver.IsUsableNeighbor(mac.GetAddressBytes(), 5))
                throw new InvalidOperationException($"Fresh ARP returned an invalid MAC for {addresses[index]}.");
            arpMacs[index] = mac;
            if (Volatile.Read(ref confirmed[index]) is not null) return;
            var result = detailed
                ? await EnrichAsync(addresses[index], network, discoveryTask, enrichmentSlots, token, stopwatch.Elapsed,
                    null, null, verifier, mac).ConfigureAwait(false)
                : await PresenceAsync(index, stopwatch.Elapsed, null, mac, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Confirm(index, result, DetectionMethod.Arp, attempt, stage, step);
        }
    }

    private static Task ForEachAsync(int[] indexes, int concurrency, CancellationToken cancellationToken,
        Func<int, CancellationToken, Task> body) =>
        Parallel.ForEachAsync(indexes,
            new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = concurrency },
            async (index, token) => await body(index, token).ConfigureAwait(false));

    // Runs concurrent parts of one phase; the first failure stops the others and is reported instead of their cancellation.
    private static async Task AllAsync(CancellationToken cancellationToken, params Func<CancellationToken, Task>[] parts)
    {
        using var group = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var tasks = parts.Select(async part =>
        {
            try { await part(group.Token).ConfigureAwait(false); }
            catch { group.Cancel(); throw; }
        }).ToArray();
        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch when (!cancellationToken.IsCancellationRequested)
        {
            var failure = tasks.Where(task => task.IsFaulted).SelectMany(task => task.Exception!.InnerExceptions)
                .FirstOrDefault(exception => exception is not OperationCanceledException);
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
            throw;
        }
    }

    private sealed class StepTally(ScanStep step, TimeSpan started, int round = 1)
    {
        public int Confirmed;
        public ScanStep Step { get; } = step;
        public TimeSpan Started { get; } = started;
        public int Round { get; } = round;
    }

    private static Func<IPAddress, CancellationToken, Task<ScanDiscovery>> CreateDiscovery(
        SsdpDiscoveryService ssdpDiscovery,
        MdnsDeviceDiscoveryService mdnsDiscovery) => async (localAddress, cancellationToken) =>
    {
        var ssdp = ssdpDiscovery.DiscoverDevicesAsync(cancellationToken, localAddress);
        var mdns = mdnsDiscovery.DiscoverNetworkAsync(localAddress, cancellationToken);
        await Task.WhenAll(ssdp, mdns).ConfigureAwait(false);
        return new ScanDiscovery(ssdp.Result, mdns.Result);
    };

    private static async Task<IcmpEchoReply> SendPingAsync(IPAddress address, int timeoutMilliseconds)
    {
        using var ping = new Ping();
        var reply = await ping.SendPingAsync(address, timeoutMilliseconds).ConfigureAwait(false);
        return new IcmpEchoReply(reply.Status, reply.RoundtripTime, reply.Options?.Ttl);
    }

    private static bool IsServiceDiscoveryResponder(ScanDiscovery discovery, IPAddress address) =>
        discovery.MdnsDevices.GetValueOrDefault(address) is { RespondedFromAddress: true }
        || discovery.SsdpDevices.GetValueOrDefault(address)?.Any(device => device.ObservedAt is not null) == true;

    private async Task<ScanResult> EnrichAsync(
        IPAddress address, LanNetwork network, Task<ScanDiscovery> discoveryTask,
        SemaphoreSlim enrichmentSlots, CancellationToken cancellationToken, TimeSpan duration,
        long? latency, int? ttl, AdvertisedEndpointVerifier verifier, PhysicalAddress? confirmedMac = null)
    {
        await enrichmentSlots.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var enrichment = await _resultEnricher.EnrichAsync(address, discoveryTask, cancellationToken,
                ttl, confirmedMac).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var (advertisements, openPorts) = enrichment.ServiceAdvertisements.Count == 0
                ? (enrichment.ServiceAdvertisements, enrichment.OpenPorts)
                : await verifier.VerifyAsync(address, enrichment.ServiceAdvertisements, enrichment.OpenPorts,
                    cancellationToken).ConfigureAwait(false);
            return new ScanResult(address, HostStatus.Alive, latency, duration, enrichment.DeviceName,
                confirmedMac ?? enrichment.MacAddress, enrichment.VendorName, openPorts,
                DeviceClassifier.ApplyNetworkContext(enrichment.Classification ?? DeviceClassification.Unknown, address, network))
            {
                ReportedValues = enrichment.ReportedValues,
                ServiceAdvertisements = advertisements
            };
        }
        finally { enrichmentSlots.Release(); }
    }
}
