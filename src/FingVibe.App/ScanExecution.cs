using System.Diagnostics;
using FingVibe.Core.Models;

namespace FingVibe.App;

internal enum ScanTrigger
{
    Manual,
    Scheduled
}

internal sealed record ScanRequest(ScanTrigger Trigger, LanNetwork Network);

internal enum ScanRunStatus
{
    Completed,
    SaveFailed,
    Cancelled,
    Failed,
    Busy,
    Unavailable
}

internal sealed record ScanRunOutcome(ScanRunStatus Status)
{
    public string? Message { get; init; }

    public NetworkActivityKind? BlockingActivity { get; init; }

    public IReadOnlyList<DeviceDiscovery> Discoveries { get; init; } = [];

    // The quick phase finished; a later stop only interrupted background confirmation.
    public bool QuickPhaseCompleted { get; init; }
}

internal sealed record ScanSaveResult(IReadOnlyList<DeviceDiscovery> Discoveries, string? Error = null)
{
    public bool CheckpointCommitted { get; init; }
}

// Scanner hooks supplied by ScanExecution: durable checkpoints, the quick-to-slow handoff and measurements.
internal sealed record ScanCallbacks(
    Func<IReadOnlyList<ScanResult>, ScanCheckpointState, Task> Checkpoint,
    Func<Task> QuickPhaseCompleted,
    ScanMeasurementRecorder Measurements);

internal interface IScanExecutionSteps
{
    void BeginScan(ScanRequest request, CancellationTokenSource cancellation);

    string? CaptureNetworkIdentity(LanNetwork network);

    Task<IReadOnlyList<ScanResult>> ScanAsync(ScanRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<ScanResult>> ScanAsync(ScanRequest request,
        Func<IReadOnlyList<ScanResult>, ScanCheckpointState, Task> checkpoint,
        CancellationToken cancellationToken) => ScanAsync(request, cancellationToken);

    Task<IReadOnlyList<ScanResult>> ScanAsync(ScanRequest request, ScanCallbacks callbacks,
        CancellationToken cancellationToken) => ScanAsync(request, callbacks.Checkpoint, cancellationToken);

    // Scan LAN becomes available again; the slow phase continues under a preemptible lease.
    void QuickPhaseCompleted(ScanRequest request) { }

    // Persists measurements for this logical scan, including stopped scans; reports its own storage errors.
    Task SaveMeasurementsAsync(ScanRequest request, Guid scanId, ScanMeasurements measurements) => Task.CompletedTask;

    Task<ScanSaveResult> SaveCheckpointAsync(ScanRequest request, ScanSnapshot snapshot) =>
        snapshot.State == ScanCheckpointState.Complete
            ? SaveAsync(request, snapshot.Results, snapshot.NetworkId, false, snapshot.Duration ?? TimeSpan.Zero)
            : Task.FromResult(new ScanSaveResult([]));

    Task<ScanSaveResult> SaveAsync(
        ScanRequest request,
        IReadOnlyList<ScanResult> results,
        string? networkId,
        bool networkChanged,
        TimeSpan duration);

    void EndScan(ScanRequest request, ScanRunOutcome outcome);
}

// The single LAN scan path for manual and scheduled requests. It holds the shared network-activity lease for the whole
// scan, so conflicting measurements never overlap. During the quick phase busy requests are rejected, not queued; once
// the quick phase completes, the slow phase yields its lease to any foreground request, including another scan.
internal sealed class ScanExecution(NetworkActivityCoordinator coordinator, IScanExecutionSteps steps)
{
    // Guards the stop flag and the running scan's registration, so close cannot slip between a run's stop check and
    // its registration, and never cancels a source the finished run has already disposed.
    private readonly object _sync = new();
    private CancellationTokenSource? _runningCancellation;
    private TaskCompletionSource? _stopped;
    private volatile bool _stopping;

    // Window close: stops the running scan and refuses later runs, including one already waiting for the lease of a
    // slow phase it preempted, so no scan starts after close has passed this point.
    public Task StopAsync()
    {
        lock (_sync)
        {
            _stopping = true;
            var stopped = _stopped?.Task ?? Task.CompletedTask;
            _runningCancellation?.Cancel();
            return stopped;
        }
    }

    private (CancellationTokenSource Cancellation, TaskCompletionSource Stopped)? TryRegisterRun(
        CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            if (_stopping) return null;
            _runningCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return (_runningCancellation, _stopped);
        }
    }

    public async Task<ScanRunOutcome> RunAsync(ScanRequest request, CancellationToken cancellationToken = default)
    {
        if (_stopping) return new ScanRunOutcome(ScanRunStatus.Cancelled);
        IDisposable? lease;
        try
        {
            lease = await coordinator.AcquireAsync(NetworkActivityKind.LanScan, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new ScanRunOutcome(ScanRunStatus.Cancelled);
        }

        if (lease is null)
        {
            return new ScanRunOutcome(ScanRunStatus.Busy) { BlockingActivity = coordinator.ActiveKind };
        }

        if (TryRegisterRun(cancellationToken) is not var (cancellation, stoppedSignal))
        {
            lease.Dispose();
            return new ScanRunOutcome(ScanRunStatus.Cancelled);
        }

        // The lease is released before the cancellation source is disposed, so a foreground request preempting this
        // scan never cancels a disposed source.
        using (cancellation)
        using (lease)
        {
            var outcome = new ScanRunOutcome(ScanRunStatus.Failed) { Message = "The scan stopped unexpectedly." };
            ScanSnapshot? committed = null;
            IReadOnlyList<DeviceDiscovery> discoveries = [];
            var scanId = Guid.NewGuid();
            var measurements = new ScanMeasurementRecorder();
            var quickPhaseCompleted = false;
            try
            {
                steps.BeginScan(request, cancellation);
                var stopwatch = Stopwatch.StartNew();
                var networkId = steps.CaptureNetworkIdentity(request.Network);
                var checkpointScheduler = SynchronizationContext.Current is null
                    ? TaskScheduler.Default : TaskScheduler.FromCurrentSynchronizationContext();
                var results = await steps.ScanAsync(request,
                    new ScanCallbacks(CheckpointAsync, QuickPhaseCompletedAsync, measurements), cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();

                if (committed?.State == ScanCheckpointState.Complete)
                {
                    outcome = new ScanRunOutcome(ScanRunStatus.Completed) { Discoveries = discoveries };
                }
                else
                {
                    // Observations stay scoped only when one network identity spans the whole scan.
                    var networkChanged = steps.CaptureNetworkIdentity(request.Network) != networkId;
                    if (networkChanged)
                    {
                        networkId = null;
                    }

                    stopwatch.Stop();
                    var saved = await steps.SaveAsync(request, results, networkId, networkChanged, stopwatch.Elapsed);
                    outcome = saved.Error is null
                        ? new ScanRunOutcome(ScanRunStatus.Completed) { Discoveries = saved.Discoveries }
                        : new ScanRunOutcome(ScanRunStatus.SaveFailed) { Message = saved.Error };
                }

                Task CheckpointAsync(IReadOnlyList<ScanResult> observations, ScanCheckpointState state) =>
                    Task.Factory.StartNew(() => CommitAsync(observations, state), CancellationToken.None,
                        TaskCreationOptions.DenyChildAttach, checkpointScheduler).Unwrap();

                async Task CommitAsync(IReadOnlyList<ScanResult> observations, ScanCheckpointState state)
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    if (steps.CaptureNetworkIdentity(request.Network) != networkId)
                        throw new InvalidOperationException("The network changed during this scan. Retained checkpoints are incomplete.");
                    var snapshot = new ScanSnapshot(request.Network.Cidr, DateTimeOffset.UtcNow, observations, stopwatch.Elapsed)
                    {
                        ScanId = scanId, State = state, NetworkId = networkId
                    };
                    // Persistence is deliberately not cancelled: close/cancellation awaits this atomic checkpoint.
                    var savedCheckpoint = await steps.SaveCheckpointAsync(request, snapshot);
                    if (savedCheckpoint.CheckpointCommitted) committed = snapshot;
                    if (savedCheckpoint.Error is not null) throw new IOException(savedCheckpoint.Error);
                    committed = snapshot;
                    discoveries = savedCheckpoint.Discoveries;
                }

                Task QuickPhaseCompletedAsync() => Task.Factory.StartNew(() =>
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    coordinator.AllowLanScanPreemption(lease, cancellation);
                    quickPhaseCompleted = true;
                    steps.QuickPhaseCompleted(request);
                }, CancellationToken.None, TaskCreationOptions.DenyChildAttach, checkpointScheduler);
            }
            catch (OperationCanceledException)
            {
                outcome = committed?.State == ScanCheckpointState.Complete
                    ? new ScanRunOutcome(ScanRunStatus.Completed) { Discoveries = discoveries }
                    : new ScanRunOutcome(ScanRunStatus.Cancelled);
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException
                or UnauthorizedAccessException or InvalidDataException)
            {
                outcome = new ScanRunOutcome(ScanRunStatus.Failed) { Message = exception.Message };
            }
            finally
            {
                if (committed is { State: ScanCheckpointState.Pending })
                {
                    try
                    {
                        var saved = await steps.SaveCheckpointAsync(request,
                            committed with { State = ScanCheckpointState.Incomplete });
                        if (saved.Error is not null)
                            outcome = new ScanRunOutcome(ScanRunStatus.SaveFailed) { Message = saved.Error };
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                        or InvalidDataException or InvalidOperationException)
                    {
                        outcome = new ScanRunOutcome(ScanRunStatus.SaveFailed) { Message = exception.Message };
                    }
                }
                outcome = outcome with { QuickPhaseCompleted = quickPhaseCompleted };
                try
                {
                    // Measurements describe stopped scans too; the step reports its own storage errors.
                    try
                    {
                        if (measurements.HasStarted)
                            await steps.SaveMeasurementsAsync(request, scanId, measurements.Snapshot());
                    }
                    finally { steps.EndScan(request, outcome); }
                }
                finally
                {
                    lock (_sync)
                    {
                        _runningCancellation = null;
                        _stopped = null;
                    }
                    stoppedSignal.TrySetResult();
                }
            }

            return outcome;
        }
    }
}
