using FingVibe.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FingVibe.App.Views;

public sealed record DeviceNotesSaveRequest(Guid EditToken, LogicalDeviceId Identity, string? Previous, string? Notes);

public sealed partial class DeviceDetailsPageView
{
    private Guid _notesToken;
    private LogicalDeviceId? _notesIdentity;
    private string? _savedNotes;
    private bool _notesEnabled;
    private bool _savingNotes;
    public event EventHandler<DeviceNotesSaveRequest>? NotesSaveRequested;

    internal void ShowNotes(LogicalDeviceId? identity, string? notes, bool enabled)
    {
        _notesToken = Guid.NewGuid();
        _notesIdentity = identity;
        _savedNotes = notes;
        _notesEnabled = enabled;
        _savingNotes = false;
        DeviceNotesInput.Text = notes ?? string.Empty;
        DeviceNotesError.IsOpen = false;
        UpdateNotesActions();
    }

    private string? NotesDraft => string.IsNullOrWhiteSpace(DeviceNotesInput.Text) ? null : DeviceNotesInput.Text;
    private bool HasNoteChanges => NotesDraft?.ReplaceLineEndings("\n") != _savedNotes?.ReplaceLineEndings("\n");

    private void UpdateNotesActions()
    {
        if (DeviceNotesSave is null) return;
        DeviceNotesInput.IsEnabled = _notesEnabled && !_savingNotes;
        DeviceNotesSave.IsEnabled = _notesEnabled && !_savingNotes && HasNoteChanges;
        DeviceNotesCancel.IsEnabled = !_savingNotes && (HasNoteChanges || DeviceNotesError.IsOpen);
        DeviceNotesSave.Content = DeviceNotesError.IsOpen ? "Retry save" : "Save";
        DeviceNotesStatus.Text = !_notesEnabled ? "Notes require a loaded, saved device identity."
            : _savingNotes ? "Saving notes..."
            : HasNoteChanges ? "Unsaved note changes."
            : "No unsaved note changes.";
    }

    private void DeviceNotesInput_TextChanged(object sender, TextChangedEventArgs e) => UpdateNotesActions();

    private void DeviceNotesSave_Click(object sender, RoutedEventArgs e)
    {
        if (!_notesEnabled || _savingNotes || _notesIdentity is null || !HasNoteChanges) return;
        var request = new DeviceNotesSaveRequest(_notesToken, _notesIdentity, _savedNotes, NotesDraft);
        _savingNotes = true;
        DeviceNotesError.IsOpen = false;
        UpdateNotesActions();
        NotesSaveRequested?.Invoke(this, request);
    }

    internal void CompleteNotesSave(DeviceNotesSaveRequest request, string? error)
    {
        if (request.EditToken != _notesToken) return;
        _savingNotes = false;
        if (error is null) _savedNotes = request.Notes;
        DeviceNotesError.Message = error is null ? string.Empty
            : $"Notes could not be saved. Your edit is kept for retry; no note changes were saved. {error}";
        DeviceNotesError.IsOpen = error is not null;
        UpdateNotesActions();
        if (error is null)
        {
            DeviceNotesStatus.Text = request.Notes is null ? "Note cleared." : "Notes saved.";
            DeviceNotesInput.Focus(FocusState.Programmatic);
        }
    }

    private void DeviceNotesCancel_Click(object sender, RoutedEventArgs e)
    {
        if (_savingNotes) return;
        DeviceNotesInput.Text = _savedNotes ?? string.Empty;
        DeviceNotesError.IsOpen = false;
        UpdateNotesActions();
        DeviceNotesInput.Focus(FocusState.Programmatic);
    }
}
