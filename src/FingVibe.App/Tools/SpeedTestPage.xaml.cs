using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using FingVibe.Core.Storage;

namespace FingVibe.App;

public sealed record SpeedTestHistoryRow(string Date, string Download, string Computer, string Route)
{
    public string DateLabel => $"Date: {Date}";
    public string DownloadLabel => $"Download: {Download}";
    public string ComputerLabel => $"Computer: {Computer}";
    public string RouteLabel => $"Internet route: {Route}";
}

public sealed partial class SpeedTestPage : UserControl
{
    private const string VirtualHostName = "fingvibe-speedtest.local";
    private static readonly Uri EnginePageUri = new($"https://{VirtualHostName}/index.html");
    private static readonly Uri PrivacyPolicyUri = new("https://www.cloudflare.com/privacypolicy/");
    private readonly SpeedTestSessionState _session = new();
    // UI review only: scripted bridge messages replace the WebView2 engine so native checks cover provisional,
    // final, cancelled and failed states through the same parsing and session path without internet traffic.
    private static readonly Queue<string>? UiReviewFixtures =
        Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW") == "1"
        && Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_SPEED_TEST") is { Length: > 0 } fixtures
            ? new Queue<string>(fixtures.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            : null;
    private CoreWebView2? _configuredCore;
    private IDisposable? _activityLease;
    private Task? _cancellationTask;
    private string? _cancellationRunId;
    private bool _enginePageLoaded;
    private string? _gaugePhase;
    private string _measuredRoute = "Windows-selected internet route; LAN selector does not bind this test.";
    private readonly SpeedTestPreferencesStore? _preferences =
        Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW") == "1"
            ? Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_SPEED_PREFERENCES") is { Length: > 0 } path
                ? new(path) : null
            : new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FingVibe", "speed-test-preferences.json"));

    public SpeedTestPage()
    {
        InitializeComponent();
        DownloadScaleText.Text = $"Download: {SpeedRating.ScaleCaption(SpeedDirection.Download)}";
        UploadScaleText.Text = $"Upload: {SpeedRating.ScaleCaption(SpeedDirection.Upload)}";
    }

    public event EventHandler? BackRequested;
    internal event EventHandler<CompletedSpeedTest>? Completed;

    internal NetworkActivityCoordinator? ActivityCoordinator { get; set; }

    public bool HasActiveTest => _session.IsActive || _activityLease is not null;

    public Task StopForNavigationAsync() =>
        CancelActiveTestAsync("Speed test cancelled because you left the page.");

    public Task StopForWindowCloseAsync() =>
        CancelActiveTestAsync("Speed test cancelled because FingVibe is closing.");

    public void FocusStartButton() => StartTestButton.Focus(FocusState.Programmatic);

    internal void ShowSpeedHistory(IReadOnlyList<CompletedSpeedTest> results, string? error)
    {
        SpeedHistoryResults.ItemsSource = results.OrderByDescending(result => result.CompletedAt)
            .Select(result => new SpeedTestHistoryRow(result.CompletedAt.ToLocalTime().ToString("g"),
                OverviewVisualPresentation.DownloadText(result.DownloadBps), result.Computer, result.RouteContext))
            .ToArray();
        SpeedHistoryScroll.Visibility = results.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        SpeedHistoryMessage.Text = error ?? (results.Count == 0 ? "No completed measurements saved." : string.Empty);
        SpeedHistoryMessage.Visibility = error is not null || results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void ResetForNavigation()
    {
        if (!_session.TryReset())
        {
            return;
        }

        ResetResults();
        SetRunning(false);
        StatusText.Text = "Ready to test.";
    }

    private async void StartTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (HasActiveTest)
        {
            return;
        }

        if (!await ConfirmDataUseAsync())
        {
            return;
        }

        if (ActivityCoordinator is null)
        {
            StatusText.Text = "The speed test is unavailable because network activity coordination is not ready.";
            return;
        }

        var lease = await ActivityCoordinator.AcquireAsync(NetworkActivityKind.InternetSpeedTest);
        if (lease is null)
        {
            StatusText.Text = ActivityCoordinator.ActiveKind == NetworkActivityKind.LanScan
                ? "A LAN scan is in progress. Wait for it to finish before starting a speed test."
                : "Another network measurement is in progress. Wait for it to finish before retrying.";
            return;
        }

        _activityLease = lease;
        var runId = Guid.NewGuid().ToString("N");
        if (!_session.TryStart(runId))
        {
            ReleaseActivity();
            StatusText.Text = "A previous speed test is still stopping. Wait a moment, then retry.";
            return;
        }

        ResetResults();
        SetRunning(true);
        _measuredRoute = CaptureInternetRouteContext(out var routeUnavailable);
        RouteContextNotice.Text = _measuredRoute;
        RouteContextNotice.Visibility = routeUnavailable ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = "Preparing the Cloudflare measurement...";

        if (UiReviewFixtures is { } fixtures)
        {
            await RunUiReviewFixtureAsync(runId, fixtures.Count > 0 ? fixtures.Dequeue() : "results");
            return;
        }

        try
        {
            var core = await EnsureEnginePageAsync();
            if (!_session.CanStartEngine
                || !string.Equals(_session.RunId, runId, StringComparison.Ordinal))
            {
                return;
            }

            var available = await core.ExecuteScriptAsync(
                "typeof window.fingvibeSpeedTest === 'object' && typeof window.fingvibeSpeedTest.start === 'function'");
            if (!JsonSerializer.Deserialize<bool>(available))
            {
                throw new InvalidOperationException("The local Cloudflare measurement engine did not initialize.");
            }

            if (!_session.CanStartEngine
                || !string.Equals(_session.RunId, runId, StringComparison.Ordinal))
            {
                return;
            }

            await core.ExecuteScriptAsync(
                $"window.fingvibeSpeedTest.start({JsonSerializer.Serialize(runId)});");
            if (_session.IsActive && string.Equals(_session.RunId, runId, StringComparison.Ordinal))
            {
                StatusText.Text = "Connecting to Cloudflare...";
            }
        }
        catch (Exception exception)
        {
            FailWebViewRun(runId, exception);
        }
    }

    private async void CancelTestButton_Click(object sender, RoutedEventArgs e)
    {
        await CancelActiveTestAsync("Test cancelled. No completed results were recorded.");
    }

    private void BackButton_Click(object sender, RoutedEventArgs e) =>
        BackRequested?.Invoke(this, EventArgs.Empty);

    private async Task<bool> ConfirmDataUseAsync()
    {
        string? preferenceError = null;
        try
        {
            if (_preferences?.LoadSkipDisclosure() == true) return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            preferenceError = $"Speed-test preference could not be loaded: {exception.Message} The disclosure will still be shown.";
            StatusText.Text = preferenceError;
        }
        var content = new StackPanel { Spacing = 8 };
        if (preferenceError is not null) content.Children.Add(new TextBlock { Text = preferenceError, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new TextBlock
        {
            Text = "The test transfers data over the internet and measures this PC's connection to Cloudflare. Depending on your connection, a run may use over 1 GB; FingVibe does not set a data cap. Windows chooses the internet route, not the LAN scanner's selected adapter.",
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(new TextBlock
        {
            Text = "Cloudflare's official engine sends measurement results to Cloudflare. This is not a local-only test.",
            TextWrapping = TextWrapping.Wrap
        });

        var privacyLink = new HyperlinkButton
        {
            Content = "Cloudflare Privacy Policy",
            NavigateUri = PrivacyPolicyUri,
            Padding = new Thickness(0, 4, 0, 4)
        };
        AutomationProperties.SetName(privacyLink, "Cloudflare Privacy Policy (opens in browser)");
        content.Children.Add(privacyLink);

        var dialog = new ContentDialog
        {
            Title = "Before you start",
            Content = content,
            PrimaryButtonText = "Start test",
            SecondaryButtonText = _preferences is null ? string.Empty : "Start test · Don't show again",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Secondary)
            return SaveDisclosurePreference(true);
        return result == ContentDialogResult.Primary;
    }

    private bool SaveDisclosurePreference(bool skip)
    {
        if (_preferences is null)
        {
            StatusText.Text = "Disclosure preferences are not persisted in this UI-review session.";
            return false;
        }
        try
        {
            _preferences.SaveSkipDisclosure(skip);
            StatusText.Text = skip ? "Startup disclosure disabled. Tests still start only when you click Start test."
                : "Startup disclosure restored for future tests.";
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"Speed-test preference could not be saved: {exception.Message} "
                + (skip ? "No test was started. " : "The saved preference was not changed. ")
                + "Check folder permissions and try again.";
            return false;
        }
    }

    private void RestoreDisclosure_Click(object sender, RoutedEventArgs e) => SaveDisclosurePreference(false);
    private async Task<CoreWebView2> EnsureEnginePageAsync()
    {
        await EngineWebView.EnsureCoreWebView2Async();
        var core = EngineWebView.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 did not create a browser session.");

        if (_configuredCore != core)
        {
            var assetsPath = Path.Combine(AppContext.BaseDirectory, "Assets", "SpeedTest");
            if (!Directory.Exists(assetsPath))
            {
                throw new DirectoryNotFoundException("The bundled Cloudflare measurement files are missing.");
            }

            core.SetVirtualHostNameToFolderMapping(
                VirtualHostName,
                assetsPath,
                CoreWebView2HostResourceAccessKind.DenyCors);
            core.Settings.IsWebMessageEnabled = true;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.NavigationStarting += CoreWebView2_NavigationStarting;
            core.NewWindowRequested += CoreWebView2_NewWindowRequested;
            core.WebMessageReceived += CoreWebView2_WebMessageReceived;
            core.ProcessFailed += CoreWebView2_ProcessFailed;
            _configuredCore = core;
        }

        if (_enginePageLoaded)
        {
            return core;
        }

        var navigationCompleted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args) =>
            navigationCompleted.TrySetResult(args.IsSuccess);

        core.NavigationCompleted += OnNavigationCompleted;
        try
        {
            core.Navigate(EnginePageUri.AbsoluteUri);
            var completed = await Task.WhenAny(navigationCompleted.Task, Task.Delay(TimeSpan.FromSeconds(15)));
            if (completed != navigationCompleted.Task)
            {
                throw new TimeoutException("The local Cloudflare measurement page did not load in time.");
            }

            if (!await navigationCompleted.Task)
            {
                throw new InvalidOperationException("The local Cloudflare measurement page could not be loaded.");
            }

            _enginePageLoaded = true;
            return core;
        }
        finally
        {
            core.NavigationCompleted -= OnNavigationCompleted;
        }
    }

    private void CoreWebView2_NavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        if (!IsAllowedNavigation(args.Uri))
        {
            args.Cancel = true;
        }
    }

    private static bool IsAllowedNavigation(string target)
    {
        if (string.Equals(target, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return Uri.TryCreate(target, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.IsDefaultPort
            && string.Equals(uri.Host, VirtualHostName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(uri.AbsolutePath, "/index.html", StringComparison.Ordinal);
    }

    private void CoreWebView2_NewWindowRequested(
        CoreWebView2 sender,
        CoreWebView2NewWindowRequestedEventArgs args) =>
        args.Handled = true;

    private void CoreWebView2_WebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (!IsTrustedMessageSource(args.Source) || _session.RunId is not { } runId)
        {
            return;
        }

        string payload;
        try
        {
            payload = args.TryGetWebMessageAsString();
        }
        catch (InvalidOperationException)
        {
            return;
        }

        HandleBridgePayload(payload, runId);
    }

    private void HandleBridgePayload(string payload, string runId)
    {
        if (!SpeedTestBridgeMessageParser.TryParse(payload, runId, out var message)
            || message is null
            || !_session.Apply(message))
        {
            return;
        }

        if (_session.Status == SpeedTestSessionStatus.Cancelled)
        {
            CompleteCancellation("Test cancelled. No completed results were recorded.");
            return;
        }

        switch (message.Kind)
        {
            case "sample":
                if (message.Phase == _gaugePhase)
                {
                    var gauge = message.Phase == "download" ? DownloadGauge : UploadGauge;
                    gauge.ShowSample(message.Bps!.Value);
                }
                break;
            case "progress":
                if (message.Phase != _gaugePhase)
                {
                    _gaugePhase = message.Phase;
                    DownloadGauge.SetMeasuring(message.Phase == "download");
                    UploadGauge.SetMeasuring(message.Phase == "upload");
                }
                StatusText.Text = message.Phase switch
                {
                    "latency" => "Measuring HTTP latency...",
                    "latencyUnderLoad" => "Measuring latency under load...",
                    "download" => "Measuring download speed...",
                    "upload" => "Measuring upload speed...",
                    _ => "Measuring the internet connection..."
                };
                break;
            case "result":
                ShowResults(message);
                Completed?.Invoke(this, new(DateTimeOffset.UtcNow, message.DownloadBps!.Value,
                    Environment.MachineName, _measuredRoute));
                StatusText.Text = "Test complete.";
                SetRunning(false);
                ReleaseActivity();
                break;
            case "error":
                StatusText.Text = DescribeError(message);
                ResetGauges();
                SetRunning(false);
                ReleaseActivity();
                break;
            case "cancelled":
                CompleteCancellation("Test cancelled. No completed results were recorded.");
                break;
        }
    }
    private static string CaptureInternetRouteContext(out bool unavailable)
    {
        try
        {
            var profile = Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile();
            unavailable = profile is null || string.IsNullOrWhiteSpace(profile.ProfileName);
            return unavailable ? "Route context unavailable: Windows did not supply an internet-profile name. "
                + "Windows still chooses the route; the LAN selector does not bind this test."
                : $"Windows internet profile at start: {profile!.ProfileName}. LAN selector does not bind the test.";
        }
        catch (Exception exception) when (exception is COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            unavailable = true;
            var detail = string.IsNullOrWhiteSpace(exception.Message)
                ? $"{exception.GetType().Name} (0x{exception.HResult:X8})." : exception.Message;
            return $"Route context could not be captured: {detail} Check Windows network settings before another test. "
                + "The measurement can continue, but its route profile is unknown; the LAN selector does not bind it.";
        }
    }

    private async Task RunUiReviewFixtureAsync(string runId, string fixture)
    {
        var messages = new List<object>
        {
            new { kind = "progress", runId, phase = "download" },
            new { kind = "sample", runId, phase = "download", bps = 62_500_000d },
            new { kind = "progress", runId, phase = "upload" },
            new { kind = "sample", runId, phase = "upload", bps = 3_200_000d }
        };
        if (fixture == "results")
        {
            messages.Add(new
            {
                kind = "result", runId, downloadBps = 312_400_000d, uploadBps = 18_600_000d, latencyMs = 14.2d,
                location = "UI review fixture"
            });
        }
        else if (fixture == "failed")
        {
            messages.Add(new { kind = "error", runId, category = "timeout", message = "UI review fixture timeout" });
        }

        // A "provisional" fixture leaves the run active until it is cancelled.
        foreach (var message in messages)
        {
            await Task.Delay(150);
            if (!_session.IsActive || !string.Equals(_session.RunId, runId, StringComparison.Ordinal))
            {
                return;
            }

            HandleBridgePayload(JsonSerializer.Serialize(message), runId);
        }
    }

    private static bool IsTrustedMessageSource(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort
        && string.Equals(uri.Host, VirtualHostName, StringComparison.OrdinalIgnoreCase)
        && string.Equals(uri.AbsolutePath, "/index.html", StringComparison.Ordinal);

    private void CoreWebView2_ProcessFailed(CoreWebView2 sender, CoreWebView2ProcessFailedEventArgs args)
    {
        _enginePageLoaded = false;
        try
        {
            sender.Stop();
            sender.Navigate("about:blank");
        }
        catch (Exception exception) when (exception is COMException or InvalidOperationException)
        {
            Debug.WriteLine(exception);
        }

        if (_session.IsActive && _session.RunId is { } runId)
        {
            FailWebViewRun(runId, new InvalidOperationException("The WebView2 measurement process stopped unexpectedly."));
        }
        else
        {
            StatusText.Text = "WebView2 stopped unexpectedly. Retry the speed test to create a new measurement session.";
        }
    }

    // Final results replace the provisional values on the gauges, whose needles then stay at the final values.
    private void ShowResults(SpeedTestBridgeMessage message)
    {
        _gaugePhase = null;
        DownloadGauge.ShowResult(message.DownloadBps!.Value);
        UploadGauge.ShowResult(message.UploadBps!.Value);
        LatencyResultText.Text = $"{message.LatencyMs!.Value.ToString("0.##", CultureInfo.CurrentCulture)} ms";
        AutomationProperties.SetName(LatencyResultText, $"HTTP latency: {LatencyResultText.Text}");
        LocationResultText.Text = message.Location is null
            ? "Serving location not provided by the Cloudflare engine."
            : $"Serving location: {message.Location}";
        LocationResultText.Visibility = Visibility.Visible;
    }

    private static string DescribeError(SpeedTestBridgeMessage message) => message.Category switch
    {
        "offline" => "This device is offline. Connect to the internet and retry.",
        "rate-limited" => "Cloudflare rate-limited this request. Wait before retrying; FingVibe will not bypass service limits.",
        "rejected" => $"Cloudflare rejected the measurement{FormatHttpStatus(message.HttpStatus)}. Retry later if appropriate.",
        "provider-unavailable" => $"Cloudflare is unavailable{FormatHttpStatus(message.HttpStatus)}. Retry later.",
        "timeout" => "The Cloudflare measurement timed out. Check the connection and retry.",
        "incomplete" => "Cloudflare did not return all required measurements. No successful result was recorded.",
        _ => $"The Cloudflare measurement failed: {message.ErrorMessage}"
    };

    private static string FormatHttpStatus(int? status) => status is null ? string.Empty : $" (HTTP {status})";

    private async Task CancelActiveTestAsync(string finalMessage)
    {
        var runId = _session.RunId;
        if (_cancellationTask is not null
            && string.Equals(_cancellationRunId, runId, StringComparison.Ordinal))
        {
            await _cancellationTask;
            return;
        }

        if (!_session.IsActive || runId is null)
        {
            return;
        }

        _session.RequestCancellation(runId);
        StatusText.Text = "Cancelling the Cloudflare measurement...";
        SetRunning(true, cancelling: true);
        var cancellationTask = CancelActiveTestCoreAsync(runId, finalMessage);
        _cancellationTask = cancellationTask;
        _cancellationRunId = runId;
        try
        {
            await cancellationTask;
        }
        finally
        {
            if (ReferenceEquals(_cancellationTask, cancellationTask))
            {
                _cancellationTask = null;
                _cancellationRunId = null;
            }
        }
    }

    private async Task CancelActiveTestCoreAsync(string runId, string finalMessage)
    {
        if (UiReviewFixtures is not null)
        {
            // The fixture stands in for the engine, which confirms cancellation with its own bridge message.
            HandleBridgePayload(JsonSerializer.Serialize(new { kind = "cancelled", runId }), runId);
            return;
        }

        try
        {
            var core = EngineWebView.CoreWebView2;
            if (core is not null && _enginePageLoaded)
            {
                await core.ExecuteScriptAsync(
                    $"window.fingvibeSpeedTest.cancel({JsonSerializer.Serialize(runId)});");
            }

            if (_session.Status == SpeedTestSessionStatus.Cancelling)
            {
                CompleteCancellation(finalMessage);
            }
        }
        catch (Exception exception)
        {
            var core = EngineWebView.CoreWebView2;
            try
            {
                if (core is not null)
                {
                    core.Stop();
                    core.Navigate("about:blank");
                    _enginePageLoaded = false;
                }
            }
            catch (Exception navigationException) when (navigationException is COMException or InvalidOperationException)
            {
                Debug.WriteLine(navigationException);
            }

            if (_session.Status == SpeedTestSessionStatus.Cancelling)
            {
                CompleteCancellation(
                    $"Test cancelled and the WebView2 page was stopped. No completed results were recorded. {exception.Message}");
            }
        }
    }

    private void CompleteCancellation(string message)
    {
        StatusText.Text = message;
        ResetGauges();
        SetRunning(false);
        ReleaseActivity();
    }

    private void FailWebViewRun(string runId, Exception exception)
    {
        if (!_session.IsActive || !string.Equals(_session.RunId, runId, StringComparison.Ordinal))
        {
            return;
        }

        if (_session.Status == SpeedTestSessionStatus.Cancelling)
        {
            CompleteCancellation("Test cancelled. No completed results were recorded.");
            return;
        }

        _session.Apply(new SpeedTestBridgeMessage("error", runId, Category: "measurement"));
        StatusText.Text = $"WebView2 could not run the Cloudflare measurement: {exception.Message}";
        ResetGauges();
        SetRunning(false);
        ReleaseActivity();
    }

    // Completion keeps the gauges at their final values; cancellation and failures clear them explicitly.
    private void SetRunning(bool isRunning, bool cancelling = false)
    {
        StartTestButton.IsEnabled = !isRunning;
        CancelTestButton.IsEnabled = isRunning && !cancelling;
        CancelTestButton.Visibility = isRunning ? Visibility.Visible : Visibility.Collapsed;
        TestProgress.Visibility = isRunning ? Visibility.Visible : Visibility.Collapsed;
        if (cancelling)
        {
            ResetGauges();
        }
    }

    private void LiveGauges_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var stacked = e.NewSize.Width < 900;
        Grid.SetColumn(UploadColumn, stacked ? 0 : 1);
        Grid.SetRow(UploadColumn, stacked ? 1 : 0);
        Grid.SetColumnSpan(DownloadCard, stacked ? 2 : 1);
        Grid.SetColumnSpan(UploadColumn, stacked ? 2 : 1);
        DownloadGauge.ValueBeside = e.NewSize.Width >= 560;
    }

    private void ResetGauges()
    {
        _gaugePhase = null;
        DownloadGauge.Reset();
        UploadGauge.Reset();
    }

    private void ResetResults()
    {
        RouteContextNotice.Text = string.Empty;
        RouteContextNotice.Visibility = Visibility.Collapsed;
        ResetGauges();
        LatencyResultText.Text = "—";
        AutomationProperties.SetName(LatencyResultText, "HTTP latency: no result");
        LocationResultText.Visibility = Visibility.Collapsed;
    }

    private void ReleaseActivity()
    {
        _activityLease?.Dispose();
        _activityLease = null;
    }
}
