using FingVibe.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.ViewManagement;

namespace FingVibe.App.Views;

public sealed record DevicePickerOption(
    string Id, string Label, string Glyph, string FontFamily, string Category, string Keywords,
    double TextScale, DeviceType? Type = null, DeviceType? LegacyIcon = null, string? IconId = null)
{
    public double TileWidth => 104 * TextScale;
    public double TileHeight => 94 * TextScale;
}

public sealed partial class DeviceClassificationPicker : UserControl
{
    private readonly UISettings _settings = new();
    private bool _icons;
    private string _category = "All";
    private string _automaticLabel = "Automatic";
    private DeviceType _effectiveType;
    private bool _virtual;
    private string _deviceName = "Device";
    private DevicePickerOption? _pending;
    private bool _refreshing;
    private int _visibleCount;
    private XamlRoot? _flyoutRoot;

    public DeviceClassificationPicker()
    {
        InitializeComponent();
        ChoicesGrid.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(ChoicesGrid_KeyDown), handledEventsToo: true);
        ChoicesGrid.GotFocus += (_, args) =>
        {
            if (args.OriginalSource is FrameworkElement element)
                element.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
        };
        foreach (var category in new[] { "All", "Computers", "Mobile", "Networking", "Media", "Office",
                     "Appliances", "Smart home & IoT", "Storage", "Other", "Existing icons" })
        {
            var button = new ToggleButton { Content = category, Tag = category, IsChecked = category == "All" };
            AutomationProperties.SetName(button, category);
            button.Click += Category_Click;
            CategoriesPanel.Children.Add(button);
        }
    }

    public event EventHandler? SelectionChanged;
    public DeviceType? SelectedType { get; private set; }
    public DeviceType? SelectedLegacyIcon { get; private set; }
    public string? SelectedIconId { get; private set; }
    internal void FocusPicker() => DispatcherQueue.TryEnqueue(() =>
    {
        PickerButton.UpdateLayout();
        PickerButton.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
        PickerButton.Focus(FocusState.Programmatic);
    });

    internal void ConfigureType(DeviceType? value, string automaticLabel, DeviceType effectiveType, string deviceName)
    {
        _icons = false;
        SelectedType = value;
        _automaticLabel = automaticLabel;
        Configure(effectiveType, false, deviceName);
    }

    internal void ConfigureIcon(DeviceType? legacy, string? iconId, DeviceType effectiveType, bool virtualDevice, string deviceName)
    {
        _icons = true;
        SelectedLegacyIcon = legacy;
        SelectedIconId = iconId;
        _automaticLabel = virtualDevice ? "Use virtual-device icon" : "Follow device type";
        Configure(effectiveType, virtualDevice, deviceName);
    }

    private void Configure(DeviceType type, bool virtualDevice, string deviceName)
    {
        _effectiveType = type;
        _virtual = virtualDevice;
        _deviceName = deviceName;
        var prefix = _icons ? "DeviceIcon" : "DeviceType";
        AutomationProperties.SetAutomationId(this, prefix + "Field");
        HeaderText.Text = _icons ? "Device icon" : "Device type";
        PickerTitle.Text = _icons ? "Choose a device icon" : "Choose a device type";
        UseButton.Content = _icons ? "Use icon" : "Use type";
        AutomaticLabel.Text = _automaticLabel;
        AutomaticHelp.Text = _icons ? "Use the default artwork for this device. You can choose a different icon without changing its type."
            : "Keep imported Fing identification when available; otherwise use automatic detection.";
        SelectionHelp.Text = _icons ? "Artwork never changes device classification or filters."
            : "Specific types use supporting evidence. Broad categories stay available when the subtype is unknown.";
        foreach (var (element, suffix) in new (DependencyObject, string)[]
        {
            (PickerButton, "Picker"), (PickerViewport, "Viewport"), (SearchBox, "Search"), (ChoicesGrid, "Choices"),
            (AutomaticChoice, "Automatic"), (PickerStatus, "Status"), (UseButton, "Use"), (CancelButton, "Cancel")
        }) AutomationProperties.SetAutomationId(element, prefix + suffix);
        AutomationProperties.SetName(PickerViewport, PickerTitle.Text);
        AutomationProperties.SetName(SearchBox, _icons ? "Search device icons" : "Search device types");
        AutomationProperties.SetName(ChoicesGrid, _icons ? "Device icons" : "Device types");
        var categories = AllOptions().Select(option => option.Category).ToHashSet(StringComparer.Ordinal);
        foreach (var button in CategoriesPanel.Children.OfType<ToggleButton>())
            button.Visibility = (string)button.Tag == "All" || categories.Contains((string)button.Tag)
                ? Visibility.Visible : Visibility.Collapsed;
        UpdateSelection();
    }

    internal void SetEffectiveType(DeviceType type)
    {
        _effectiveType = type;
        UpdateSelection();
    }

    private DeviceIconChoice CurrentArtwork => _icons
        ? DeviceIconCatalog.Resolve(_effectiveType, SelectedLegacyIcon, SelectedIconId, _virtual)
        : DeviceIconCatalog.ForType(SelectedType ?? _effectiveType);

    private string? CurrentId => _icons ? SelectedIconId ?? (SelectedLegacyIcon is { } icon ? "legacy:" + icon : null)
        : SelectedType?.ToString();

    private void UpdateSelection()
    {
        var artwork = CurrentArtwork;
        SelectedIcon.Glyph = artwork.Glyph;
        SelectedIcon.FontFamily = DeviceIconFonts.Family(artwork.FontFamily);
        SelectedLabel.Text = CurrentId is null ? _automaticLabel : _icons ? artwork.Label : SelectedType!.Value.Label();
        AutomationProperties.SetName(PickerButton, HeaderText.Text);
        AutomationProperties.SetHelpText(PickerButton, $"Selected: {SelectedLabel.Text}. Open to search or browse choices.");
    }

    private DevicePickerOption[] AllOptions()
    {
        var scale = _settings.TextScaleFactor;
        if (_icons) return DeviceIconCatalog.Choices.Select(choice => new DevicePickerOption(
            choice.Id, choice.Label, choice.Glyph, choice.FontFamily, choice.Category,
            string.Join(" ", Enum.GetValues<DeviceType>().Where(type => DeviceIconCatalog.ForType(type).Id == choice.Id)
                .Select(type => type.Label())), scale, LegacyIcon: choice.LegacyType,
            IconId: choice.LegacyType is null ? choice.Id : null)).ToArray();
        return Enum.GetValues<DeviceType>().Select(type =>
        {
            var icon = DeviceIconCatalog.ForType(type);
            return new DevicePickerOption(type.ToString(), type.Label(), icon.Glyph, icon.FontFamily,
                type.Category(), type == DeviceType.SmartDevice ? "other iot device generic" : "", scale, Type: type);
        }).ToArray();
    }

    private void RefreshChoices()
    {
        if (ChoicesGrid is null) return;
        var terms = SearchBox.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var options = AllOptions().Where(option => (_category == "All" || option.Category == _category)
            && terms.All(term => $"{option.Label} {option.Category} {option.Keywords}".Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
        _visibleCount = options.Length;
        _refreshing = true;
        try
        {
            ChoicesGrid.ItemsSource = options;
            ChoicesGrid.SelectedItem = options.FirstOrDefault(option => option.Id == _pending?.Id);
        }
        finally { _refreshing = false; }
        ShowPending();
    }

    private void ShowPending()
    {
        AutomaticChoice.IsChecked = _pending is null;
        var count = _visibleCount == 1 ? "1 choice" : $"{_visibleCount} choices";
        PickerStatus.Text = _visibleCount == 0 ? "No matches. Change the search or category."
            : _pending is not null && ChoicesGrid.SelectedItem is null ? $"{count}. The selection is retained outside this filter."
            : $"{count}. Selected: {_pending?.Label ?? _automaticLabel}.";
        var artwork = _pending is { } pending
            ? new DeviceIconChoice(pending.Id, pending.Label, pending.Glyph, pending.FontFamily, pending.Category)
            : DeviceIconCatalog.Resolve(_effectiveType, virtualDevice: _icons && _virtual);
        PreviewIcon.Glyph = artwork.Glyph;
        PreviewIcon.FontFamily = DeviceIconFonts.Family(artwork.FontFamily);
        PreviewName.Text = _deviceName;
    }

    private void PickerFlyout_Opening(object? sender, object args)
    {
        _pending = AllOptions().FirstOrDefault(option => option.Id == CurrentId);
        if (CurrentId is { } id && _pending is null)
        {
            var artwork = CurrentArtwork;
            _pending = new(id, artwork.Label, artwork.Glyph, artwork.FontFamily, "Other", "", _settings.TextScaleFactor,
                SelectedType, SelectedLegacyIcon, SelectedIconId);
        }
        _flyoutRoot = XamlRoot;
        if (_flyoutRoot is { } root) root.Changed += FlyoutRoot_Changed;
        Resize();
        RefreshChoices();
    }

    private void Resize()
    {
        if (_flyoutRoot is not { } root) return;
        PickerPanel.Width = Math.Max(240, Math.Min(720, root.Size.Width - 80));
        PickerPanel.Height = Math.Max(180, Math.Min(760, root.Size.Height - 96));
    }

    private void FlyoutRoot_Changed(XamlRoot sender, XamlRootChangedEventArgs args) => Resize();

    private void PickerFlyout_Closed(object? sender, object args)
    {
        if (_flyoutRoot is { } root) root.Changed -= FlyoutRoot_Changed;
        _flyoutRoot = null;
        PickerButton.Focus(FocusState.Programmatic);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs args) => RefreshChoices();

    private void Category_Click(object sender, RoutedEventArgs args)
    {
        _category = (string)((ToggleButton)sender).Tag;
        foreach (var button in CategoriesPanel.Children.OfType<ToggleButton>())
            button.IsChecked = (string)button.Tag == _category;
        RefreshChoices();
    }

    private void AutomaticChoice_Click(object sender, RoutedEventArgs args) { _pending = null; RefreshChoices(); }

    private void ChoicesGrid_ItemClick(object sender, ItemClickEventArgs args)
    {
        if (args.ClickedItem is DevicePickerOption option) { _pending = option; ShowPending(); }
    }

    private void ChoicesGrid_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_refreshing && ChoicesGrid.SelectedItem is DevicePickerOption option) { _pending = option; ShowPending(); }
    }

    private void ChoicesGrid_KeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key == VirtualKey.Enter && ChoicesGrid.SelectedItem is DevicePickerOption option)
        {
            _pending = option;
            ShowPending();
            args.Handled = true;
            UseButton.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
            UseButton.Focus(FocusState.Programmatic);
        }
    }

    private void ChoicesGrid_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (!args.InRecycleQueue && args.Item is DevicePickerOption option)
        {
            AutomationProperties.SetName(args.ItemContainer, option.Label);
            AutomationProperties.SetAutomationId(args.ItemContainer, (_icons ? "DeviceIconOption-" : "DeviceTypeOption-") + option.Id);
        }
        else
        {
            args.ItemContainer.ClearValue(AutomationProperties.NameProperty);
            args.ItemContainer.ClearValue(AutomationProperties.AutomationIdProperty);
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs args) => PickerFlyout.Hide();

    private void UseButton_Click(object sender, RoutedEventArgs args)
    {
        if (_icons) { SelectedLegacyIcon = _pending?.LegacyIcon; SelectedIconId = _pending?.IconId; }
        else SelectedType = _pending?.Type;
        UpdateSelection();
        PickerFlyout.Hide();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
