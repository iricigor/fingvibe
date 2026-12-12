using FingVibe.Core.Models;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace FingVibe.App.Views;

public sealed partial class PeopleRoomsPageView : UserControl
{
    private readonly Windows.UI.ViewManagement.UISettings _uiSettings = new();
    private bool _canEdit;
    private IReadOnlyList<ManagedPersonListRow> _peopleRows = [];
    private IReadOnlyList<ManagedRoomListRow> _roomRows = [];
    private readonly HashSet<Grid> _managedRows = [];
    private readonly HashSet<Grid> _hoveredRows = [];
    private readonly HashSet<Button> _hoveredDeletes = [];
    private readonly HashSet<Border> _responseShades = [];
    private bool _touchActions;

    public PeopleRoomsPageView()
    {
        InitializeComponent();
        PeopleList.GotFocus += ManagedRow_FocusChanged;
        PeopleList.LostFocus += ManagedRow_FocusChanged;
        RoomsList.GotFocus += ManagedRow_FocusChanged;
        RoomsList.LostFocus += ManagedRow_FocusChanged;
        ActualThemeChanged += (_, _) => RefreshRowAppearance();
        Loaded += (_, _) => _uiSettings.ColorValuesChanged += ColorsChanged;
        Unloaded += (_, _) => _uiSettings.ColorValuesChanged -= ColorsChanged;
    }

    private void ColorsChanged(Windows.UI.ViewManagement.UISettings sender, object args) =>
        DispatcherQueue.TryEnqueue(RefreshRowAppearance);

    private void PeopleRoomsLayout_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Keep search beside the title while it has a usable width, otherwise wrap it beneath at full width.
        var available = e.NewSize.Width - PeopleRoomsHeadingRow.DesiredSize.Width - PeopleRoomsLayout.ColumnSpacing;
        var beside = available >= 240 * _uiSettings.TextScaleFactor;
        Grid.SetRow(PeopleRoomsSearchBox, beside ? 0 : 1);
        Grid.SetColumn(PeopleRoomsSearchBox, beside ? 1 : 0);
        Grid.SetColumnSpan(PeopleRoomsSearchBox, beside ? 1 : 2);
        PeopleRoomsSearchBox.HorizontalAlignment = beside ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
        PeopleRoomsSearchBox.Width = beside ? Math.Min(320 * _uiSettings.TextScaleFactor, available) : double.NaN;
        PeopleRoomsSearchBox.Margin = new Thickness(0, beside ? 0 : 12, 0, 0);
    }

    public event RoutedEventHandler? AddRequested;
    public event RoutedEventHandler? AddRoomRequested;
    public event EventHandler<ManagedPerson>? PersonRequested;
    public event EventHandler<Guid>? EditRequested;
    public event EventHandler<Guid>? DeleteRequested;
    public event EventHandler<ManagedRoom>? RoomRequested;
    public event EventHandler<Guid>? EditRoomRequested;
    public event EventHandler<Guid>? DeleteRoomRequested;
    public event RoutedEventHandler? RoomMapRequested;

    internal string Status
    {
        set
        {
            var visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            PeopleRoomsStatusText.Text = value;
            PeopleRoomsStatusText.Visibility = visibility;
        }
    }

    internal void ShowPeopleRooms(PeopleRoomsData data, IReadOnlyList<AssignedDeviceListRow> devices,
        bool canEdit)
    {
        _canEdit = canEdit;
        _roomRows = PeopleRoomsPresentation.RoomRows(data, devices, false);
        AddPersonButton.IsEnabled = canEdit;
        AddRoomButton.IsEnabled = canEdit;
        ApplySearch();
        RefreshRowAppearance();
    }

    internal void ShowPeopleEvidence(OverviewLanSummary summary, string freshness, string context,
        PeopleRoomsData data, IReadOnlyList<AssignedDeviceListRow> devices)
    {
        PeopleEvidenceContext.Text = $"{freshness} · {summary.Unavailable ?? context}";
        var rows = summary.PeopleRows(data, devices);
        // Clock-only freshness updates must not replace rows containing keyboard focus.
        if (_peopleRows.Count == rows.Count && _peopleRows.Zip(rows).All(pair =>
            pair.First.Person == pair.Second.Person
            && pair.First.DeviceCountText == pair.Second.DeviceCountText
            && pair.First.OverviewAccessibleName == pair.Second.OverviewAccessibleName
            && pair.First.OverviewDevices.Select(icon => (icon.AssignedDevice.IdentityKey, icon.Glyph, icon.FontFamily, icon.Description, icon.Responded))
                .SequenceEqual(pair.Second.OverviewDevices.Select(icon => (icon.AssignedDevice.IdentityKey, icon.Glyph, icon.FontFamily, icon.Description, icon.Responded)))))
            return;
        _peopleRows = rows;
        ApplySearch();
    }

    private void ApplySearch()
    {
        var query = PeopleRoomsSearchBox.Text;

        var peopleRows = _peopleRows.Where(row => PeopleRoomsPresentation.MatchesSearch(
            row.Person.ShortName, row.Person.Name, query)).ToArray();
        var roomRows = _roomRows.Where(row => PeopleRoomsPresentation.MatchesSearch(
            row.Room.ShortName, row.Room.Name, query)).ToArray();

        PeopleList.ItemsSource = peopleRows;
        PeopleStrip.ItemsSource = peopleRows;
        RoomsList.ItemsSource = roomRows;
        PeopleEvidencePanel.Visibility = _peopleRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdatePeopleStripLayout();

        var hasPeopleRows = peopleRows.Length > 0;
        var hasRoomRows = roomRows.Length > 0;
        var hasPeopleData = _peopleRows.Count > 0;
        var hasRoomData = _roomRows.Count > 0;

        PeopleColumnHeaders.Visibility = PeopleList.Visibility = hasPeopleRows ? Visibility.Visible : Visibility.Collapsed;
        RoomsColumnHeaders.Visibility = RoomsList.Visibility = hasRoomRows ? Visibility.Visible : Visibility.Collapsed;

        PeopleEmptyState.Visibility = hasPeopleRows ? Visibility.Collapsed : Visibility.Visible;
        RoomsEmptyState.Visibility = hasRoomRows ? Visibility.Collapsed : Visibility.Visible;

        PeopleEmptyText.Text = hasPeopleData ? "No people match your search." : "No people yet";
        RoomsEmptyText.Text = hasRoomData ? "No rooms match your search." : "No rooms yet";

        PeopleCountText.Text = $"{peopleRows.Length} shown";
        RoomsCountText.Text = $"{roomRows.Length} shown";
    }

    private void PeopleRoomsSearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplySearch();

    private void AddPersonButton_Click(object sender, RoutedEventArgs e) => AddRequested?.Invoke(this, e);

    private void AddRoomButton_Click(object sender, RoutedEventArgs e) => AddRoomRequested?.Invoke(this, e);

    private void RoomMapButton_Click(object sender, RoutedEventArgs e) =>
        RoomMapRequested?.Invoke(this, e);

    private void RoomsHeadingRow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Keep both room actions together below the heading when they would crowd its title.
        var inline = e.NewSize.Width >= 580 * _uiSettings.TextScaleFactor;
        Grid.SetRow(RoomsActions, inline ? 0 : 1);
        Grid.SetColumn(RoomsActions, inline ? 3 : 0);
        Grid.SetColumnSpan(RoomsActions, inline ? 1 : 4);
        RoomsActions.Margin = new Thickness(0, inline ? 0 : 8, 0, 0);
    }

    private void PeopleList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ManagedPersonListRow row)
        {
            PersonRequested?.Invoke(this, row.Person);
        }
    }

    private void RoomsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ManagedRoomListRow row)
        {
            RoomRequested?.Invoke(this, row.Room);
        }
    }

    private void PersonEditButton_Click(object sender, RoutedEventArgs e)
    {
        if (_canEdit && sender is Button { Tag: Guid id }) EditRequested?.Invoke(this, id);
    }

    private void PersonDeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (_canEdit && sender is Button { Tag: Guid id }) DeleteRequested?.Invoke(this, id);
    }

    private void RoomEditButton_Click(object sender, RoutedEventArgs e)
    {
        if (_canEdit && sender is Button { Tag: Guid id }) EditRoomRequested?.Invoke(this, id);
    }

    private void RoomDeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (_canEdit && sender is Button { Tag: Guid id }) DeleteRoomRequested?.Invoke(this, id);
    }

    private void PersonTile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is HyperlinkButton { Tag: ManagedPerson person }) PersonRequested?.Invoke(this, person);
    }

    private void PeopleStrip_SizeChanged(object sender, SizeChangedEventArgs e) => UpdatePeopleStripLayout();
    private void PeopleTile_Loaded(object sender, RoutedEventArgs e) => UpdatePeopleStripLayout();

    private void UpdatePeopleStripLayout()
    {
        if (PeopleStrip.ItemsPanelRoot is not WrapGrid panel || PeopleStrip.ActualWidth <= 0) return;
        var count = PeopleStrip.Items.Count;
        var columns = Math.Min(Math.Max(1, count), Math.Max(1, (int)(PeopleStrip.ActualWidth / (180 * _uiSettings.TextScaleFactor))));
        panel.ItemWidth = Math.Floor(PeopleStrip.ActualWidth / columns);
        // WrapGrid otherwise sizes every tile from the first person, who may have fewer icons or a shorter name.
        var height = 0d;
        foreach (var presenter in panel.Children.OfType<ContentPresenter>())
        {
            if (VisualTreeHelper.GetChildrenCount(presenter) == 0
                || VisualTreeHelper.GetChild(presenter, 0) is not FrameworkElement tile) continue;
            tile.Measure(new Windows.Foundation.Size(panel.ItemWidth, double.PositiveInfinity));
            height = Math.Max(height, tile.DesiredSize.Height);
        }
        if (height > 0) panel.ItemHeight = height;
    }

    private void ManagedRow_Loaded(object sender, RoutedEventArgs e)
    {
        _managedRows.Add((Grid)sender);
        RefreshRowAppearance();
    }

    private void ManagedRow_Unloaded(object sender, RoutedEventArgs e)
    {
        var row = (Grid)sender;
        _managedRows.Remove(row);
        _hoveredRows.Remove(row);
        if (row.FindName("RowDeleteButton") is Button delete) _hoveredDeletes.Remove(delete);
    }

    private void ManagedRow_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _touchActions |= e.Pointer.PointerDeviceType == PointerDeviceType.Touch;
        _hoveredRows.Add((Grid)sender);
        RefreshRowAppearance();
    }

    private void ManagedRow_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        _hoveredRows.Remove((Grid)sender);
        RefreshRowAppearance();
    }

    private void ManagedRow_FocusChanged(object sender, RoutedEventArgs e) =>
        DispatcherQueue.TryEnqueue(RefreshRowAppearance);

    private void DeleteButton_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _hoveredDeletes.Add((Button)sender);
        RefreshRowAppearance();
    }

    private void DeleteButton_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        _hoveredDeletes.Remove((Button)sender);
        RefreshRowAppearance();
    }

    private void ResponseShade_Loaded(object sender, RoutedEventArgs e)
    {
        _responseShades.Add((Border)sender);
        RefreshRowAppearance();
    }

    private void ResponseShade_Unloaded(object sender, RoutedEventArgs e) => _responseShades.Remove((Border)sender);

    private void RefreshRowAppearance()
    {
        var highContrast = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
        foreach (var shade in _responseShades) shade.Opacity = highContrast ? 0 : 0.18;
        var focused = XamlRoot is null ? null : FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
        foreach (var row in _managedRows)
        {
            if (row.FindName("RowActions") is not StackPanel actions
                || row.FindName("RowName") is not TextBlock name
                || row.FindName("RowDeviceCount") is not TextBlock count
                || row.FindName("RowDeleteButton") is not Button delete) continue;
            var item = FindAncestor<ListViewItem>(row);
            var active = _canEdit && (_touchActions || _hoveredRows.Contains(row) || IsWithin(focused, item));
            actions.Opacity = active ? 1 : 0;
            actions.IsHitTestVisible = active;
            foreach (var button in actions.Children.OfType<Button>()) button.IsEnabled = _canEdit;
            var deleting = active && (_hoveredDeletes.Contains(delete) || IsWithin(focused, delete));
            name.FontWeight = active ? FontWeights.Bold : FontWeights.SemiBold;
            count.FontWeight = deleting ? FontWeights.Bold : FontWeights.Normal;
            if (deleting)
            {
                var theme = highContrast ? "HighContrast" : ActualTheme.ToString();
                var resources = (ResourceDictionary)Application.Current.Resources.ThemeDictionaries[theme];
                var brush = (Brush)resources["PeopleRoomsDeleteForegroundBrush"];
                // Keep the deeper red readable over acrylic and the translucent responding-row tint.
                row.Background = !highContrast && ActualTheme == ElementTheme.Dark
                    ? (Brush)resources["PeopleRoomsDeleteBackgroundBrush"]
                    : (Brush)Resources["PeopleRoomsRowBackgroundBrush"];
                if (!highContrast && ActualTheme == ElementTheme.Dark
                    && row.FindName("RowResponseShade") is Border responseShade)
                    responseShade.Opacity = 0.10;
                name.Foreground = count.Foreground = delete.Foreground = brush;
                name.TextDecorations = count.TextDecorations = Windows.UI.Text.TextDecorations.Underline;
            }
            else
            {
                row.Background = (Brush)Resources["PeopleRoomsRowBackgroundBrush"];
                name.ClearValue(TextBlock.ForegroundProperty);
                count.ClearValue(TextBlock.ForegroundProperty);
                delete.ClearValue(Control.ForegroundProperty);
                name.TextDecorations = count.TextDecorations = Windows.UI.Text.TextDecorations.None;
            }
        }
    }

    private static bool IsWithin(DependencyObject? child, DependencyObject? parent)
    {
        if (parent is null) return false;
        for (; child is not null; child = VisualTreeHelper.GetParent(child))
            if (child == parent) return true;
        return false;
    }

    private static T? FindAncestor<T>(DependencyObject child) where T : DependencyObject
    {
        for (var parent = VisualTreeHelper.GetParent(child); parent is not null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is T match) return match;
        return null;
    }
}
