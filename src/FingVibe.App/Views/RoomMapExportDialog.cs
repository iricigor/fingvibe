using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using FingVibe.Core.Models;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Windows.Storage.Pickers;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace FingVibe.App.Views;

internal static class RoomMapExportDialog
{
    internal static async Task ShowAsync(
        XamlRoot root, WindowId windowId, RoomMapExportSnapshot snapshot,
        double mapWidth, double textScale, Func<RoomMapLayout, ElementTheme, Canvas> drawMap)
    {
        var preview = new Viewbox { Height = 190, Stretch = Stretch.Uniform };
        var previewHost = new ScrollViewer
        {
            Content = preview, IsTabStop = false,
            HorizontalScrollMode = ScrollMode.Disabled, VerticalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        AutomationProperties.SetAutomationId(previewHost, "RoomMapExportPreview");
        AutomationProperties.SetName(previewHost, "Full filtered map export preview");
        var resolution = new ComboBox
        {
            Header = "Resolution", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { "Standard (1x)", "High (2x)" }, SelectedIndex = 1
        };
        AutomationProperties.SetAutomationId(resolution, "RoomMapExportResolution");
        var dimensions = Text(string.Empty, 12);
        AutomationProperties.SetAutomationId(dimensions, "RoomMapExportDimensions");
        var theme = new ComboBox
        {
            Header = "Export theme", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { "Light", "Dark" }, SelectedIndex = 0
        };
        AutomationProperties.SetAutomationId(theme, "RoomMapExportTheme");
        var privacy = new CheckBox { Content = "Hide identifying labels", IsChecked = true };
        AutomationProperties.SetAutomationId(privacy, "RoomMapExportPrivacy");
        var error = new InfoBar { IsOpen = false, IsClosable = false, Severity = InfoBarSeverity.Error };
        AutomationProperties.SetAutomationId(error, "RoomMapExportError");
        AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Polite);
        var content = new StackPanel { Spacing = 10, MinWidth = 240, MaxWidth = 500 };
        content.Children.Add(Text("Save the whole filtered map, including off-screen content."));
        content.Children.Add(error);
        content.Children.Add(previewHost);
        content.Children.Add(Text(snapshot.Summary, 12));
        content.Children.Add(resolution);
        content.Children.Add(dimensions);
        content.Children.Add(theme);
        content.Children.Add(privacy);
        content.Children.Add(Text(
            "Replace room and device names with neutral labels; omit network identifiers and IP/MAC addresses. "
            + "Device types, status and assignments remain visible.", 12));
        content.Children.Add(Text("Always included: observation time and conceptual-map note.", 12));
        var scroll = new ScrollViewer
        {
            Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = "Export Room map", Content = scroll,
            PrimaryButtonText = "Save PNG...", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };
        if (root.Content is FrameworkElement owner) dialog.RequestedTheme = owner.ActualTheme;
        AutomationProperties.SetAutomationId(dialog, "RoomMapExportDialog");
        FrameworkElement? image = null;
        RoomMapExportSize? size = null;
        var busy = false;

        void SetError(Exception exception)
        {
            error.Message = exception.Message;
            AutomationProperties.SetName(error, exception.Message);
            error.IsOpen = true;
            error.StartBringIntoView();
        }

        void UpdatePreview()
        {
            if (busy) return;
            image = null;
            size = null;
            dialog.IsPrimaryButtonEnabled = false;
            error.IsOpen = false;
            AutomationProperties.SetName(error, string.Empty);
            preview.Child = null;
            try
            {
                var projection = snapshot.ForLabels(privacy.IsChecked == true);
                var layout = RoomMapLayout.Create(projection, mapWidth, textScale);
                var selectedTheme = theme.SelectedIndex == 1 ? ElementTheme.Dark : ElementTheme.Light;
                var foreground = new SolidColorBrush(selectedTheme == ElementTheme.Dark ? Colors.White : Colors.Black);
                var body = new StackPanel
                {
                    Width = layout.Width, Spacing = 12, RequestedTheme = selectedTheme
                };
                var heading = Text("Room map", 24);
                heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                heading.Foreground = foreground;
                body.Children.Add(heading);
                if (privacy.IsChecked != true)
                    body.Children.Add(ExportText(projection.NetworkLabel, foreground));
                body.Children.Add(ExportText(snapshot.Summary, foreground));
                body.Children.Add(drawMap(layout, selectedTheme));
                body.Children.Add(ExportText(snapshot.ObservationText, foreground));
                body.Children.Add(ExportText(RoomMapExportSnapshot.Disclaimer, foreground));
                image = new Border
                {
                    Padding = new Thickness(24), Child = body, RequestedTheme = selectedTheme,
                    Background = new SolidColorBrush(selectedTheme == ElementTheme.Dark
                        ? Colors.Black : Colors.White),
                    IsHitTestVisible = false
                };
                preview.Child = image;
                image.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                size = RoomMapExportSize.Create(image.DesiredSize.Width, image.DesiredSize.Height,
                    resolution.SelectedIndex == 0 ? 1 : 2);
                dimensions.Text = $"{size.Value.Width} x {size.Value.Height} pixels - whole filtered map";
                dialog.IsPrimaryButtonEnabled = true;
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or COMException)
            {
                dimensions.Text = "PNG unavailable at this resolution";
                SetError(exception);
            }
        }

        void ResizeContent()
        {
            scroll.MaxHeight = Math.Max(120, root.Size.Height - 220);
            content.MaxWidth = Math.Max(240, Math.Min(500, root.Size.Width - 100));
        }

        void RootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => ResizeContent();
        root.Changed += RootChanged;
        resolution.SelectionChanged += (_, _) => UpdatePreview();
        theme.SelectionChanged += (_, _) => UpdatePreview();
        privacy.Checked += (_, _) => UpdatePreview();
        privacy.Unchecked += (_, _) => UpdatePreview();
        dialog.Opened += (_, _) => { ResizeContent(); UpdatePreview(); };
        dialog.Closing += (_, args) => { if (busy) args.Cancel = true; };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            args.Cancel = true;
            if (busy || image is null || size is not { } outputSize) return;
            var deferral = args.GetDeferral();
            busy = true;
            dialog.IsPrimaryButtonEnabled = false;
            resolution.IsEnabled = theme.IsEnabled = privacy.IsEnabled = false;
            error.IsOpen = false;
            AutomationProperties.SetName(error, string.Empty);
            var operation = "render the full map";
            try
            {
                // Render and encode before opening a destination, so a failed capture cannot touch a file.
                dimensions.Text = "Rendering full-resolution PNG...";
                var pixels = await CaptureAsync(image, preview, scroll, dialog.Background, outputSize,
                    resolution.SelectedIndex == 0 ? 1 : 2);
                using var encoded = new InMemoryRandomAccessStream();
                operation = "encode the PNG";
                dimensions.Text = "Encoding PNG...";
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, encoded);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                    (uint)outputSize.Width, (uint)outputSize.Height, 96, 96, pixels);
                await encoder.FlushAsync();
                operation = "open the PNG save picker";
                dimensions.Text = "Choose a PNG destination...";
                var picker = new FileSavePicker(windowId)
                {
                    SuggestedFileName = "Room map.png",
                    SuggestedStartLocation = PickerLocationId.PicturesLibrary
                };
                picker.FileTypeChoices.Add("PNG image", [".png"]);
                var file = await picker.PickSaveFileAsync();
                if (file is not null)
                {
                    operation = "save the PNG";
                    encoded.Seek(0);
                    await SaveAsync(encoded.AsStreamForRead(), file.Path);
                    args.Cancel = false;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                or COMException or InvalidOperationException or ArgumentException)
            {
                SetError(new InvalidOperationException(
                    $"Could not {operation}: {exception.Message} (0x{exception.HResult:X8}).", exception));
            }
            finally
            {
                busy = false;
                dimensions.Text = $"{outputSize.Width} x {outputSize.Height} pixels - whole filtered map";
                dialog.IsPrimaryButtonEnabled = size is not null;
                resolution.IsEnabled = theme.IsEnabled = privacy.IsEnabled = true;
                deferral.Complete();
            }
        };
        try { await dialog.ShowAsync(); }
        finally { root.Changed -= RootChanged; }
    }

    private static async Task<byte[]> CaptureAsync(
        FrameworkElement image, Viewbox preview, ScrollViewer scroll, Brush background,
        RoomMapExportSize size, int scale)
    {
        // Keep each native-scale tile visible and outside the downscaled preview; GPU textures may cap at 4096 px.
        var tileWidthLimit = Math.Min(512, (int)Math.Floor(scroll.ViewportWidth) - 2);
        var tileHeightLimit = Math.Min(512, (int)Math.Floor(scroll.ViewportHeight) - 2);
        if (tileWidthLimit < 1 || tileHeightLimit < 1)
            throw new InvalidOperationException("Enlarge the window so the PNG can be rendered.");
        var pixels = new byte[checked(size.Width * size.Height * 4)];
        var viewport = new Canvas();
        var width = image.Width;
        var height = image.Height;
        var transform = image.RenderTransform;
        var content = scroll.Content;
        var scrollWidth = scroll.Width;
        var scrollHeight = scroll.Height;
        var offset = scroll.VerticalOffset;
        image.UpdateLayout();
        var frozenPreview = new RenderTargetBitmap();
        await frozenPreview.RenderAsync(preview);
        var overlay = new Border { Background = background };
        var surface = new Grid { Width = scroll.ViewportWidth, Height = scroll.ViewportHeight };
        surface.Children.Add(viewport);
        surface.Children.Add(overlay);
        try
        {
            image.Width = image.ActualWidth;
            image.Height = image.ActualHeight;
            scroll.Width = scroll.ActualWidth;
            scroll.Height = scroll.ActualHeight;
            preview.Child = null;
            preview.Child = new Image
            {
                Source = frozenPreview, Width = preview.ActualWidth, Height = preview.ActualHeight
            };
            viewport.Children.Add(image);
            scroll.Content = null;
            overlay.Child = (UIElement)content;
            scroll.Content = surface;
            for (var top = 0; top < size.Height; top += tileHeightLimit)
            {
                for (var left = 0; left < size.Width; left += tileWidthLimit)
                {
                    var tileWidth = Math.Min(tileWidthLimit, size.Width - left);
                    var tileHeight = Math.Min(tileHeightLimit, size.Height - top);
                    viewport.Width = tileWidth;
                    viewport.Height = tileHeight;
                    viewport.Clip = new RectangleGeometry
                    {
                        Rect = new Windows.Foundation.Rect(0, 0, tileWidth, tileHeight)
                    };
                    image.RenderTransform = new CompositeTransform
                    {
                        ScaleX = scale, ScaleY = scale, TranslateX = -left, TranslateY = -top
                    };
                    viewport.UpdateLayout();
                    var bitmap = new RenderTargetBitmap();
                    await bitmap.RenderAsync(viewport, tileWidth, tileHeight);
                    if (bitmap.PixelWidth != tileWidth || bitmap.PixelHeight != tileHeight)
                        throw new InvalidOperationException("Windows could not render a full-resolution PNG tile.");
                    var tile = (await bitmap.GetPixelsAsync()).ToArray();
                    if (tile.Length != tileWidth * tileHeight * 4)
                        throw new InvalidOperationException("Windows returned an incomplete PNG tile.");
                    for (var row = 0; row < tileHeight; row++)
                        System.Buffer.BlockCopy(tile, row * tileWidth * 4, pixels,
                            ((top + row) * size.Width + left) * 4, tileWidth * 4);
                }
            }
            return pixels;
        }
        finally
        {
            scroll.Content = null;
            overlay.Child = null;
            viewport.Children.Clear();
            image.Width = width;
            image.Height = height;
            image.RenderTransform = transform;
            preview.Child = null;
            preview.Child = image;
            scroll.Content = content;
            scroll.Width = scrollWidth;
            scroll.Height = scrollHeight;
            scroll.UpdateLayout();
            scroll.ChangeView(null, offset, null, true);
        }
    }

    private static async Task SaveAsync(Stream png, string destination)
    {
        var directory = System.IO.Path.GetDirectoryName(destination)
            ?? throw new IOException("The selected destination has no directory.");
        var temporary = System.IO.Path.Combine(directory, $".fingvibe-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await png.CopyToAsync(output);
                await output.FlushAsync();
            }
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static TextBlock Text(string text, double fontSize = 14) => new()
    {
        Text = text, FontSize = fontSize, TextWrapping = TextWrapping.Wrap
    };

    private static TextBlock ExportText(string text, Brush foreground) => new()
    {
        Text = text, FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = foreground
    };
}
