using FingVibe.Core.Models;
using FingVibe.Core.Networking;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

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

    // Local and internet details sit side by side, and stack when each column would be too narrow for its values.
    private void ConnectionDetails_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var stacked = e.NewSize.Width < 720;
        Grid.SetRow(InternetDetails, stacked ? 1 : 0);
        Grid.SetColumn(InternetDetails, stacked ? 0 : 1);
        Grid.SetColumnSpan(LocalDetails, stacked ? 2 : 1);
        Grid.SetColumnSpan(InternetDetails, stacked ? 2 : 1);
    }

    private void CopyValue_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string valueName } button || FindName(valueName) is not TextBlock value)
            return;
        var label = (AutomationProperties.GetName(button) ?? "").Replace("Copy ", "", StringComparison.Ordinal);
        var message = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 320 };
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        try
        {
            var data = new DataPackage();
            data.SetText(value.Text);
            Clipboard.SetContent(data);
            Clipboard.Flush();
            message.Text = $"{char.ToUpperInvariant(label[0])}{label[1..]} copied.";
        }
        catch (Exception exception) when (exception is System.Runtime.InteropServices.COMException
            or UnauthorizedAccessException or InvalidOperationException)
        {
            var detail = string.IsNullOrWhiteSpace(exception.Message)
                ? $"Clipboard unavailable (0x{exception.HResult:X8}). Try again."
                : exception.Message;
            message.Text = $"Could not copy {label}: {detail}";
        }
        new Flyout { Content = message }.ShowAt(button);
    }

    // Copy buttons stay hidden (Opacity 0, still focusable and in UIA) until the row is hovered or focused.
    private void ConnectionRow_PointerEntered(object sender, RoutedEventArgs e) => SetRowCopyVisible(sender, true);

    private void ConnectionRow_PointerExited(object sender, RoutedEventArgs e) => SetRowCopyVisible(sender, false);

    private static void SetRowCopyVisible(object sender, bool visible)
    {
        if (sender is not DependencyObject row || FindCopyButton(row) is not Button copy)
            return;
        copy.Opacity = visible || copy.FocusState != FocusState.Unfocused ? 1 : 0;
    }

    private static Button? FindCopyButton(DependencyObject parent)
    {
        for (var i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is Button button)
                return button;
            if (FindCopyButton(child) is Button nested)
                return nested;
        }
        return null;
    }

    // Copy is offered only for real values, never for placeholders such as Detecting... or Unavailable.
    private static void SetCopyable(TextBlock value, Button copy, string text, bool copyable)
    {
        value.Text = text;
        copy.IsEnabled = copyable && !string.IsNullOrWhiteSpace(text);
    }

    internal void ShowSummary(string summary) => NetworkIdentityText.Text = summary;

    internal void ShowNetworkMonitor(NetworkMonitorView view)
    {
        NetworkMonitorDots.Apply(SummaryStateDot, view.Kind);
        SummaryStateText.Text = view.Title;
        SummaryDetailText.Text = view.Kind == NetworkMonitorIndicatorKind.Off
            ? "Background checks are off. Run diagnostics to check now."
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
        SetCopyable(MachineAddressText, CopyMachineAddressButton,
            network?.LocalAddress.ToString() ?? "No active IPv4 interface", network is not null);
        SetCopyable(GatewayAddressText, CopyGatewayAddressButton,
            network?.GatewayAddress?.ToString() ?? "Unavailable", network?.GatewayAddress is not null);
        SetCopyable(LanAddressText, CopyLanAddressButton, network?.Cidr ?? "Unavailable", network is not null);
        if (network is null)
        {
            SubnetSummaryText.Text = "Unavailable";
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
        SubnetSummaryText.Text = $"{subnet.Scope} · /{network.PrefixLength} · {subnet.AddressCount}";
    }

    internal void ShowPublicIdentity(PublicNetworkIdentity? identity)
    {
        SetCopyable(PublicAddressText, CopyPublicAddressButton,
            identity?.PublicAddress.ToString() ?? "Unavailable", identity is not null);
        SetCopyable(IspNameText, CopyIspNameButton, identity?.IspName ?? "Unavailable", identity is not null);
        var location = identity?.LocationText ?? PublicNetworkIdentity.UnknownLocation;
        SetCopyable(LocationText, CopyLocationButton, location,
            identity is not null && location != PublicNetworkIdentity.UnknownLocation);
    }

    internal void ShowLogo(ImageSource? source)
    {
        IspLogoImage.Source = source;
        IspLogoImage.Visibility = source is null ? Visibility.Collapsed : Visibility.Visible;
        IspLogoFallback.Visibility = source is null ? Visibility.Visible : Visibility.Collapsed;
    }
}
