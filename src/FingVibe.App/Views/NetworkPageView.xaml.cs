using FingVibe.Core.Models;
using FingVibe.Core.Networking;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FingVibe.App.Views;

/// <summary>A Network child section whose overview card can receive focus when returning to Network.</summary>
internal enum NetworkSection { Health, Activity, ServiceStatus }

public sealed partial class NetworkPageView : UserControl
{
    public NetworkPageView()
    {
        InitializeComponent();
    }

    public event EventHandler? NetworkHealthRequested;
    public event EventHandler? ActivityRequested;
    public event EventHandler? ServiceStatusRequested;

    private void OpenActivityButton_Click(object sender, RoutedEventArgs e) =>
        ActivityRequested?.Invoke(this, EventArgs.Empty);

    internal void FocusEntry(NetworkSection section) => (section switch
    {
        NetworkSection.Activity => OpenNetworkActivityButton,
        NetworkSection.ServiceStatus => OpenServiceStatusButton,
        _ => OpenNetworkHealthButton
    }).Focus(FocusState.Programmatic);

    private void OpenNetworkHealthButton_Click(object sender, RoutedEventArgs e) =>
        NetworkHealthRequested?.Invoke(this, EventArgs.Empty);

    private void OpenServiceStatusButton_Click(object sender, RoutedEventArgs e) =>
        ServiceStatusRequested?.Invoke(this, EventArgs.Empty);

    // Three equal cards side by side; they stack when each would be too narrow to read.
    private void NetworkSections_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var stacked = e.NewSize.Width < 840;
        var cards = new FrameworkElement[] { NetworkHealthSummary, NetworkActivitySummary, ServiceStatusSummary };
        for (var index = 0; index < cards.Length; index++)
        {
            Grid.SetRow(cards[index], stacked ? index : 0);
            Grid.SetColumn(cards[index], stacked ? 0 : index);
            Grid.SetColumnSpan(cards[index], stacked ? 3 : 1);
        }
    }

    internal void ShowServiceStatus(ServiceStatusOverview overview)
    {
        ServiceStatusHeadline.Text = overview.Headline;
        ServiceStatusDetail.Text = overview.Detail;
        // Provider reports use caution, not the critical color reserved for this network's measured problems.
        if (overview.Tone == ServiceStatusTone.Neutral)
            NetworkMonitorDots.Apply(ServiceStatusDot, NetworkMonitorIndicatorKind.Off);
        else
            ServiceStatusDot.Style = (Style)Resources[overview.Tone == ServiceStatusTone.Good
                ? "ServiceStatusGoodDotStyle" : "ServiceStatusCautionDotStyle"];
    }

    internal void ShowSummary(string summary) => NetworkIdentityText.Text = summary;

    internal void ShowNetworkMonitor(NetworkMonitorView view)
    {
        NetworkMonitorDots.Apply(SummaryStateDot, view.Kind);
        SummaryStateText.Text = view.Title;
        SummaryDetailText.Text = view.Kind == NetworkMonitorIndicatorKind.Off
            ? "Background health checks are not running, so no current health is shown. Run diagnostics on the Network health page to check now."
            : view.Detail;
        SummaryLastCheckText.Text = view.LastCheck;
        SummaryLastCheckText.Visibility = view.Kind == NetworkMonitorIndicatorKind.Off && view.Rows.Count == 0
            ? Visibility.Collapsed : Visibility.Visible;
        NetworkMonitorDots.RenderRows(SummaryRawPanel, SummaryRawRows, view.Rows, "NetworkSummaryRawResult");
    }

    internal void ShowIncidentSummary(string summary, string? storageMessage)
    {
        SummaryIncidentText.Text = summary;
        SummaryIncidentStorageText.Text = storageMessage ?? "";
        SummaryIncidentStorageText.Visibility = storageMessage is null ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void ShowLocalNetwork(LanNetwork? network)
    {
        MachineAddressText.Text = network?.LocalAddress.ToString() ?? "No active IPv4 interface";
        LanAddressText.Text = network?.Cidr ?? "Unavailable";
        if (network is null)
        {
            SubnetSizeText.Text = "Unavailable";
            SubnetMaskText.Text = "Masked bits: unavailable";
            SubnetAddressCountText.Text = "Unavailable";
            SubnetScopeText.Text = "Unavailable";
            return;
        }

        var subnet = SubnetDescriptionFormatter.Format(network.LocalAddress, network.PrefixLength);
        SubnetSizeText.Text = subnet.Size;
        SubnetMaskText.Text = subnet.Mask;
        SubnetAddressCountText.Text = subnet.AddressCount;
        SubnetScopeText.Text = subnet.Scope;
    }

    internal void ShowPublicIdentity(PublicNetworkIdentity? identity)
    {
        PublicAddressText.Text = identity?.PublicAddress.ToString() ?? "Unavailable";
        IspNameText.Text = identity?.IspName ?? "Unavailable";
        LocationText.Text = identity?.LocationText ?? PublicNetworkIdentity.UnknownLocation;
    }

    internal void ShowLogo(ImageSource? source)
    {
        IspLogoImage.Source = source;
        IspLogoImage.Visibility = source is null ? Visibility.Collapsed : Visibility.Visible;
        IspLogoFallback.Visibility = source is null ? Visibility.Visible : Visibility.Collapsed;
    }
}
