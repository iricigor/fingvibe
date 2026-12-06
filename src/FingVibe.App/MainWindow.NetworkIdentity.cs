using System.Net;
using System.Text.Json;
using FingVibe.Core.Models;
using FingVibe.Core.Networking;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FingVibe.App;

public sealed partial class MainWindow
{
    private readonly NetworkDiscoveryService _networkDiscovery = new();
    private readonly PublicNetworkIdentityService _publicNetworkIdentity = new();
    private PublicNetworkIdentity? _publicIdentity;
    private int? OnlineDeviceCount => _currentScanSnapshot is null && !_allResults.Any(row => !row.IsFingOnly)
        ? null : _allResults.Count(row => row.IsOnline);

    private async Task InitializeNetworkAsync()
    {
        ToolsPage.ConfigureNetworkHealth((network, profile) =>
            NetworkDiagnosticService.GetOnlinePeers(_inventory, network, profile?.ToString("D")));
        var networks = IsUiReview
            ? new List<LanNetwork>
            {
                Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_DOCUMENTATION_NETWORK") == "1"
                    ? new(
                        "UI review home",
                        IPAddress.Parse("127.0.0.2"),
                        IPAddress.Parse("127.0.0.0"),
                        24,
                        true,
                        IPAddress.Loopback)
                    : new(
                        "UI review loopback",
                        IPAddress.Loopback,
                        IPAddress.Loopback,
                        32,
                        false)
            }
            : _networkDiscovery.GetAvailableNetworks();
        if (IsUiReview && Environment.GetEnvironmentVariable("FINGVIBE_UI_REVIEW_NO_NETWORK") == "1")
            networks = [];
        NetworkPicker.ItemsSource = networks;
        NetworkPicker.DisplayMemberPath = nameof(LanNetwork.DisplayLabel);

        if (networks.Count == 0)
        {
            NetworkPage.ShowSummary("No active IPv4 network");
            OverviewPage.ShowNetwork("No active IPv4 network", string.Empty);
            NetworkPage.ShowPublicIdentity(null);
            OverviewPage.ShowPublicIdentity(null);
            NetworkPage.ShowLocalNetwork(null);
            UpdateNetworkActivity();
            UpdateEquipmentActivity();
            UpdateScanStatus();
            UpdateOverview();
            return;
        }

        NetworkPicker.SelectedIndex = 0;

        if (IsUiReview)
        {
            _publicIdentity = new PublicNetworkIdentity(
                IPAddress.Parse("203.0.113.10"),
                "UI review ISP",
                "Example City, Example Country");
            ShowPublicNetworkIdentity(_publicIdentity);
            UpdateNetworkIdentity();
            return;
        }

        await LoadPublicNetworkIdentityAsync();
    }

    private void NetworkPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selectedNetwork = NetworkPicker.SelectedItem as LanNetwork;
        foreach (var row in _allResults) row.SetSelectedNetwork(selectedNetwork);
        UpdateLastSeen();
        RefreshVisibleResults();
        UpdateDeviceHistory();
        UpdateNetworkActivity();
        UpdateEquipmentActivity();
        _ = RefreshUsageCategoriesAsync(force: true);
        ToolsPage.SetNetworkContext(selectedNetwork);
        _ = RefreshNetworkMonitoringContextAsync();
        UpdateRoomMapPage();
        NetworkPage.ShowLocalNetwork(selectedNetwork);
        if (NetworkPicker.SelectedItem is not LanNetwork network)
        {
            UpdateScanStatus();
            UpdateOverview();
            return;
        }

        UpdateNetworkIdentity();
        UpdateOverview();
    }

    private async Task LoadPublicNetworkIdentityAsync()
    {
        try
        {
            _publicIdentity = await _publicNetworkIdentity.GetAsync();
            ShowPublicNetworkIdentity(_publicIdentity);
        }
        catch (HttpRequestException)
        {
            ShowPublicNetworkIdentityUnavailable();
        }
        catch (TaskCanceledException)
        {
            ShowPublicNetworkIdentityUnavailable();
        }
        catch (JsonException)
        {
            ShowPublicNetworkIdentityUnavailable();
        }
        catch (InvalidOperationException)
        {
            ShowPublicNetworkIdentityUnavailable();
        }

        UpdateNetworkIdentity();
    }

    private void ShowPublicNetworkIdentity(PublicNetworkIdentity identity)
    {
        if (_networkIdentityClosed)
        {
            return;
        }

        NetworkPage.ShowPublicIdentity(identity);
        OverviewPage.ShowPublicIdentity(identity);
        UpdateIspLogo(identity.IspName);
    }

    private void ShowPublicNetworkIdentityUnavailable()
    {
        if (_networkIdentityClosed)
        {
            return;
        }

        _publicIdentity = null;
        NetworkPage.ShowPublicIdentity(null);
        OverviewPage.ShowPublicIdentity(null);
        UpdateIspLogo(null);
    }

    private void UpdateNetworkIdentity()
    {
        if (_networkIdentityClosed || NetworkPicker.SelectedItem is not LanNetwork network)
        {
            return;
        }

        NetworkPage.ShowSummary(NetworkIdentityFormatter.FormatSummary(
            network,
            _publicIdentity,
            OnlineDeviceCount));
        OverviewPage.ShowNetwork(network.InterfaceName, $"{network.Cidr} · This PC: {network.LocalAddress}");
    }
}
