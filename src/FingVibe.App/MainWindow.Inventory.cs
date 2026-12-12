using System.Runtime.InteropServices;
using System.Security.Cryptography;
using FingVibe.Core.Import;
using FingVibe.Core.Models;
using FingVibe.Core.Storage;

namespace FingVibe.App;

public sealed partial class MainWindow
{
    private static string? ReviewInventoryPath => IsUiReview
        ? Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_INVENTORY") : null;
    private static string InventoryPath => ReviewInventoryPath is { Length: > 0 } ? Path.ChangeExtension(ReviewInventoryPath, ".sqlite") : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FingVibe", "device-inventory.sqlite");
    private readonly DeviceInventoryStore _inventoryStore = new(InventoryPath);
    private readonly SemaphoreSlim _deviceDataSaveLock = new(1, 1);
    private DeviceInventoryData _inventory = DeviceInventoryData.Empty;
    private DeviceInventoryData _persistedInventory = DeviceInventoryData.Empty;
    private bool _inventoryReady;
    private bool _inventoryUnavailable;
    private string? _inventoryError;
    private DateTimeOffset? _liveCompletedAt;
    private ScanSnapshot? _startupFreshScan;
    private ScanSnapshot? _currentScanSnapshot;
    private IReadOnlyDictionary<string, string>? _legacyFingerprints;

    private DeviceInventoryData CurrentDeviceData => _inventory with
    {
        Names = _deviceNameOverrides,
        Classifications = _classificationOverrides,
        PeopleRooms = _peopleRooms
    };

    private void RetainInventoryEvidence()
    {
        _startupFreshScan = null;
        _liveCompletedAt = null;
        _inventory = _inventory with
        {
            Devices = _inventory.Devices.ToDictionary(pair => pair.Key, pair => pair.Value with
            {
                CurrentCompletedAt = null, CurrentNetworkId = null, CurrentSubnet = null
            }),
            VirtualDevices = _inventory.VirtualDevices.Select(slot => slot with { CurrentCompletedAt = null }).ToArray()
        };
        RefreshInventoryRows();
    }

    private async Task RestoreInventoryAsync()
    {
        try
        {
            var saved = IsUiReview && string.IsNullOrEmpty(ReviewInventoryPath) ? null : await _inventoryStore.LoadMetadataAsync();
            if (saved is not null)
            {
                ApplyInventoryData(saved);
                _peopleRoomsReady = true;
                SetPeopleRoomsStorageNotice("People and rooms are saved with the local device inventory.");
            }
            else
            {
                if (!IsUiReview)
                {
                    _legacyFingerprints = await ReadLegacyFingerprintsAsync();
                    await RestoreDeviceNameOverridesAsync();
                    await RestoreClassificationOverridesAsync();
                }
                else
                {
                    _deviceNameOverrides["020000000001"] = "Review custom name";
                }
                await RestorePeopleRoomsAsync();
                _inventoryUnavailable = _deviceNameOverridesUnavailable
                    || _classificationOverridesUnavailable || _peopleRoomsUnavailable;
                if (!IsUiReview && _legacyFingerprints is { } fingerprints
                    && !SameFingerprints(fingerprints, await ReadLegacyFingerprintsAsync()))
                    _inventoryUnavailable = true;
                _inventory = CurrentDeviceData;
                if (_inventoryUnavailable)
                    _inventoryError = "Legacy device data could not be loaded. Inventory changes are disabled to protect it.";
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            _inventoryUnavailable = _deviceNameOverridesUnavailable = _classificationOverridesUnavailable = _peopleRoomsUnavailable = true;
            _inventoryError = $"Saved inventory could not be loaded. Changes are disabled: {exception.Message}";
            SetPeopleRoomsStatus(_inventoryError);
            _peopleRoomsReady = true;
        }
        UpdatePeopleRoomsPages();
        UpdatePeopleRoomFilters();
        ConfigureImportPage();
    }

    private void ApplyInventoryData(DeviceInventoryData data)
    {
        _inventory = data;
        _persistedInventory = data;
        _deviceNameOverrides = data.Names.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        _classificationOverrides = data.Classifications.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        _peopleRooms = data.PeopleRooms;
    }

    private async Task PersistDeviceDataAsync(DeviceInventoryData data)
    {
        if (!_inventoryReady || _inventoryUnavailable)
            throw new InvalidOperationException("Inventory changes are disabled until all saved data has been loaded.");
        if (!IsUiReview && _inventory.Revision == Guid.Empty && _legacyFingerprints is not null
            && !SameFingerprints(_legacyFingerprints, await ReadLegacyFingerprintsAsync()))
            throw new InvalidOperationException("Legacy saved data changed after loading. Restart and analyze again before migrating it.");
        var saved = IsUiReview && string.IsNullOrEmpty(ReviewInventoryPath) ? data with { Revision = Guid.NewGuid() }
            : await _inventoryStore.SaveAsync(data, _inventory.Revision);
        ApplyInventoryData(saved);
        RetryNetworkIncidentSave();
        // Callers update row names and identification after the save; recompute once they finish.
        DispatcherQueue.TryEnqueue(UpdateMatchSuggestions);
        ToolsPage.InvalidateImportAnalysis("Saved device data changed. Analyze again before importing.");
        UpdateDeviceActivity();
        UpdateNetworkActivity();
        UpdateEquipmentActivity();
        _ = RefreshUsageCategoriesAsync(force: true);
    }

    private static async Task<IReadOnlyDictionary<string, string>> ReadLegacyFingerprintsAsync()
    {
        var fingerprints = new Dictionary<string, string>();
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FingVibe");
        foreach (var name in new[] { "device-names.json", "device-classifications.json", "people-rooms.json" })
        {
            try
            {
                await using var stream = File.OpenRead(Path.Combine(directory, name));
                fingerprints[name] = Convert.ToHexString(await SHA256.HashDataAsync(stream));
            }
            catch (FileNotFoundException) { fingerprints[name] = "missing"; }
            catch (DirectoryNotFoundException) { fingerprints[name] = "missing"; }
        }
        return fingerprints;
    }

    private static bool SameFingerprints(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after) =>
        before.Count == after.Count && before.All(pair => after.GetValueOrDefault(pair.Key) == pair.Value);

    private void RefreshInventoryRows(IEnumerable<ScanResult>? unkeyed = null)
    {
        var selectedKey = DevicesPage.SelectedResult?.IdentityKey;
        var selectedTarget = _selectedDeviceRow?.SelectedTargetChoice;
        var retainedRows = _isScanning
            ? _allResults.ToDictionary(row => row.IdentityKey) : new Dictionary<string, ScanResultRow>();
        _allResults.Clear();
        _minimumLatency = long.MaxValue;
        _maximumLatency = 0;
        foreach (var updated in ScanResultRow.CreateInventoryRows(CurrentDeviceData))
        {
            var row = updated;
            if (retainedRows.TryGetValue(updated.IdentityKey, out var retained))
            {
                retained.UpdateObservation(updated);
                row = retained;
            }
            ApplyPeopleRoomAssignments(row);
            _allResults.Add(row);
            UpdateLatencyRange(row);
        }
        foreach (var result in unkeyed ?? _currentScanSnapshot?.Results.Where(result =>
                     result.Status == HostStatus.Alive && result.MacAddress?.GetAddressBytes().Length != 6) ?? [])
        {
            var prefix = _currentScanSnapshot is null ? 0 : int.Parse(_currentScanSnapshot.Subnet.Split('/')[1]);
            var row = CreateResultRow(result, prefix, historical: _liveCompletedAt is null);
            if (retainedRows.TryGetValue(row.IdentityKey, out var retained))
            {
                retained.UpdateObservation(row);
                row = retained;
            }
            _allResults.Add(row);
            UpdateLatencyRange(row);
        }
        foreach (var row in _allResults)
        {
            row.SetSavedStatusFreshness(_startupFreshScan);
            row.SetPendingConfirmation(_isScanning && _currentScanSnapshot is { State: ScanCheckpointState.Pending } pending
                ? pending.Subnet : null);
        }
        UpdateLastSeen();
        RefreshVisibleResults();
        DevicesPage.SelectedResult = _allResults.FirstOrDefault(row => row.IdentityKey == selectedKey);
        if (_isScanning && _selectedDeviceRow is { } selected
            && _allResults.FirstOrDefault(row => row.IdentityKey == selected.IdentityKey) is { } displayed)
        {
            _selectedDeviceRow = displayed;
            DevicePage.UpdateScanObservation(displayed);
            if (displayed.IsLinkedDeviceRow && selectedTarget is not null && displayed.SelectedTargetChoice != selectedTarget)
                DevicePage.PortScanStatus = $"{selectedTarget} no longer responds; showing {displayed.SelectedTargetChoice}.";
            UpdateDeviceNameActions();
        }
        UpdateNetworkIdentity();
        UpdatePeopleRoomsPages();
        UpdateDeviceActivity();
        UpdateNetworkActivity();
        UpdateMatchSuggestions();
        _ = RefreshUsageCategoriesAsync(refreshPresentation: true);
    }

    private async Task SaveVirtualDeviceAsync(ScanResultRow row, Func<PrivateVirtualDevice, PrivateVirtualDevice> update)
    {
        var id = row.VirtualDevice?.Id ?? throw new InvalidOperationException("A virtual device is required.");
        var current = CurrentDeviceData.VirtualDevices.First(device => device.Id == id);
        var updated = update(current);
        await PersistDeviceDataAsync(CurrentDeviceData with
        {
            VirtualDevices = CurrentDeviceData.VirtualDevices.Select(device => device.Id == id ? updated : device).ToArray()
        });
        foreach (var matching in _allResults.Append(row).Distinct().Where(item => item.VirtualDevice?.Id == id))
        {
            matching.UpdateVirtualDevice(updated);
            ApplyPeopleRoomAssignments(matching);
        }
        ApplyUsageCategories();
        UpdatePeopleRoomsPages();
    }

    private string? GetScanNetworkIdentity(LanNetwork network)
    {
        var identity = ResolveNetworkIdentity(network, out var error);
        if (error is not null)
            _inventoryError = $"Network identity is unavailable; this scan will not mark devices Offline: {error}";
        return identity;
    }

    private static string? ResolveNetworkIdentity(LanNetwork network, out string? error)
    {
        error = null;
        if (IsUiReview)
        {
            var identity = Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_NETWORK");
            return identity == "unavailable" ? null : identity ?? "ui-review-network";
        }
        try { return WindowsNetworkProfileIdentity.GetNetworkId(network).ToString("D"); }
        catch (Exception exception) when (exception is InvalidOperationException or COMException)
        {
            error = exception.Message;
            return null;
        }
    }

    // History summaries can query SQLite, so compute once per row rebuild or network change, not per filter.
    private void UpdateLastSeen()
    {
        var network = NetworkPicker.SelectedItem as LanNetwork;
        var networkId = network is null ? null : ResolveNetworkIdentity(network, out _);
        foreach (var row in _allResults)
            row.SetLastSeen(DeviceDetailsPresentation.LastSeen(row, networkId, network?.Cidr, _liveCompletedAt));
    }

    private void ConfigureImportPage()
    {
        ToolsPage.ConfigureImport(
            () => CurrentDeviceData,
            () => _inventoryReady && !_inventoryUnavailable && !_isScanning,
            ImportAnalyzedDataAsync,
            _ => MainNavigation.SelectedItem = PeopleRoomsNavItem,
            WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    private async Task<string> ImportAnalyzedDataAsync(FingImportAnalysis analysis)
    {
        await _deviceDataSaveLock.WaitAsync();
        try
        {
            if (_isScanning || !_inventoryReady || _inventoryUnavailable || analysis.Revision != _inventory.Revision)
                throw new InvalidOperationException("Device data or scan state changed. Analyze again before importing.");
            if (!analysis.CanImport) throw new InvalidOperationException("There are no eligible changes to import.");
            await PersistDeviceDataAsync(analysis.Updated);
            RefreshInventoryRows();
            UpdatePeopleRoomFilters();
            return $"Imported {analysis.Added:N0} new devices and {analysis.AppliedFields:N0} fields. "
                + $"{analysis.SkippedFields:N0} fields skipped or preserved; {analysis.Warnings.Count:N0} warnings. All changes saved locally.";
        }
        finally { _deviceDataSaveLock.Release(); }
    }
}
