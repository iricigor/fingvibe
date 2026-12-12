using FingVibe.App.Views;
using FingVibe.Core.Models;
using Microsoft.UI.Xaml;

namespace FingVibe.App;

public sealed partial class MainWindow
{
    private bool _deviceDetailsFromReview;
    private (string NetworkId, string Subnet)? _reviewScope;

    private void InitializeDeviceReview()
    {
        OverviewPage.UnlabeledDeviceRequested += (_, identity) => OpenDeviceReview(identity);
        DeviceReviewPage.DetailsRequested += (_, row) => ShowDeviceDetails(row, fromReview: true);
        DeviceReviewPage.RecognitionRequested += SaveDeviceRecognitionAsync;
        DeviceReviewPage.AssignmentRequested += SaveReviewAssignmentAsync;
        DeviceReviewPage.RenameRequested += SaveReviewNameAsync;
    }

    private void OpenDeviceReview(string? identity = null)
    {
        SyncNavigationSelection(DeviceReviewNavItem);
        ShowPage(DeviceReviewPage);
        DeviceReviewPage.FocusEntry(identity);
    }

    private void UpdateDeviceReview(LanNetwork? network, string? networkId, DateTimeOffset now, string freshness)
    {
        (string NetworkId, string Subnet)? scope = networkId is not null && network is not null
            ? (networkId, network.Cidr) : null;
        var reset = scope != _reviewScope;
        _reviewScope = scope;

        if (scope is not { } target)
        {
            if (DeviceReviewPage.Visibility == Visibility.Visible)
                DeviceReviewPage.Show(_overviewLan.Unavailable ?? "Select an identified network.",
                    string.Empty, null, [], _peopleRooms, false, false, reset);
            return;
        }

        try
        {
            var recognized = _inventory.Recognitions.Where(item => item.NetworkId == target.NetworkId)
                .Select(item => item.Device.Id).ToHashSet(StringComparer.Ordinal);
            var review = DeviceReviewSummary.Create(_overviewLan, now, recognized);
            _overviewLan = review.ApplyToOverview(_overviewLan);
            if (DeviceReviewPage.Visibility != Visibility.Visible) return;

            var entries = new List<DeviceReviewEntry>();
            var lastRows = review.SeenInLastScan.ToDictionary(row => row.IdentityKey, StringComparer.Ordinal);
            foreach (var item in review.LatestPreview)
            {
                var row = lastRows[item.Identity];
                var label = row.CustomName ?? OverviewLanSummary.DeviceTitle(row.NameText, item.Address, row.VirtualDevice?.AutomaticName);
                entries.Add(new(row, DeviceReviewGroup.Latest, label, item.Address,
                    item.FirstSeen, item.Vendor, FormatLastSeen(_overviewLan.ApplicableScanTime)));
            }
            AddRetained(review.SeenEarlier, DeviceReviewGroup.Earlier);
            AddRetained(review.RecognizedUnassigned, DeviceReviewGroup.Recognized);

            void AddRetained(IEnumerable<ScanResultRow> rows, DeviceReviewGroup group)
            {
                foreach (var row in rows.OrderBy(row => row.NameText, StringComparer.CurrentCultureIgnoreCase))
                {
                    var history = _overviewLan.RetainedHistory[row.IdentityKey];
                    var connection = row.GetLastConnectionOnNetwork(target.NetworkId, target.Subnet);
                    var label = row.CustomName ?? OverviewLanSummary.DeviceTitle(row.NameText, connection?.Address ?? row.IdentityKey,
                        row.VirtualDevice?.AutomaticName);
                    var firstSeen = history.FirstSeen is { } first && first <= now
                        ? $"{OverviewLanSummary.FormatFirstSeenAge(now - first)} ago" : "Unknown";
                    entries.Add(new(row, group, label, connection?.Address ?? "Unknown", firstSeen,
                        DeviceVendorPresentation.DisplayText(connection?.Vendor), FormatLastSeen(history.LastSeen)));
                }
            }

            static string FormatLastSeen(DateTimeOffset? seen) => seen?.ToLocalTime().ToString("g") ?? "Unknown";

            var progress = review.TotalCount == 0 ? "No devices in the review window."
                : $"{review.AccountedForCount:N0} of {review.TotalCount:N0} accounted for · "
                    + $"{review.TotalCount - review.AccountedForCount:N0} need review";
            if (review.AllAccountedFor) progress += " · All accounted for";
            else if (review.TotalCount > 0 && review.AccountedForCount == review.TotalCount)
                progress += " · A recent complete scan with responders is needed to confirm.";
            var evidence = _overviewLan.Unavailable ?? freshness;
            var inventoryEditable = _inventoryReady && !_inventoryUnavailable;
            DeviceReviewPage.Show($"{network!.InterfaceName} ({target.Subnet}) · {evidence}", progress,
                _overviewLan.ApplicableScanTime is not null && _overviewLan.Unavailable is null ? review.LatestPreview.Count : null,
                entries.ToArray(), _peopleRooms, inventoryEditable && _peopleRoomsReady && !_peopleRoomsUnavailable,
                inventoryEditable && !_deviceNameOverridesUnavailable, reset);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            var message = $"Device review evidence could not be loaded: {exception.Message}";
            _overviewLan = _overviewLan.WithUnavailableReview(message);
            if (DeviceReviewPage.Visibility == Visibility.Visible)
                DeviceReviewPage.Show(message, string.Empty, null, [], _peopleRooms, false, false, reset);
        }
    }

    private async Task<bool> SaveReviewNameAsync(ScanResultRow row, string name)
    {
        var scope = _reviewScope;
        var identity = row.UsageIdentity;
        await _deviceDataSaveLock.WaitAsync();
        try
        {
            if (scope is null || scope != _reviewScope || identity is null
                || _allResults.FirstOrDefault(result => result.UsageIdentity == identity) is not { } current)
                throw new InvalidOperationException("The selected network or device changed. Select the device and try again.");
            if (_deviceNameOverridesUnavailable)
                throw new InvalidOperationException("Saved custom names could not be loaded.");
            await PersistDeviceNameAsync(current, name);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException)
        {
            DeviceReviewPage.ShowRenameError($"The custom name could not be saved: {exception.Message}");
            return false;
        }
        finally { _deviceDataSaveLock.Release(); }
        UpdateOverview();
        return true;
    }

    private async Task<bool> SaveDeviceRecognitionAsync(ScanResultRow row, bool recognized)
    {
        var scope = _reviewScope;
        if (scope is null || row.UsageIdentity is not { } identity)
        {
            DeviceReviewPage.ShowError("Select an identified network and device first.");
            return false;
        }

        await _deviceDataSaveLock.WaitAsync();
        try
        {
            if (scope != _reviewScope || !_allResults.Any(result => result.UsageIdentity == identity))
                throw new InvalidOperationException("The selected network or device changed. Select the device and try again.");
            await PersistDeviceDataAsync(CurrentDeviceData.SetRecognized(scope.Value.NetworkId, identity, recognized));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            DeviceReviewPage.ShowError($"Recognition could not be saved: {exception.Message}");
            return false;
        }
        finally { _deviceDataSaveLock.Release(); }
        UpdateOverview();
        return true;
    }

    private async Task<bool> SaveReviewAssignmentAsync(ScanResultRow row, bool person, Guid id)
    {
        if (row.UsageIdentity is null)
        {
            DeviceReviewPage.ShowError("This device does not have a saved identity.");
            return false;
        }

        try
        {
            if (await SaveRowAssignmentAsync(row, person, id))
            {
                UpdateOverview();
                return true;
            }
            DeviceReviewPage.ShowError("The assignment could not be saved. Check the selected person or room and try again.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or InvalidOperationException or ArgumentException or FormatException)
        {
            DeviceReviewPage.ShowError($"The assignment could not be saved: {exception.Message}");
        }
        return false;
    }
}
