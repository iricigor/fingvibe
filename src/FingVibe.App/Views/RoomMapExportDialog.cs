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
        content.Children.Add(error);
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
            error.IsOpen = true;
        }

        void UpdatePreview()
        {
            if (busy) return;
            image = null;
            size = null;
            dialog.IsPrimaryButtonEnabled = false;
            error.IsOpen = false;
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
            try
            {
                // Render and encode before opening a destination, so a failed capture cannot touch a file.
                image.UpdateLayout();
                var bitmap = new RenderTargetBitmap();
                await bitmap.RenderAsync(image, outputSize.Width, outputSize.Height);
                if (bitmap.PixelWidth != outputSize.Width || bitmap.PixelHeight != outputSize.Height)
                    throw new InvalidOperationException(
                        "Windows could not render the full PNG at this resolution. Choose Standard or reduce the map.");
                var pixels = await bitmap.GetPixelsAsync();
                if (pixels.Length != (long)outputSize.Width * outputSize.Height * 4)
                    throw new InvalidOperationException("The full map could not be captured. Close the dialog and try again.");
                using var encoded = new InMemoryRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, encoded);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                    (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels.ToArray());
                await encoder.FlushAsync();
                var picker = new FileSavePicker(windowId)
                {
                    SuggestedFileName = "Room map.png",
                    SuggestedStartLocation = PickerLocationId.PicturesLibrary
                };
                picker.FileTypeChoices.Add("PNG image", [".png"]);
                var file = await picker.PickSaveFileAsync();
                if (file is not null)
                {
                    encoded.Seek(0);
                    await SaveAsync(encoded.AsStreamForRead(), file.Path);
                    args.Cancel = false;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                or COMException or InvalidOperationException or ArgumentException)
            {
                SetError(exception);
            }
            finally
            {
                busy = false;
                dialog.IsPrimaryButtonEnabled = size is not null;
                resolution.IsEnabled = theme.IsEnabled = privacy.IsEnabled = true;
                deferral.Complete();
            }
        };
        try { await dialog.ShowAsync(); }
        finally { root.Changed -= RootChanged; }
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
