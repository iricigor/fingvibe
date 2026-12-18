using FingVibe.Core.Models;

namespace FingVibe.App;

public sealed partial class NetworkHealthPage
{
    private bool HasPendingRetries => !IsUiReview && !_retryStopped
        && _report is { Cancelled: false } report
        && report.Observations.Any(item => item.State is DiagnosticState.Unanswered or DiagnosticState.Error);

    private async void RetryTimer_Tick(object? sender, object e)
    {
        if (!_open || !IsLoaded || !HasPendingRetries || HasActiveTest
            || _report is not { Cancelled: false } report)
            return;
        if (ActivityCoordinator is null
            || !ActivityCoordinator.TryAcquire(NetworkActivityKind.NetworkTroubleshooting, out var lease))
        {
            ProgressText.Text = "Automatic retry waiting for other network activity to finish.";
            return;
        }
        var request = _runSurface.Start(_network?.DisplayLabel ?? "No active LAN");
        if (request is null)
        {
            lease?.Dispose();
            return;
        }
        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(request.CancellationToken);
        SetRunning(true);
        _runTask = RetryAsync(report, lease, _cancellation, request);
        await _runTask;
    }

    private async Task RetryAsync(NetworkDiagnosticReport report, IDisposable? lease,
        CancellationTokenSource cancellation, AsyncSurfaceSession.Request request)
    {
        var failed = false;
        _retryTimer.Stop();
        using (lease)
        {
            try
            {
                var current = ReadCurrentNetworkContext();
                if (!DiagnosticContextState.Matches(_network, _networkId, current.Network, current.Profile))
                {
                    RefreshNetworks(current.Network);
                    ProgressText.Text = "Network context changed. Automatic retries stopped; run diagnostics again.";
                    return;
                }
                ProgressText.Text = "Retrying unanswered checks...";
                var refreshed = await _service.RetryFailedAsync(report, cancellation.Token);
                if (!_runSurface.IsCurrent(request) || cancellation.IsCancellationRequested) return;
                _report = refreshed;
                foreach (var observation in refreshed.Observations)
                    _observations[observation.Checkpoint] = observation;
                var retry = refreshed.Observations.Any(item => item.State is DiagnosticState.Unanswered or DiagnosticState.Error)
                    ? " Unanswered checks retry in 8 seconds." : "";
                ProgressText.Text = $"Checkpoints refreshed {DateTimeOffset.Now:g}.{retry} Traceroute is from the manual run.";
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }
            catch (Exception exception) when (exception is InvalidOperationException
                or System.Net.NetworkInformation.NetworkInformationException
                or System.Runtime.InteropServices.COMException or InvalidCastException or ArgumentException)
            {
                failed = true;
                ProgressText.Text = $"Automatic retry failed: {exception.Message}";
            }
            finally
            {
                _cancellation = null;
                cancellation.Dispose();
                SetRunning(false);
                _runSurface.Complete(request, failed ? AsyncSurfaceState.Error : AsyncSurfaceState.Ready, Render);
                if (_open && !_retryStopped) _retryTimer.Start();
            }
        }
    }
}
