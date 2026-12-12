using FingVibe.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FingVibe.App.Views;

internal sealed record DeviceReviewEntry(ScanResultRow Row, string Group, string Label, string Evidence, bool Recognized,
    bool FirstInGroup)
{
    public Visibility SectionVisibility => FirstInGroup ? Visibility.Visible : Visibility.Collapsed;
}

public sealed partial class DeviceReviewPageView : UserControl
{
    private DeviceReviewEntry[] _entries = [];
    private IReadOnlyList<ManagedPerson> _people = [];
    private IReadOnlyList<ManagedRoom> _rooms = [];
    private bool _canEdit;
    private bool _busy;

    public DeviceReviewPageView() => InitializeComponent();

    internal event Func<ScanResultRow, bool, Guid, Task<bool>>? AssignmentRequested;
    internal event Func<ScanResultRow, bool, Task<bool>>? RecognitionRequested;
    internal event EventHandler<ScanResultRow>? DetailsRequested;
    internal string? SelectedIdentity => (ReviewQueue.SelectedItem as DeviceReviewEntry)?.Row.IdentityKey;

    internal void Show(string evidence, string progress, int? latestCount, DeviceReviewEntry[] entries,
        PeopleRoomsData peopleRooms, bool canEdit, bool resetSelection)
    {
        EvidenceText.Text = evidence;
        ProgressText.Text = progress;
        LatestReviewCount.Text = latestCount is { } count ? $"Seen in last scan: {count:N0} need review"
            : "No applicable scan";
        _canEdit = canEdit;
        if (!_people.SequenceEqual(peopleRooms.People))
            PersonPicker.ItemsSource = _people = peopleRooms.People;
        if (!_rooms.SequenceEqual(peopleRooms.Rooms))
            RoomPicker.ItemsSource = _rooms = peopleRooms.Rooms;

        if (resetSelection || !_entries.SequenceEqual(entries))
        {
            var previous = resetSelection ? null : SelectedIdentity;
            var chosenPerson = PersonPicker.SelectedItem as ManagedPerson;
            var chosenRoom = RoomPicker.SelectedItem as ManagedRoom;
            var index = resetSelection ? 0 : Math.Max(0, ReviewQueue.SelectedIndex);
            _entries = entries;
            ReviewQueue.ItemsSource = entries;
            ReviewQueue.SelectedItem = entries.FirstOrDefault(entry => entry.Row.IdentityKey == previous)
                ?? (entries.Length > 0 ? entries[Math.Min(index, entries.Length - 1)] : null);
            if (previous is not null && previous == SelectedIdentity)
            {
                if (chosenPerson is not null) PersonPicker.SelectedItem = _people.FirstOrDefault(person => person.Id == chosenPerson.Id);
                if (chosenRoom is not null) RoomPicker.SelectedItem = _rooms.FirstOrDefault(room => room.Id == chosenRoom.Id);
            }
            if (resetSelection) ReviewStatusText.Text = string.Empty;
        }
        UpdateActionState();
    }

    internal void FocusEntry(string? identity)
    {
        var entry = identity is null ? ReviewQueue.SelectedItem as DeviceReviewEntry
            : _entries.FirstOrDefault(item => item.Row.IdentityKey == identity);
        if (entry is not null)
        {
            ReviewQueue.SelectedItem = entry;
            ReviewQueue.ScrollIntoView(entry);
        }
        ReviewQueue.Focus(FocusState.Programmatic);
    }

    private void ReviewQueue_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var entry = ReviewQueue.SelectedItem as DeviceReviewEntry;
        DetailsPane.Visibility = entry is null ? Visibility.Collapsed : Visibility.Visible;
        SelectedDeviceName.Text = entry?.Label ?? string.Empty;
        SelectedDeviceEvidence.Text = entry?.Evidence ?? string.Empty;
        PersonPicker.SelectedItem = _people.FirstOrDefault(person => person.Id == entry?.Row.PersonId);
        RoomPicker.SelectedItem = _rooms.FirstOrDefault(room => room.Id == entry?.Row.RoomId);
        UpdateActionState();
    }

    private void UpdateActionState()
    {
        var entry = ReviewQueue.SelectedItem as DeviceReviewEntry;
        var identifiable = entry?.Row.UsageIdentity is not null;
        IdentityNotice.Visibility = entry is not null && !identifiable ? Visibility.Visible : Visibility.Collapsed;
        AssignmentActions.Visibility = identifiable ? Visibility.Visible : Visibility.Collapsed;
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

    private void ReviewLayout_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var stacked = e.NewSize.Width < 620;
        DetailColumn.Width = new GridLength(stacked ? 0 : 1, GridUnitType.Star);
        Grid.SetRow(DetailsPane, stacked ? 1 : 0);
        Grid.SetColumn(DetailsPane, stacked ? 0 : 1);
        ReviewQueue.MaxHeight = stacked ? 224 : 480;
    }

    private async void AssignPerson_Click(object sender, RoutedEventArgs e)
    {
        if (PersonPicker.SelectedItem is ManagedPerson person && AssignmentRequested is { } assign)
            await SaveAsync(entry => assign(entry.Row, true, person.Id), "Person assignment saved.");
        else ReviewStatusText.Text = "Choose a person first.";
    }

    private async void AssignRoom_Click(object sender, RoutedEventArgs e)
    {
        if (RoomPicker.SelectedItem is ManagedRoom room && AssignmentRequested is { } assign)
            await SaveAsync(entry => assign(entry.Row, false, room.Id), "Room assignment saved.");
        else ReviewStatusText.Text = "Choose a room first.";
    }

    private async void Recognize_Click(object sender, RoutedEventArgs e)
    {
        if (RecognitionRequested is { } save)
            await SaveAsync(entry => save(entry.Row, !entry.Recognized),
                (ReviewQueue.SelectedItem as DeviceReviewEntry)?.Recognized == true ? "Recognition cleared." : "Marked as recognized.");
    }

    private async Task SaveAsync(Func<DeviceReviewEntry, Task<bool>> save, string success)
    {
        if (_busy || !_canEdit || ReviewQueue.SelectedItem is not DeviceReviewEntry entry) return;
        _busy = true;
        UpdateActionState();
        try { if (await save(entry)) ReviewStatusText.Text = success; }
        finally { _busy = false; UpdateActionState(); }
    }

    internal void ShowError(string message) => ReviewStatusText.Text = message;

    private void OpenDetails_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy && ReviewQueue.SelectedItem is DeviceReviewEntry entry) DetailsRequested?.Invoke(this, entry.Row);
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        if (_entries.Length < 2) return;
        var index = ReviewQueue.SelectedIndex;
        var pending = _entries.Skip(index + 1).Concat(_entries.Take(Math.Max(0, index)))
            .FirstOrDefault(entry => !entry.Recognized);
        if (pending is not null) FocusEntry(pending.Row.IdentityKey);
    }
}
