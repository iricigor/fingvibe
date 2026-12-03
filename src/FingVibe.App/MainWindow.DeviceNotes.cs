using FingVibe.App.Views;

namespace FingVibe.App;

public sealed partial class MainWindow
{
    private async void DeviceNotesSaveRequested(object? sender, DeviceNotesSaveRequest request)
    {
        string? error = null;
        await _deviceDataSaveLock.WaitAsync();
        try
        {
            if (request.Identity.Kind == "mac" && CurrentDeviceData.FindLinkedDevice(request.Identity.Id) is not null)
                throw new InvalidOperationException("The device was linked during this edit. Reopen Device Details before saving notes.");
            if (CurrentDeviceData.GetNotes(request.Identity) != request.Previous)
                throw new InvalidOperationException("Saved notes changed during this edit. Reopen Device Details before editing them again.");
            await PersistDeviceDataAsync(CurrentDeviceData.SetNotes(request.Identity, request.Notes));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            error = exception.Message;
        }
        finally
        {
            _deviceDataSaveLock.Release();
            DevicePage.CompleteNotesSave(request, error);
        }
    }
}
