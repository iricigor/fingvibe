using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace FingVibe.App;

public sealed partial class MainWindow
{
    private readonly IspLogoSession _ispLogoSession = new();
    private bool _networkIdentityClosed;
    private string? _ispLogoIdentity;
    private BitmapImage? _ispLogoBitmap;

    private static string ReadLogoPublishableKey()
    {
        using var resource = typeof(MainWindow).Assembly.GetManifestResourceStream(
            "FingVibe.App.LogoDevPublishableKey")
            ?? throw new InvalidOperationException("The ISP logo build configuration is missing.");
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd().Trim();
    }

    private void InitializeIspLogo()
    {
        Closed += (_, _) =>
        {
            _networkIdentityClosed = true;
            _ispLogoSession.Dispose();
        };
    }

    private void UpdateIspLogo(string? ispName)
    {
        var changed = _ispLogoSession.Update(ispName, IsUiReview ? null : ReadLogoPublishableKey());
        if (!changed && string.Equals(_ispLogoIdentity, ispName, StringComparison.Ordinal))
        {
            return;
        }

        _ispLogoIdentity = ispName;
        var bundledUri = IspLogoSession.CreateBundledUri(ispName);
        var fallback = bundledUri is null ? null : new BitmapImage(bundledUri) { DecodePixelWidth = 256 };
        _ispLogoBitmap = fallback;
        NetworkPage.ShowLogo(fallback);
        OverviewPage.ShowLogo(fallback);
        if (fallback is not null) _ = TintBundledLogoAsync(fallback);
        if (_ispLogoSession.Current is { } request)
        {
            _ = LoadIspLogoAsync(request);
        }
    }

    private async Task TintBundledLogoAsync(BitmapImage bitmap)
    {
        try
        {
            using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Assets", "IspLogos", "TMobile.png"));
            using var stream = file.AsRandomAccessStream();
            var color = await ReadLogoColorAsync(stream);
            if (!_networkIdentityClosed && ReferenceEquals(_ispLogoBitmap, bitmap))
                OverviewPage.ShowLogo(bitmap, color);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or COMException)
        {
            Trace.TraceWarning($"Bundled ISP logo shading failed ({exception.GetType().Name}, 0x{exception.HResult:X8}).");
        }
    }

    private static async Task<Windows.UI.Color?> ReadLogoColorAsync(IRandomAccessStream stream)
    {
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight,
            new BitmapTransform { ScaledWidth = 32, ScaledHeight = 32 },
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.ColorManageToSRgb);
        var color = OverviewVisualPresentation.DominantColor(pixels.DetachPixelData());
        return color is { } rgb ? Windows.UI.Color.FromArgb(255, rgb.R, rgb.G, rgb.B) : null;
    }

    private async Task LoadIspLogoAsync(IspLogoSession.Request request)
    {
        try
        {
            // The Windows HTTP stack uses its normal HTTP cache; no application disk cache is created.
            using var client = new Windows.Web.Http.HttpClient();
            using var response = await client.GetAsync(request.Uri, Windows.Web.Http.HttpCompletionOption.ResponseHeadersRead)
                .AsTask(request.CancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                Trace.TraceWarning($"ISP logo request failed with HTTP {(int)response.StatusCode}.");
                return;
            }

            using var input = await response.Content.ReadAsInputStreamAsync().AsTask(request.CancellationToken);
            using var source = input.AsStreamForRead();
            using var content = new MemoryStream();
            var buffer = new byte[16 * 1024];
            int count;
            while ((count = await source.ReadAsync(buffer, request.CancellationToken)) != 0)
            {
                if (content.Length + count > 1024 * 1024)
                {
                    throw new InvalidDataException("The ISP logo exceeds the image size limit.");
                }

                content.Write(buffer, 0, count);
            }

            content.Position = 0;
            using var imageStream = content.AsRandomAccessStream();
            var bitmap = new BitmapImage { DecodePixelWidth = 128 };
            await bitmap.SetSourceAsync(imageStream).AsTask(request.CancellationToken);
            var color = await ReadLogoColorAsync(imageStream).WaitAsync(request.CancellationToken);
            if (!_ispLogoSession.IsCurrent(request) || request.CancellationToken.IsCancellationRequested)
            {
                return;
            }

            NetworkPage.ShowLogo(bitmap);
            _ispLogoBitmap = bitmap;
            OverviewPage.ShowLogo(bitmap, color);
        }
        catch (OperationCanceledException)
        {
            if (_ispLogoSession.IsCurrent(request))
            {
                Trace.TraceWarning("ISP logo loading timed out.");
            }
        }
        catch (Exception exception) when (exception is COMException or HttpRequestException or IOException or ArgumentException)
        {
            // Exception messages can contain the request URL and its publishable token.
            Trace.TraceWarning($"ISP logo loading failed ({exception.GetType().Name}, 0x{exception.HResult:X8}).");
        }
    }
}
