using FingVibe.Core.Models;
using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace FingVibe.App.Views;

public enum RoomMapOrigin
{
    PeopleRooms,
    Tools
}

public sealed partial class RoomMapPageView : UserControl
{
    private DeviceInventoryData _data = DeviceInventoryData.Empty;
    private LanNetwork? _network;
    private string? _networkId;
    private string? _networkError;
    private double _renderWidth;
    private RoomMapNavigationState? _returnState;
    private readonly Dictionary<string, RoomMapNavigationTarget> _navigationTargets =
        new(StringComparer.Ordinal);
    private readonly Windows.UI.ViewManagement.UISettings _uiSettings = new();
    private string[] _brushThemes = ["Light"];
    private bool _highContrast;
    private Canvas? _exportCanvas;
    private Canvas DrawingCanvas => _exportCanvas ?? RoomMapCanvas;

    public RoomMapPageView()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) =>
        {
            _renderWidth = 0;
            Render();
        };
        // Text scale changes arrive off the UI thread; relayout so enlarged labels keep their room space.
        _uiSettings.TextScaleFactorChanged += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            _renderWidth = 0;
            Render();
        });
        Loaded += (_, _) => Render();
    }

    public event RoutedEventHandler? BackToRoomsRequested;
    public event EventHandler<string>? DeviceRequested;
    public event EventHandler<Guid>? RoomRequested;
    public event EventHandler? ExportRequested;

    private void ExportButton_Click(object sender, RoutedEventArgs e) =>
        ExportRequested?.Invoke(this, EventArgs.Empty);

    internal async Task ShowExportDialogAsync(Microsoft.UI.WindowId windowId)
    {
        if (_network is null)
            throw new InvalidOperationException("Choose a network before exporting its Room map.");
        var snapshot = RoomMapExportSnapshot.Create(
            _data, _network, _networkId, RoomMapOnlineOnlySwitch.IsOn);
        await RoomMapExportDialog.ShowAsync(
            XamlRoot, windowId, snapshot, Math.Max(720, _renderWidth),
            _uiSettings.TextScaleFactor, CreateExportCanvas);
    }

    private Canvas CreateExportCanvas(RoomMapLayout layout, ElementTheme theme)
    {
        var canvas = new Canvas
        {
            Width = layout.Width, Height = layout.Height,
            RequestedTheme = theme, IsHitTestVisible = false
        };
        var previousThemes = _brushThemes;
        var previousHighContrast = _highContrast;
        try
        {
            _exportCanvas = canvas;
            _brushThemes = theme == ElementTheme.Dark ? ["Dark", "Default"] : ["Light"];
            _highContrast = false;
            PaintMap(layout, false);
        }
        finally
        {
            _exportCanvas = null;
            _brushThemes = previousThemes;
            _highContrast = previousHighContrast;
        }
        return canvas;
    }

    // Panels have no automation peer, so expose the page itself as the RoomMapPage pane.
    protected override AutomationPeer OnCreateAutomationPeer() => new RoomMapPagePeer(this);

    private sealed class RoomMapPagePeer(RoomMapPageView owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;
        protected override string GetClassNameCore() => nameof(RoomMapPageView);
    }

    internal void Show(
        DeviceInventoryData data,
        LanNetwork? network,
        string? networkId,
        string? networkError)
    {
        _data = data;
        _network = network;
        _networkId = networkId;
        _networkError = networkError;
        _renderWidth = 0;
        Render();
    }

    internal void ResetScroll()
    {
        _returnState = null;
        RoomMapScroll.ChangeView(0, 0, null);
        _renderWidth = 0;
        Render();
    }

    internal void RefreshAppearance()
    {
        _renderWidth = 0;
        Render();
    }

    internal void SetBackDestination(RoomMapOrigin origin)
    {
        // The shared Back control keeps its visible text, accessible name and tooltip on this origin-aware destination.
        RoomMapBackButton.Destination = origin switch
        {
            RoomMapOrigin.Tools => "Tools",
            _ => "Rooms"
        };
        RoomMapBackButton.UpdateLayout();
    }

    private void BackToRoomsButton_Click(object sender, RoutedEventArgs e) =>
        BackToRoomsRequested?.Invoke(this, e);

    private void OnlineOnlySwitch_Toggled(object sender, RoutedEventArgs e)
    {
        _renderWidth = 0;
        Render();
    }

    internal void RestoreNavigation()
    {
        if (_returnState is not { } state)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            RoomMapCanvas.UpdateLayout();
            RoomMapScroll.ChangeView(state.HorizontalOffset, state.VerticalOffset, null, disableAnimation: true);
            var target = NavigationTarget(state);
            target?.Control.Focus(FocusState.Programmatic);
            target?.Control.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
        });
    }

    internal void SetNavigationError(string message)
    {
        RoomMapErrorText.Text = message;
        RoomMapErrorText.Visibility = Visibility.Visible;
    }

    private void RoomMapPage_SizeChanged(object sender, SizeChangedEventArgs e) =>
        Render();

    private double AvailableMapWidth()
    {
        var padding = RoomMapScroll.Padding;
        var border = RoomMapScroll.BorderThickness;
        var contentWidth = RoomMapScroll.ActualWidth - padding.Left - padding.Right - border.Left - border.Right;
        var viewportWidth = RoomMapScroll.ViewportWidth;
        return Math.Max(720, Math.Floor(viewportWidth > 0 ? Math.Min(contentWidth, viewportWidth) : contentWidth));
    }

    private void RoomMapScroll_LayoutUpdated(object? sender, object e)
    {
        if (IsLoaded && _network is not null && Math.Abs(AvailableMapWidth() - _renderWidth) >= 1)
            Render();
    }

    private void UpdateHeaderLayout()
    {
        RoomMapActions.Orientation = Orientation.Horizontal;
        RoomMapActions.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        RoomMapHeadingRow.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        if (RoomMapActions.DesiredSize.Width > RoomMapPage.ActualWidth)
            RoomMapActions.Orientation = Orientation.Vertical;
        var separateActions = RoomMapPage.ActualWidth < RoomMapActions.DesiredSize.Width
            + RoomMapHeadingRow.DesiredSize.Width + 12;
        Grid.SetColumnSpan(RoomMapHeadingRow, separateActions ? 2 : 1);
        Grid.SetRow(RoomMapActions, separateActions ? 1 : 0);
        Grid.SetColumn(RoomMapActions, separateActions ? 0 : 1);
        Grid.SetColumnSpan(RoomMapActions, separateActions ? 2 : 1);
        RoomMapActions.HorizontalAlignment = separateActions ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        RoomMapActions.Margin = new Thickness(0, separateActions ? 8 : 0, 0, 0);
        RoomMapSummaryRow.Orientation = Orientation.Horizontal;
        RoomMapSummaryRow.Spacing = 16;
        RoomMapSummaryRow.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        var fitsSummary = RoomMapSummaryRow.DesiredSize.Width <= RoomMapPage.ActualWidth;
        RoomMapSummaryRow.Orientation = fitsSummary ? Orientation.Horizontal : Orientation.Vertical;
        RoomMapSummaryRow.Spacing = fitsSummary ? 16 : 2;
    }

    private void Render()
    {
        if (!IsLoaded)
        {
            return;
        }

        _highContrast = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
        _brushThemes = _highContrast
            ? ["HighContrast"]
            : ActualTheme == ElementTheme.Dark ? ["Dark", "Default"] : ["Light"];
        RoomMapOnlineOnlySwitch.IsEnabled = _network is not null;
        RoomMapExportButton.IsEnabled = _network is not null && string.IsNullOrEmpty(_networkError);
        if (_network is null)
        {
            RoomMapNetworkText.Text = "No active IPv4 network";
            RoomMapSummaryText.Text = "Select a network to show its saved room assignments and scan evidence.";
            RoomMapUnassignedSummaryText.Text = "No room assigned · unavailable";
            AutomationProperties.SetName(RoomMapUnassignedSummaryText, "No room assigned, unavailable");
            RoomMapErrorText.Visibility = Visibility.Collapsed;
            RoomMapScroll.Visibility = Visibility.Collapsed;
            RoomMapEmptyState.Visibility = Visibility.Visible;
            RoomMapEmptyText.Text = "No network to map";
            RoomMapCanvas.Children.Clear();
            _navigationTargets.Clear();
            UpdateHeaderLayout();
            return;
        }

        var availableWidth = AvailableMapWidth();
        if (Math.Abs(availableWidth - _renderWidth) < 1 && RoomMapCanvas.Children.Count > 0)
        {
            UpdateHeaderLayout();
            return;
        }
        _renderWidth = availableWidth;
        var previousViewport = new RoomMapViewportState(
            RoomMapScroll.HorizontalOffset,
            RoomMapScroll.VerticalOffset,
            FocusedNavigationId());
        var preserveViewport = _navigationTargets.Count > 0;

        var projection = RoomMapProjection.Create(_data, _network, _networkId);
        var layout = RoomMapLayout.Create(projection, availableWidth, _uiSettings.TextScaleFactor);
        var deviceCount = projection.Devices.Count;
        var roomCount = projection.Rooms.Count(room => room.Id is not null);
        var onlineCount = projection.Devices.Count(device => device.Status == RoomMapDeviceStatus.Online);
        var onlyOnline = RoomMapOnlineOnlySwitch.IsOn;
        RoomMapNetworkText.Text = projection.NetworkLabel;
        RoomMapSummaryText.Text = onlyOnline
            ? $"{roomCount} {(roomCount == 1 ? "saved room" : "saved rooms")} · "
                + $"{onlineCount} of {deviceCount} {(deviceCount == 1 ? "device" : "devices")} shown online"
            : $"{roomCount} {(roomCount == 1 ? "saved room" : "saved rooms")} · "
                + $"{deviceCount} {(deviceCount == 1 ? "device" : "devices")} · {onlineCount} online";
        var visibleUnassignedCount = onlyOnline
            ? projection.UnassignedDevices.Count(device => device.Status == RoomMapDeviceStatus.Online)
            : projection.UnassignedDevices.Count;
        RoomMapUnassignedSummaryText.Text =
            $"No room assigned · {visibleUnassignedCount} "
            + (onlyOnline ? "online " : string.Empty)
            + $"{(visibleUnassignedCount == 1 ? "device" : "devices")}"
            + (onlyOnline && visibleUnassignedCount != projection.UnassignedDevices.Count
                ? $" of {projection.UnassignedDevices.Count} shown"
                : string.Empty);
        AutomationProperties.SetName(
            RoomMapUnassignedSummaryText,
            $"No room assigned, {visibleUnassignedCount} devices shown");
        UpdateHeaderLayout();
        RoomMapErrorText.Text = _networkError ?? string.Empty;
        RoomMapErrorText.Visibility = string.IsNullOrWhiteSpace(_networkError)
            ? Visibility.Collapsed
            : Visibility.Visible;
        RoomMapEmptyState.Visibility = Visibility.Collapsed;
        RoomMapScroll.Visibility = Visibility.Visible;
        RoomMapCanvas.Width = layout.Width;
        RoomMapCanvas.Height = layout.Height;
        RoomMapCanvas.Children.Clear();
        _navigationTargets.Clear();

        PaintMap(layout, onlyOnline);
        if (preserveViewport)
        {
            RestoreViewport(previousViewport);
        }
    }

    private void PaintMap(RoomMapLayout layout, bool onlyOnline)
    {
        var onlineDeviceIds = layout.Projection.Devices
            .Where(device => device.Status == RoomMapDeviceStatus.Online)
            .Select(device => device.IdentityKey).ToHashSet(StringComparer.Ordinal);
        var visibleUnassignedCount = layout.Projection.UnassignedDevices.Count(
            device => !onlyOnline || device.Status == RoomMapDeviceStatus.Online);
        AddConnections(layout.Connections.Where(connection => connection.Kind != RoomMapConnectionKind.RootRouter),
            onlyOnline, onlineDeviceIds, visibleUnassignedCount);
        foreach (var room in layout.Rooms)
        {
            AddRoom(room);
            if (room.IsRoot)
            {
                AddConnections(layout.Connections.Where(connection => connection.Kind == RoomMapConnectionKind.RootRouter),
                    onlyOnline, onlineDeviceIds, visibleUnassignedCount);
            }
            foreach (var device in room.Devices)
            {
                AddDevice(device, onlyOnline);
            }
            foreach (var anchor in room.Anchors)
            {
                AddAnchor(anchor, onlyOnline, onlineDeviceIds);
            }
        }

        AddRootLink(layout);
        AddGlobe(layout.GlobeBounds);
        AddUnassignedStrip(layout, onlyOnline);
    }

    private void AddRoom(RoomMapRoomPlacement room)
    {
        var header = new StackPanel { Spacing = 2, Padding = new Thickness(12, 9, 12, 7) };
        var titleRow = new Grid { ColumnSpacing = 7 };
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var roomIcon = new RoomIcon
        {
            IconId = room.IconId,
            Foreground = Brush("TextFillColorPrimaryBrush"),
            FontSize = 16,
            IsHitTestVisible = false
        };
        titleRow.Children.Add(roomIcon);
        FrameworkElement roomName;
        if (_exportCanvas is null && room.Id is { } roomId)
        {
            var openRoom = new HyperlinkButton
            {
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = new TextBlock
                {
                    Text = room.Name,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    MaxLines = 2,
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            AutomationProperties.SetAutomationId(openRoom, $"RoomMapOpenRoom-{roomId:D}");
            AutomationProperties.SetName(openRoom, $"Open {room.Name} room details");
            openRoom.Click += (_, _) =>
            {
                CaptureNavigationState($"RoomMapOpenRoom-{roomId:D}", roomId);
                RoomRequested?.Invoke(this, roomId);
            };
            roomName = openRoom;
        }
        else
        {
            roomName = new TextBlock
            {
                Text = room.Name,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
        }
        Grid.SetColumn(roomName, 1);
        titleRow.Children.Add(roomName);
        if (room.IsRoot)
        {
            var root = new TextBlock
            {
                Text = "Root",
                FontSize = 11,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = Brush("AccentTextFillColorPrimaryBrush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(root, 2);
            titleRow.Children.Add(root);
        }
        header.Children.Add(titleRow);
        header.Children.Add(new TextBlock
        {
            Text = room.IsPlaceholder
                ? room.PlaceholderText
                : $"{room.ShortName} · {room.DeviceCount} "
                    + $"{(room.DeviceCount == 1 ? "device" : "devices")} · {room.OnlineCount} online",
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("TextFillColorSecondaryBrush")
        });
        if (room.IsLocalRoom)
        {
            header.Children.Add(new TextBlock
            {
                Text = "Your device is here",
                FontSize = 11,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = Brush("AccentTextFillColorPrimaryBrush")
            });
        }

        var card = new ListViewItem
        {
            Content = header,
            Width = room.Bounds.Width,
            Height = room.Bounds.Height,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Top,
            Padding = new Thickness(0),
            Background = Brush("CardBackgroundFillColorDefaultBrush"),
            BorderBrush = room.IsLocalRoom || room.IsRoot
                ? Brush("AccentFillColorDefaultBrush")
                : Brush("ControlStrongStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(10),
            UseSystemFocusVisuals = true,
            IsTabStop = _exportCanvas is null
        };
        if (!_highContrast && _exportCanvas is null)
        {
            var shadow = new ThemeShadow();
            shadow.Receivers.Add(RoomMapCanvas);
            card.Shadow = shadow;
            card.Translation = new Vector3(0, 0, 12);
        }
        var roomAutomationId = room.Id is { } roomCardId
            ? $"RoomMapRoom-{roomCardId:D}"
            : "RoomMapRootPlaceholder";
        AutomationProperties.SetAutomationId(card, roomAutomationId);
        AutomationProperties.SetName(card,
            room.IsPlaceholder
                ? $"{room.Name}. {room.PlaceholderText}"
                : $"{room.Name}, {room.DeviceCount} devices, {room.OnlineCount} online"
                    + (room.IsRoot ? ", root room" : string.Empty)
                    + (room.IsLocalRoom ? ", your device is here" : string.Empty));
        AutomationProperties.SetLocalizedControlType(card, "room");
        Canvas.SetLeft(card, room.Bounds.X);
        Canvas.SetTop(card, room.Bounds.Y);
        DrawingCanvas.Children.Add(card);
        RegisterNavigationTarget(roomAutomationId, card, room.Id, room.Bounds);
        if (roomName is Control roomNameControl && room.Id is not null)
        {
            RegisterNavigationTarget(
                AutomationProperties.GetAutomationId(roomNameControl),
                roomNameControl,
                room.Id,
                room.Bounds);
        }
    }

    private void AddDevice(RoomMapDevicePlacement placement, bool onlyOnline)
    {
        var device = placement.Device;
        if (onlyOnline && device.Status != RoomMapDeviceStatus.Online)
        {
            return;
        }
        var foreground = device.Status switch
        {
            RoomMapDeviceStatus.Online => Brush("ScannerOnlineForegroundBrush"),
            RoomMapDeviceStatus.Offline => Brush("ScannerOfflineForegroundBrush"),
            _ => Brush("ScannerImportedForegroundBrush")
        };
        var tileContent = new Grid
        {
            ColumnSpacing = 6,
            RowSpacing = 0
        };
        tileContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tileContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var artwork = DeviceIconCatalog.Resolve(device.Icon, id: device.IconId, virtualDevice: device.IsVirtualIdentity);
        var icon = new FontIcon
        {
            Glyph = artwork.Glyph,
            FontFamily = DeviceIconFonts.Family(artwork.FontFamily),
            FontSize = 18,
            Foreground = foreground,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        var icons = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        icons.Children.Add(icon);
        if (device.Status != RoomMapDeviceStatus.Online)
        {
            var statusIcon = new FontIcon
            {
                Glyph = device.Status == RoomMapDeviceStatus.Offline ? "\uE711" : "\uE897",
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 10,
                Foreground = foreground,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            AutomationProperties.SetAccessibilityView(statusIcon, AccessibilityView.Raw);
            icons.Children.Add(statusIcon);
        }
        Grid.SetColumn(icons, 0);
        var text = new TextBlock
        {
            Text = device.Name,
            FontFamily = new FontFamily("Segoe UI Emoji"),
            FontSize = 11,
            FontWeight = device.Status == RoomMapDeviceStatus.Online
                ? Microsoft.UI.Text.FontWeights.SemiBold
                : Microsoft.UI.Text.FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = foreground,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAutomationId(text, $"RoomMapDeviceName-{device.IdentityKey}");
        Grid.SetColumn(text, 1);
        tileContent.Children.Add(icons);
        tileContent.Children.Add(text);

        var tile = new Button
        {
            Content = tileContent,
            Width = placement.Bounds.Width,
            Height = placement.Bounds.Height,
            Padding = new Thickness(7, 4, 7, 4),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = device.Status switch
            {
                RoomMapDeviceStatus.Online => Brush("ScannerOnlineBackgroundBrush"),
                RoomMapDeviceStatus.Offline => Brush("ScannerOfflineBackgroundBrush"),
                _ => Brush("ScannerImportedBackgroundBrush")
            },
            BorderBrush = device.IsLocal
                ? Brush("AccentFillColorDefaultBrush")
                : Brush("ScannerCardBorderBrush"),
            BorderThickness = new Thickness(device.IsLocal ? 2 : 1),
            CornerRadius = new CornerRadius(7),
            UseSystemFocusVisuals = true,
            IsTabStop = _exportCanvas is null
        };
        var automationId = $"RoomMapDevice-{device.IdentityKey}";
        AutomationProperties.SetAutomationId(tile, automationId);
        AutomationProperties.SetName(tile, device.AccessibleName + (device.IsLocal ? ", your device" : string.Empty));
        AutomationProperties.SetHelpText(tile, $"{device.Type.Label()} · {device.Address}");
        AutomationProperties.SetLocalizedControlType(tile, "device");
        ToolTipService.SetToolTip(tile, $"{device.Name}\n{device.Type.Label()} · {device.Address}\n{device.StatusText}");
        tile.Click += (_, _) =>
        {
            CaptureNavigationState(automationId, device.RoomId);
            DeviceRequested?.Invoke(this, device.IdentityKey);
        };
        Canvas.SetLeft(tile, placement.Bounds.X);
        Canvas.SetTop(tile, placement.Bounds.Y);
        DrawingCanvas.Children.Add(tile);
        RegisterNavigationTarget(automationId, tile, device.RoomId, placement.Bounds);
    }

    private void AddAnchor(
        RoomMapAnchorPlacement anchor,
        bool onlyOnline,
        IReadOnlySet<string> onlineDeviceIds)
    {
        if (onlyOnline && anchor.DeviceIdentity is { } identity && !onlineDeviceIds.Contains(identity))
        {
            return;
        }

        var marker = new Ellipse
        {
            Width = anchor.Bounds.Width,
            Height = anchor.Bounds.Height,
            Fill = Brush("CardBackgroundFillColorDefaultBrush"),
            Stroke = Brush("AccentFillColorDefaultBrush"),
            StrokeThickness = 2,
            IsHitTestVisible = false
        };
        AutomationProperties.SetAccessibilityView(marker, AccessibilityView.Raw);
        Canvas.SetLeft(marker, anchor.Bounds.X);
        Canvas.SetTop(marker, anchor.Bounds.Y);
        DrawingCanvas.Children.Add(marker);
    }

    private void AddConnections(
        IEnumerable<RoomMapConnection> connections,
        bool onlyOnline,
        IReadOnlySet<string> onlineDeviceIds,
        int visibleUnassignedCount)
    {
        foreach (var (connection, index) in connections.Select((connection, index) => (connection, index)))
        {
            if (connection.Points.Count < 2)
            {
                continue;
            }
            if (onlyOnline && connection.Kind switch
            {
                RoomMapConnectionKind.Router => !onlineDeviceIds.Contains(connection.SourceId),
                RoomMapConnectionKind.RootRouter =>
                    !onlineDeviceIds.Contains(connection.SourceId) ||
                    !onlineDeviceIds.Contains(connection.TargetId),
                RoomMapConnectionKind.Unassigned => visibleUnassignedCount == 0,
                _ => false
            })
            {
                continue;
            }

            var figure = new PathFigure
            {
                StartPoint = new Windows.Foundation.Point(connection.Points[0].X, connection.Points[0].Y)
            };
            AddRoundedConnectionSegments(figure, connection.Points);
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            var path = new Microsoft.UI.Xaml.Shapes.Path
            {
                Data = geometry,
                Stroke = Brush("TextFillColorSecondaryBrush"),
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                IsHitTestVisible = false
            };
            if (connection.IsDashed)
            {
                path.StrokeDashArray = new DoubleCollection { 5, 4 };
                path.Opacity = 0.75;
            }
            AutomationProperties.SetAutomationId(
                path, $"RoomMapConnection-{connection.Kind}-{index}");
            AutomationProperties.SetAccessibilityView(path, AccessibilityView.Raw);
            DrawingCanvas.Children.Add(path);
        }
    }

    private static void AddRoundedConnectionSegments(
        PathFigure figure,
        IReadOnlyList<RoomMapPoint> points)
    {
        for (var index = 1; index < points.Count - 1; index++)
        {
            var previous = points[index - 1];
            var corner = points[index];
            var next = points[index + 1];
            var incomingX = corner.X - previous.X;
            var incomingY = corner.Y - previous.Y;
            var outgoingX = next.X - corner.X;
            var outgoingY = next.Y - corner.Y;
            var incomingLength = Math.Sqrt(incomingX * incomingX + incomingY * incomingY);
            var outgoingLength = Math.Sqrt(outgoingX * outgoingX + outgoingY * outgoingY);
            if (incomingLength < 0.001 || outgoingLength < 0.001 ||
                Math.Abs(incomingX * outgoingX + incomingY * outgoingY) > 0.001)
            {
                figure.Segments.Add(new LineSegment
                {
                    Point = new Windows.Foundation.Point(corner.X, corner.Y)
                });
                continue;
            }

            var radius = Math.Min(8, Math.Min(incomingLength / 2, outgoingLength / 2));
            var entry = new Windows.Foundation.Point(
                corner.X - incomingX / incomingLength * radius,
                corner.Y - incomingY / incomingLength * radius);
            var exit = new Windows.Foundation.Point(
                corner.X + outgoingX / outgoingLength * radius,
                corner.Y + outgoingY / outgoingLength * radius);
            figure.Segments.Add(new LineSegment { Point = entry });
            figure.Segments.Add(new QuadraticBezierSegment
            {
                Point1 = new Windows.Foundation.Point(corner.X, corner.Y),
                Point2 = exit
            });
        }

        var end = points[^1];
        figure.Segments.Add(new LineSegment
        {
            Point = new Windows.Foundation.Point(end.X, end.Y)
        });
    }

    private void AddRootLink(RoomMapLayout layout)
    {
        DrawingCanvas.Children.Add(new Line
        {
            X1 = layout.RootLinkX,
            X2 = layout.RootLinkX,
            Y1 = layout.RootLinkStartY,
            Y2 = layout.RootLinkEndY,
            Stroke = Brush("TextFillColorSecondaryBrush"),
            StrokeThickness = 2,
            IsHitTestVisible = false
        });
    }

    private void AddGlobe(RoomMapBounds bounds)
    {
        var content = new StackPanel { Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center };
        var globeIcon = new FontIcon
        {
            Glyph = "\uE774",
            FontSize = 34,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        AutomationProperties.SetAccessibilityView(globeIcon, AccessibilityView.Raw);
        content.Children.Add(globeIcon);
        content.Children.Add(new TextBlock
        {
            Text = "Internet",
            FontSize = 11,
            TextAlignment = TextAlignment.Center
        });
        var globe = new ListViewItem
        {
            Content = content,
            Width = bounds.Width,
            Height = bounds.Height,
            Padding = new Thickness(6),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = Brush("CardBackgroundFillColorDefaultBrush"),
            BorderBrush = Brush("ScannerCardBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(36),
            UseSystemFocusVisuals = true,
            IsTabStop = _exportCanvas is null
        };
        AutomationProperties.SetAutomationId(globe, "RoomMapInternet");
        AutomationProperties.SetName(globe, "Internet connection anchor");
        AutomationProperties.SetHelpText(globe, "Conceptual anchor; this does not verify Internet access.");
        Canvas.SetLeft(globe, bounds.X);
        Canvas.SetTop(globe, bounds.Y);
        DrawingCanvas.Children.Add(globe);
    }

    private void AddUnassignedStrip(RoomMapLayout layout, bool onlyOnline)
    {
        var visibleDeviceCount = onlyOnline
            ? layout.UnassignedDevices.Count(device =>
                device.Device.Status == RoomMapDeviceStatus.Online)
            : layout.UnassignedDevices.Count;
        var strip = new ListViewItem
        {
            Width = layout.UnassignedBounds.Width,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Top,
            UseSystemFocusVisuals = true,
            IsTabStop = _exportCanvas is null
        };
        var header = new StackPanel { Padding = new Thickness(14, 8, 14, 6), Spacing = 2 };
        header.Children.Add(new TextBlock
        {
            Text = "No room assigned",
            FontSize = 16,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        header.Children.Add(new TextBlock
        {
            Text = visibleDeviceCount == 0 && layout.UnassignedDevices.Count > 0 && onlyOnline
                ? "No online devices. Turn off Only online to show every unassigned device."
                : layout.UnassignedDevices.Count == 0
                ? "No other mapped devices are without a saved room."
                : "These devices remain on the selected network but have no saved room assignment.",
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush("TextFillColorSecondaryBrush")
        });
        strip.Content = header;
        AutomationProperties.SetAutomationId(strip, "RoomMapUnassigned");
        AutomationProperties.SetName(strip,
            $"No room assigned, {visibleDeviceCount} devices shown");
        AutomationProperties.SetLocalizedControlType(strip, "unassigned devices");
        Canvas.SetLeft(strip, layout.UnassignedBounds.X);
        Canvas.SetTop(strip, layout.UnassignedBounds.Y);
        DrawingCanvas.Children.Add(strip);
        foreach (var group in layout.UnassignedGroups)
        {
            var visibleCount = onlyOnline
                ? group.Devices.Count(device => device.Device.Status == RoomMapDeviceStatus.Online)
                : group.Devices.Count;
            var groupHeader = new StackPanel
            {
                Spacing = 2,
                Width = group.Bounds.Width - 28,
                Margin = new Thickness(14, 8, 14, 6)
            };
            var title = new TextBlock
            {
                Text = $"{group.Name} · {visibleCount} {(visibleCount == 1 ? "device" : "devices")}"
                    + (onlyOnline ? $" of {group.Devices.Count} shown online" : string.Empty),
                FontSize = 14,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            AutomationProperties.SetAutomationId(title,
                group.IsPersonal ? "RoomMapPersonalDevices" : "RoomMapNonPersonalDevices");
            AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level3);
            groupHeader.Children.Add(title);
            groupHeader.Children.Add(new TextBlock
            {
                Text = group.Devices.Count == 0
                    ? "No devices in this group."
                    : visibleCount == 0
                        ? "No online devices in this group. Turn off Only online to show them."
                        : group.IsPersonal
                            ? "Assigned to a person; this does not establish presence or usage."
                            : "No person assigned; this does not describe device usage.",
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("TextFillColorSecondaryBrush")
            });
            var groupContainer = new ListViewItem
            {
                Width = group.Bounds.Width,
                Height = group.Bounds.Height,
                Padding = new Thickness(0),
                Background = Brush("ControlFillColorSecondaryBrush"),
                BorderBrush = Brush("ScannerCardBorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Top,
                IsTabStop = false,
                Content = groupHeader
            };
            AutomationProperties.SetAutomationId(groupContainer,
                group.IsPersonal ? "RoomMapPersonalContainer" : "RoomMapNonPersonalContainer");
            AutomationProperties.SetName(groupContainer, group.Name);
            AutomationProperties.SetLocalizedControlType(groupContainer, "device group");
            Canvas.SetLeft(groupContainer, group.Bounds.X);
            Canvas.SetTop(groupContainer, group.Bounds.Y);
            DrawingCanvas.Children.Add(groupContainer);
            foreach (var device in group.Devices)
            {
                AddDevice(device, onlyOnline);
            }
        }
    }

    // Application.Resources[key] resolves the application's theme, but the user's theme is applied as a
    // RequestedTheme on the window content, so code-built map elements look up this page's actual theme.
    private Brush Brush(string key) =>
        ThemeBrush(Application.Current.Resources, key, _brushThemes)
            ?? Application.Current.Resources[key] as Brush
            ?? throw new InvalidOperationException($"Required Room map brush '{key}' is unavailable.");

    private static Brush? ThemeBrush(ResourceDictionary dictionary, string key, string[] themes)
    {
        foreach (var theme in themes)
        {
            if (dictionary.ThemeDictionaries.TryGetValue(theme, out var themed) &&
                themed is ResourceDictionary resources &&
                resources.TryGetValue(key, out var value) &&
                value is Brush brush)
            {
                return brush;
            }
        }
        foreach (var merged in dictionary.MergedDictionaries)
        {
            if (ThemeBrush(merged, key, themes) is { } brush)
            {
                return brush;
            }
        }
        return null;
    }

    private void CaptureNavigationState(string focusId, Guid? roomId)
    {
        var target = _navigationTargets.GetValueOrDefault(focusId);
        _returnState = new(
            focusId,
            roomId,
            RoomMapScroll.HorizontalOffset,
            RoomMapScroll.VerticalOffset,
            target?.X ?? 0,
            target?.Y ?? 0);
    }

    private void RegisterNavigationTarget(
        string automationId,
        Control control,
        Guid? roomId,
        RoomMapBounds bounds)
    {
        if (_exportCanvas is not null) return;
        _navigationTargets[automationId] = new(
            control,
            roomId,
            bounds.CenterX,
            bounds.CenterY);
    }

    private string? FocusedNavigationId()
    {
        if (Visibility != Visibility.Visible || FocusManager.GetFocusedElement(XamlRoot) is not FrameworkElement focused)
        {
            return null;
        }

        var automationId = AutomationProperties.GetAutomationId(focused);
        return automationId is not null && _navigationTargets.ContainsKey(automationId)
            ? automationId
            : null;
    }

    private void RestoreViewport(RoomMapViewportState viewport)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            RoomMapCanvas.UpdateLayout();
            RoomMapScroll.ChangeView(
                viewport.HorizontalOffset, viewport.VerticalOffset, null, disableAnimation: true);
            if (viewport.FocusId is not null &&
                _navigationTargets.GetValueOrDefault(viewport.FocusId) is { } target)
            {
                target.Control.Focus(FocusState.Programmatic);
                target.Control.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
            }
        });
    }

    private RoomMapNavigationTarget? NavigationTarget(RoomMapNavigationState state)
    {
        if (_navigationTargets.GetValueOrDefault(state.FocusId) is { } exact)
        {
            return exact;
        }

        var candidates = _navigationTargets.Values.Where(target =>
            state.RoomId is not null && target.RoomId == state.RoomId);
        return (candidates.Any() ? candidates : _navigationTargets.Values)
            .OrderBy(target => Math.Pow(target.X - state.X, 2) + Math.Pow(target.Y - state.Y, 2))
            .FirstOrDefault();
    }

    private sealed record RoomMapViewportState(
        double HorizontalOffset,
        double VerticalOffset,
        string? FocusId);

    private sealed record RoomMapNavigationState(
        string FocusId,
        Guid? RoomId,
        double HorizontalOffset,
        double VerticalOffset,
        double X,
        double Y);

    private sealed record RoomMapNavigationTarget(
        Control Control,
        Guid? RoomId,
        double X,
        double Y);
}
