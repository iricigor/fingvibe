using FingVibe.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;

namespace FingVibe.App.Views;

public sealed partial class SettingsPageView
{
    public event EventHandler? HeaderImageBrowseRequested;

    internal void SetAppearanceAssetStatus(string? message)
    {
        AppearanceAssetStatus.Message = message ?? "";
        AutomationProperties.SetName(AppearanceAssetStatus, message ?? "");
        AppearanceAssetStatus.IsOpen = message is not null;
    }

    private void InitializeAppearanceChoices()
    {
        foreach (var choice in AppearanceChoices.Colors)
        {
            ThemePicker.Items.Add(new ComboBoxItem { Content = choice.Name, Tag = choice.Id });
            var item = new GridViewItem { Tag = choice.Id, Padding = new Thickness(4), Margin = new Thickness(2) };
            AutomationProperties.SetName(item, choice.Name);
            ColorGallery.Items.Add(item);
        }
        foreach (var id in AppearanceChoices.HeaderImages)
        {
            HeaderImagePicker.Items.Add(new ComboBoxItem { Content = HeaderImageName(id), Tag = id });
            var panel = new StackPanel { Width = 128, Spacing = 6 };
            var preview = new Border
            {
                Height = 52, CornerRadius = new CornerRadius(4),
                Background = (Brush)Application.Current.Resources["ControlFillColorSecondaryBrush"]
            };
            if (id is not ("none" or "custom"))
                preview.Child = new Image
                {
                    Source = new BitmapImage(new Uri(AppearanceAssets.HeaderPath(id))),
                    Stretch = Stretch.Uniform
                };
            else if (id == "none")
                preview.Child = new TextBlock
                {
                    Text = "No artwork", HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            var previewContainer = new Grid();
            previewContainer.Children.Add(preview);
            if (id == "custom")
            {
                preview.Child = new TextBlock
                {
                    Text = "No image", HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var browse = CreateAppearanceTileAction("\uE8B7", "Browse for image", "BrowseHeaderImageButton");
                browse.Click += BrowseHeaderImage_Click;
                previewContainer.Children.Add(browse);
            }
            panel.Children.Add(previewContainer);
            panel.Children.Add(new TextBlock { Text = HeaderImageName(id), TextWrapping = TextWrapping.Wrap });
            var item = new GridViewItem { Content = panel, Tag = id, Padding = new Thickness(6), Margin = new Thickness(2) };
            AutomationProperties.SetName(item, HeaderImageName(id));
            if (id == "custom") { _customHeaderPreview = preview; _customHeaderItem = item; }
            HeaderImageGallery.Items.Add(item);
        }
        foreach (var backdrop in new[] { WindowBackdrop.Solid, WindowBackdrop.Acrylic, WindowBackdrop.ThinAcrylic,
                     WindowBackdrop.Mica, WindowBackdrop.MicaAlt })
            BackdropPicker.Items.Add(new ComboBoxItem { Content = SettingsPresentation.BackdropName(backdrop), Tag = backdrop });
        foreach (var font in AppearanceChoices.Fonts.Where(AppearanceAssets.IsFontAvailable))
            FontPicker.Items.Add(new ComboBoxItem
            {
                Content = font == "Default" ? "Default (Windows)" : font, Tag = font
            });
        SetAppearance(new AppearanceSettings());
        RefreshCustomHeaderPreview();
    }

    private Border? _customHeaderPreview;
    private GridViewItem? _customHeaderItem;

    private void UpdateCustomHeaderTile()
    {
        if (_customHeaderItem is { } item)
            AutomationProperties.SetHelpText(item, File.Exists(AppearanceAssets.CustomHeaderPath)
                ? "Select the imported image, or use Browse for image to replace it."
                : "Use Browse for image to import an image before selecting this tile.");
    }

    // Reads bytes rather than a URI so the thumbnail is never stale from image caching and never locks the file.
    internal async void RefreshCustomHeaderPreview()
    {
        UpdateCustomHeaderTile();
        if (_customHeaderPreview is not { } preview) return;
        var path = AppearanceAssets.CustomHeaderPath;
        try
        {
            if (!File.Exists(path)) return;
            var bytes = await File.ReadAllBytesAsync(path);
            using var stream = new MemoryStream(bytes).AsRandomAccessStream();
            var bitmap = new BitmapImage { DecodePixelHeight = 104 };
            await bitmap.SetSourceAsync(stream);
            preview.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                        or System.Runtime.InteropServices.COMException)
        {
            // The header itself reports unusable images; the thumbnail keeps its Browse prompt.
        }
    }

    private void RefreshColorPreviews()
    {
        var refreshSelection = false;
        for (var index = 0; index < AppearanceChoices.Colors.Count; index++)
        {
            var choice = AppearanceChoices.Colors[index];
            var name = choice.DisplayName(_selectedAppearance.Theme);
            var pickerItem = (ComboBoxItem)ThemePicker.Items[index];
            refreshSelection |= index == ThemePicker.SelectedIndex && !Equals(pickerItem.Content, name);
            pickerItem.Content = name;
            AutomationProperties.SetName(pickerItem, name);
            AutomationProperties.SetName((GridViewItem)ColorGallery.Items[index], name);
            var palette = AppearancePalette.For(_selectedAppearance with { ColorPreset = choice.Id });
            var panel = new StackPanel { Width = 112, Spacing = 6 };
            var preview = new Grid
            {
                Height = 52, Background = new SolidColorBrush(ToColor(palette.Page)), CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1), BorderBrush = (Brush)Application.Current.Resources["ControlStrongStrokeColorDefaultBrush"]
            };
            preview.Children.Add(new Border
            {
                Height = 12, VerticalAlignment = VerticalAlignment.Top,
                Background = new SolidColorBrush(ToColor(palette.Header))
            });
            if (choice.Id is not ("default" or "plain"))
            {
                preview.Children.Add(new Border
                {
                    Width = 4, Margin = new Thickness(3, 4, 0, 4), CornerRadius = new CornerRadius(2),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Background = new SolidColorBrush(ToColor(
                        choice.Id == "custom" ? _selectedAppearance.CustomColor : choice.Color))
                });
            }
            preview.Children.Add(new TextBlock
            {
                Text = "Aa", FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(ToColor(palette.IsDark ? 0xFFFFFFu : 0x000000u))
            });
            if (choice.Id == "custom")
            {
                var edit = CreateAppearanceTileAction("\uE70F", "Choose custom color", "EditCustomColorButton");
                edit.Flyout = CustomColorFlyout;
                preview.Children.Add(edit);
            }
            panel.Children.Add(preview);
            panel.Children.Add(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap });
            ((GridViewItem)ColorGallery.Items[index]).Content = panel;
        }
        if (refreshSelection)
        {
            // WinUI caches the closed selector's string content until selection changes.
            var selectedIndex = ThemePicker.SelectedIndex;
            var updating = _updatingAppearance;
            _updatingAppearance = true;
            try
            {
                ThemePicker.SelectedIndex = -1;
                ThemePicker.SelectedIndex = selectedIndex;
            }
            finally { _updatingAppearance = updating; }
        }
    }

    private void ColorPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingAppearance || ThemePicker.SelectedItem is not ComboBoxItem { Tag: string id }) return;
        _selectedAppearance = _selectedAppearance with { ColorPreset = id };
        _updatingAppearance = true;
        ColorGallery.SelectedIndex = ThemePicker.SelectedIndex;
        _updatingAppearance = false;
        AppearancePicker_SelectionChanged(sender, e);
    }

    private void ColorGallery_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingAppearance || ColorGallery.SelectedIndex < 0) return;
        ThemePicker.SelectedIndex = ColorGallery.SelectedIndex;
    }

    private void UseCustomColor_Click(object sender, RoutedEventArgs e)
    {
        var color = CustomColorPicker.Color;
        _selectedAppearance = _selectedAppearance with
        {
            ColorPreset = "custom", CustomColor = (uint)(color.R << 16 | color.G << 8 | color.B)
        };
        SetAppearance(_selectedAppearance);
        CustomColorFlyout.Hide();
        AppearanceChanged?.Invoke(this, new SelectionChangedEventArgs(Array.Empty<object>(), Array.Empty<object>()));
    }

    private void HeaderImageGallery_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingAppearance || HeaderImageGallery.SelectedIndex < 0) return;
        HeaderImagePicker.SelectedIndex = HeaderImageGallery.SelectedIndex;
    }

    private void HeaderImagePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingAppearance || HeaderImagePicker.SelectedItem is not ComboBoxItem { Tag: string id }) return;
        if (id == "custom" && !File.Exists(AppearanceAssets.CustomHeaderPath))
        {
            _updatingAppearance = true;
            try
            {
                HeaderImagePicker.SelectedIndex = AppearanceChoices.HeaderImages.ToList().IndexOf(_selectedAppearance.HeaderImage);
                HeaderImageGallery.SelectedIndex = HeaderImagePicker.SelectedIndex;
            }
            finally { _updatingAppearance = false; }
            SetAppearanceAssetStatus("Use Browse for image on the Custom image tile to import an image first.");
            return;
        }
        _selectedAppearance = _selectedAppearance with { HeaderImage = id };
        _updatingAppearance = true;
        try { HeaderImageGallery.SelectedIndex = HeaderImagePicker.SelectedIndex; }
        finally { _updatingAppearance = false; }
        AppearancePicker_SelectionChanged(sender, e);
    }

    private void BrowseHeaderImage_Click(object sender, RoutedEventArgs e) =>
        HeaderImageBrowseRequested?.Invoke(this, EventArgs.Empty);

    private static Button CreateAppearanceTileAction(string glyph, string name, string automationId)
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 14 },
            Width = 32, Height = 32, MinWidth = 32, MinHeight = 32, Padding = new Thickness(4),
            Margin = new Thickness(2), CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top
        };
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetAutomationId(button, automationId);
        ToolTipService.SetToolTip(button, name);
        return button;
    }

    private static string HeaderImageName(string id) => id switch
    {
        "architecture" => "Network architecture", "nodes" => "Network nodes",
        "circuits" => "Circuit lines", "none" => "None", "custom" => "Custom image",
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    private static Color ToColor(uint rgb) => Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private void AppearanceRow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var row = (Grid)sender;
        if (row.Children.OfType<ComboBox>().SingleOrDefault() is not { } picker) return;
        var stacked = e.NewSize.Width < 360;
        Grid.SetRow(picker, stacked ? 1 : 0);
        Grid.SetColumn(picker, stacked ? 1 : 2);
        Grid.SetColumnSpan(picker, stacked ? 2 : 1);
        picker.HorizontalAlignment = stacked ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
    }
}
