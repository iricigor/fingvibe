using FingVibe.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FingVibe.App.Views;

internal enum DeviceReviewGroup { Latest, Earlier, Recognized }

internal sealed record DeviceReviewEntry(ScanResultRow Row, DeviceReviewGroup Group, string Label, string Address,
    string FirstSeen, string Vendor, string LastSeen)
{
    public bool Recognized => Group == DeviceReviewGroup.Recognized;
    public string SecondaryAddress => Address == Label || Address == "Unknown" ? string.Empty : Address;
    public Visibility SecondaryAddressVisibility => SecondaryAddress.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    public string AccessibleName => $"{Label}, IP address: {Address}, first seen: {FirstSeen}, vendor: {Vendor}";
}

public sealed partial class DeviceReviewPageView : UserControl
{
    private DeviceReviewEntry[] _entries = [];
    private IReadOnlyList<ManagedPerson> _people = [];
    private IReadOnlyList<ManagedRoom> _rooms = [];
    private bool _canEdit;
    private bool _canRename;
    private bool _busy;
    private bool _updatingSelection;
    private DeviceReviewEntry? _selectedEntry;

    public DeviceReviewPageView() => InitializeComponent();

    internal event Func<ScanResultRow, bool, Guid, Task<bool>>? AssignmentRequested;
    internal event Func<ScanResultRow, bool, Task<bool>>? RecognitionRequested;
    internal event Func<ScanResultRow, string, Task<bool>>? RenameRequested;
    internal event EventHandler<ScanResultRow>? DetailsRequested;
    internal string? SelectedIdentity => _selectedEntry?.Row.IdentityKey;

    internal void Show(string evidence, string progress, int? latestCount, DeviceReviewEntry[] entries,
        PeopleRoomsData peopleRooms, bool canEdit, bool canRename, bool resetSelection)
    {
        EvidenceText.Text = evidence;
        ProgressText.Text = progress;
        ProgressCard.Visibility = progress.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        LatestReviewCount.Text = latestCount is { } count ? $"Seen in last scan: {count:N0} need review"
            : "No applicable scan";
        _canEdit = canEdit;
        _canRename = canRename;
        if (!_people.SequenceEqual(peopleRooms.People))
            PersonPicker.ItemsSource = _people = peopleRooms.People;
        if (!_rooms.SequenceEqual(peopleRooms.Rooms))
            RoomPicker.ItemsSource = _rooms = peopleRooms.Rooms;

        if (resetSelection || !_entries.SequenceEqual(entries))
        {
            var previous = resetSelection ? null : _selectedEntry;
            var chosenPerson = PersonPicker.SelectedItem as ManagedPerson;
            var chosenRoom = RoomPicker.SelectedItem as ManagedRoom;
            var index = previous is null ? 0 : Math.Max(0, Array.IndexOf(_entries, previous));
            _entries = entries;
            _updatingSelection = true;
            var earlierCount = PopulateQueue(EarlierQueue, DeviceReviewGroup.Earlier);
            var recognizedCount = PopulateQueue(RecognizedQueue, DeviceReviewGroup.Recognized);
            PopulateQueue(LatestQueue, DeviceReviewGroup.Latest);
            EarlierReviewCount.Text = $"Seen earlier ({earlierCount:N0})";
            RecognizedReviewCount.Text = $"Recognized, unassigned ({recognizedCount:N0})";
            _updatingSelection = false;
            if (resetSelection)
            {
                LatestSection.IsExpanded = true;
                EarlierSection.IsExpanded = false;
                RecognizedSection.IsExpanded = false;
                ReviewRenameFlyout.Hide();
                ShowError(string.Empty);
            }

            var next = entries.FirstOrDefault(entry => entry.Row.IdentityKey == previous?.Row.IdentityKey)
                ?? (entries.Length > 0 ? entries[Math.Min(index, entries.Length - 1)] : null);
            SelectEntry(next, reveal: next is not null && next.Group != previous?.Group);
            if (previous is not null && previous.Row.IdentityKey == SelectedIdentity)
            {
                if (chosenPerson is not null) PersonPicker.SelectedItem = _people.FirstOrDefault(person => person.Id == chosenPerson.Id);
                if (chosenRoom is not null) RoomPicker.SelectedItem = _rooms.FirstOrDefault(room => room.Id == chosenRoom.Id);
            }
        }
        UpdateActionState();
    }

    private int PopulateQueue(ListView queue, DeviceReviewGroup group)
    {
        var items = _entries.Where(entry => entry.Group == group).ToArray();
        queue.ItemsSource = items;
        queue.Visibility = items.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        return items.Length;
    }

    internal void FocusEntry(string? identity)
    {
        var entry = identity is null ? _selectedEntry
            : _entries.FirstOrDefault(item => item.Row.IdentityKey == identity);
        if (entry is not null)
        {
            SelectEntry(entry, reveal: true);
            QueueFor(entry.Group).Queue.Focus(FocusState.Programmatic);
        }
        else LatestSection.Focus(FocusState.Programmatic);
    }

    private void ReviewQueue_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_updatingSelection && e.AddedItems.FirstOrDefault() is DeviceReviewEntry entry)
            SelectEntry(entry);
    }

    private (Expander Section, ListView Queue) QueueFor(DeviceReviewGroup group) => group switch
    {
        DeviceReviewGroup.Latest => (LatestSection, LatestQueue),
        DeviceReviewGroup.Earlier => (EarlierSection, EarlierQueue),
        DeviceReviewGroup.Recognized => (RecognizedSection, RecognizedQueue),
        _ => throw new ArgumentOutOfRangeException(nameof(group))
    };

    private void SelectEntry(DeviceReviewEntry? entry, bool reveal = false)
    {
        if (entry?.Row.IdentityKey != SelectedIdentity)
            ReviewRenameFlyout.Hide();
        if (entry != _selectedEntry)
        {
            PersonPicker.SelectedItem = _people.FirstOrDefault(person => person.Id == entry?.Row.PersonId);
            RoomPicker.SelectedItem = _rooms.FirstOrDefault(room => room.Id == entry?.Row.RoomId);
        }
        _selectedEntry = entry;
        _updatingSelection = true;
        LatestQueue.SelectedItem = entry?.Group == DeviceReviewGroup.Latest ? entry : null;
        EarlierQueue.SelectedItem = entry?.Group == DeviceReviewGroup.Earlier ? entry : null;
        RecognizedQueue.SelectedItem = entry?.Group == DeviceReviewGroup.Recognized ? entry : null;
        _updatingSelection = false;
        DetailsPane.Visibility = entry is null ? Visibility.Collapsed : Visibility.Visible;
        if (entry is not null)
        {
            SelectedDeviceName.Text = entry.Label;
            SelectedDeviceGroup.Text = entry.Group switch
            {
                DeviceReviewGroup.Latest => "Seen in last scan",
                DeviceReviewGroup.Earlier => "Seen earlier",
                _ => "Recognized, unassigned"
            };
            SelectedDeviceIcon.Glyph = entry.Row.IconGlyph;
            SelectedDeviceIcon.FontFamily = DeviceIconFonts.Family(entry.Row.IconFontFamily);
            SelectedDeviceVendor.Text = $"Vendor: {entry.Vendor}";
            SelectedDeviceAddress.Text = $"IP address: {entry.Address}";
            SelectedDeviceLastSeen.Text = $"Last seen: {entry.LastSeen}";
            SelectedDeviceFirstSeen.Text = $"First seen: {entry.FirstSeen}";
            if (reveal)
            {
                var (section, queue) = QueueFor(entry.Group);
                section.IsExpanded = true;
                queue.ScrollIntoView(entry);
            }
        }
        UpdateActionState();
    }

    private void UpdateActionState()
    {
        var entry = _selectedEntry;
        var identifiable = entry?.Row.UsageIdentity is not null;
        var canRename = _canRename && identifiable && entry?.Row.MacAddress is not null;
        ReviewRenameButton.Visibility = identifiable ? Visibility.Visible : Visibility.Collapsed;
        ReviewRenameButton.IsEnabled = canRename && !_busy;
        ReviewNameInput.IsEnabled = ReviewNameSaveButton.IsEnabled = canRename && !_busy;
        ReviewNameCancelButton.IsEnabled = !_busy;
        IdentityNotice.Visibility = entry is not null && !identifiable ? Visibility.Visible : Visibility.Collapsed;
        AssignmentActions.Visibility = identifiable ? Visibility.Visible : Visibility.Collapsed;
        RecognizeButton.Visibility = AssignmentActions.Visibility;
        PersonPicker.IsEnabled = _canEdit && !_busy && _people.Count > 0;
        RoomPicker.IsEnabled = _canEdit && !_busy && _rooms.Count > 0;
        AssignPersonButton.IsEnabled = _canEdit && !_busy && _people.Count > 0;
        AssignRoomButton.IsEnabled = _canEdit && !_busy && _rooms.Count > 0;
        RecognizeButton.IsEnabled = _canEdit && !_busy;
        RecognizeButton.Content = entry?.Recognized == true ? "Clear recognition" : "Mark as recognized";
        AssignmentNotice.Text = !_canEdit ? "Saved recognition and assignments are unavailable."
            : _people.Count == 0 && _rooms.Count == 0 ? "Add people or rooms in People & rooms to assign devices."
            : _people.Count == 0 ? "No people have been added."
            : _rooms.Count == 0 ? "No rooms have been added." : string.Empty;
        AssignmentNotice.Visibility = AssignmentNotice.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        SkipButton.IsEnabled = !_busy && _entries.Any(item => !item.Recognized && item != entry);
    }

    private void RenameFlyout_Opening(object? sender, object e)
    {
        ReviewNameInput.Text = _selectedEntry?.Label ?? string.Empty;
        ShowRenameError(string.Empty);
    }

    private void RenameFlyout_Opened(object? sender, object e)
    {
        ReviewNameInput.Focus(FocusState.Programmatic);
        ReviewNameInput.SelectAll();
    }

    private void CancelRename_Click(object sender, RoutedEventArgs e) => ReviewRenameFlyout.Hide();

    private async void SaveName_Click(object sender, RoutedEventArgs e)
    {
        if (RenameRequested is not { } rename || _selectedEntry is not { } entry) return;
        var name = ReviewNameInput.Text.Trim();
        if (name.Length == 0)
        {
            ShowRenameError("A device name cannot be empty.");
            ReviewNameInput.Focus(FocusState.Programmatic);
            return;
        }
        if (name == entry.Label || await SaveAsync(ReviewRenameButton.IsEnabled,
                selected => rename(selected.Row, name), "Device name saved."))
            ReviewRenameFlyout.Hide();
    }

    internal void ShowRenameError(string message)
    {
        ReviewRenameStatus.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ReviewRenameStatus.Text = message;
    }

    private void ReviewLayout_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var stacked = e.NewSize.Width < 740;
        DetailColumn.Width = new GridLength(stacked ? 0 : 2, GridUnitType.Star);
        Grid.SetRow(DetailsPane, stacked ? 1 : 0);
        Grid.SetColumn(DetailsPane, stacked ? 0 : 1);
        LatestQueue.MaxHeight = EarlierQueue.MaxHeight = RecognizedQueue.MaxHeight = stacked ? 224 : 360;
    }

    private async void AssignPerson_Click(object sender, RoutedEventArgs e)
    {
        if (PersonPicker.SelectedItem is ManagedPerson person && AssignmentRequested is { } assign)
            await SaveAsync(_canEdit, entry => assign(entry.Row, true, person.Id), "Person assignment saved.");
        else ShowError("Choose a person first.");
    }

    private async void AssignRoom_Click(object sender, RoutedEventArgs e)
    {
        if (RoomPicker.SelectedItem is ManagedRoom room && AssignmentRequested is { } assign)
            await SaveAsync(_canEdit, entry => assign(entry.Row, false, room.Id), "Room assignment saved.");
        else ShowError("Choose a room first.");
    }

    private async void Recognize_Click(object sender, RoutedEventArgs e)
    {
        if (RecognitionRequested is { } save)
            await SaveAsync(_canEdit, entry => save(entry.Row, !entry.Recognized),
                _selectedEntry?.Recognized == true ? "Recognition cleared." : "Marked as recognized.");
    }

    private async Task<bool> SaveAsync(bool canSave, Func<DeviceReviewEntry, Task<bool>> save, string success)
    {
        if (_busy || !canSave || _selectedEntry is not { } entry) return false;
        _busy = true;
        UpdateActionState();
        try
        {
            if (!await save(entry)) return false;
            ShowError(success);
            return true;
        }
        finally { _busy = false; UpdateActionState(); }
    }

    internal void ShowError(string message)
    {
        ReviewStatusText.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ReviewStatusText.Text = message;
    }

    private void OpenDetails_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy && _selectedEntry is { } entry) DetailsRequested?.Invoke(this, entry.Row);
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        if (_entries.Length < 2 || _selectedEntry is not { } selected) return;
        var index = Array.IndexOf(_entries, selected);
        var pending = _entries.Skip(index + 1).Concat(_entries.Take(Math.Max(0, index)))
            .FirstOrDefault(entry => !entry.Recognized);
        if (pending is not null) FocusEntry(pending.Row.IdentityKey);
    }
}
