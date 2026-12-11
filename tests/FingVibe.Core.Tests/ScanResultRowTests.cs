using System.Net;
using System.Net.NetworkInformation;
using FingVibe.App;
using FingVibe.Core.Models;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class ScanResultRowTests
{
    [Fact]
    public void RecentSavedOnlineBadgeDoesNotEnableLiveProbesOrLatency()
    {
        var result = new ScanResult(IPAddress.Parse("192.0.2.1"), HostStatus.Alive, 3,
            TimeSpan.Zero, MacAddress: PhysicalAddress.Parse("001122334455"));
        var scan = new ScanSnapshot("192.0.2.0/24", DateTimeOffset.UtcNow, [result]) { NetworkId = "home" };
        var data = DeviceInventoryData.Empty.ObserveCompletedScan(scan.NetworkId, scan, historical: true);
        var row = Assert.Single(ScanResultRow.CreateInventoryRows(data));
        var changes = new List<string?>();
        row.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        Assert.True(row.IsStatusMuted);
        row.SetSavedStatusFreshness(scan);

        Assert.False(row.IsStatusMuted);
        Assert.True(row.IsHistorical);
        Assert.True(row.IsOnline);
        Assert.False(row.IsCurrentScanResponse);
        Assert.False(row.CanProbe);
        Assert.False(row.HasLatency);
        Assert.Contains("recent saved scan evidence", row.StatusContext);
        Assert.Contains(nameof(row.IsStatusMuted), changes);
        row.SetSavedStatusFreshness(null);
        Assert.True(row.IsStatusMuted);
    }

    [Fact]
    public void SavedFreshnessRequiresTheSameCompleteScanAndNetwork()
    {
        var result = new ScanResult(IPAddress.Parse("192.0.2.1"), HostStatus.Alive, 3,
            TimeSpan.Zero, MacAddress: PhysicalAddress.Parse("001122334455"));
        var scan = new ScanSnapshot("192.0.2.0/24", DateTimeOffset.UtcNow, [result]) { NetworkId = "home" };
        var data = DeviceInventoryData.Empty.ObserveCompletedScan(scan.NetworkId, scan, historical: true);
        var row = Assert.Single(ScanResultRow.CreateInventoryRows(data));
        foreach (var other in new[]
        {
            scan with { NetworkId = "other" },
            scan with { Subnet = "198.51.100.0/24" },
            scan with { CompletedAt = scan.CompletedAt.AddMinutes(1) },
            scan with { State = ScanCheckpointState.Incomplete }
        })
        {
            row.SetSavedStatusFreshness(other);
            Assert.True(row.IsStatusMuted);
        }

        var device = Assert.Single(data.Devices).Value;
        var offline = new ScanResultRow(device with
        {
            Observations = device.Observations.Select(item => item with { Present = false }).ToArray()
        }, 24);
        offline.SetSavedStatusFreshness(scan);
        Assert.True(offline.IsOffline);
        Assert.True(offline.IsStatusMuted);
        var imported = new ScanResultRow(device with { Observations = [] }, 24);
        imported.SetSavedStatusFreshness(scan);
        Assert.True(imported.IsFingOnly);
        Assert.False(imported.IsStatusMuted);
    }

    [Fact]
    public void RecentSavedUnkeyedResponseCanUseNormalColorWithoutBecomingLive()
    {
        var result = new ScanResult(IPAddress.Parse("192.0.2.1"), HostStatus.Alive, 3, TimeSpan.Zero);
        var scan = new ScanSnapshot("192.0.2.0/24", DateTimeOffset.UtcNow, [result]);
        var row = new ScanResultRow(result, 24, historical: true);
        row.SetSavedStatusFreshness(scan);
        Assert.False(row.IsStatusMuted);
        Assert.False(row.CanProbe);
        row.SetSavedStatusFreshness(scan with { Results = [] });
        Assert.True(row.IsStatusMuted);
    }

    [Fact]
    public void RecentSavedLinkedAndVirtualDevicesUseTheSameBadgeFreshness()
    {
        var first = new ScanResult(IPAddress.Parse("192.0.2.1"), HostStatus.Alive, 3,
            TimeSpan.Zero, MacAddress: PhysicalAddress.Parse("001122334455"));
        var second = first with { Address = IPAddress.Parse("192.0.2.2"), MacAddress = PhysicalAddress.Parse("001122334466") };
        var scan = new ScanSnapshot("192.0.2.0/24", DateTimeOffset.UtcNow, [first, second]) { NetworkId = "home" };
        var data = DeviceInventoryData.Empty.ObserveCompletedScan(scan.NetworkId, scan, historical: true);
        var linked = new LinkedDevice(Guid.NewGuid(),
            [new("001122334455", scan.CompletedAt), new("001122334466", scan.CompletedAt)],
            "Linked", new(), new("Linked", new()));
        var device = data.Devices["001122334455"];
        var slot = new PrivateVirtualDevice(Guid.NewGuid(), "home", scan.Subnet, "001122", 1, device.Mac,
            scan.CompletedAt, true, [new(device.Mac, Assert.Single(device.Observations), true)]);
        foreach (var row in new[]
        {
            ScanResultRow.ForLinkedDevice(linked, data with { LinkedDevices = [linked] }),
            new ScanResultRow(slot, data, 24)
        })
        {
            Assert.True(row.IsStatusMuted);
            row.SetSavedStatusFreshness(scan);
            Assert.False(row.IsStatusMuted);
            Assert.False(row.CanProbe);
            row.SetSavedStatusFreshness(null);
            Assert.True(row.IsStatusMuted);
        }
    }

    [Fact]
    public void IndependentArtworkSurvivesTypeChangesAndUnknownIdsRemainSaved()
    {
        var row = new ScanResultRow(new ScanResult(IPAddress.Parse("192.0.2.1"),
            HostStatus.Alive, null, TimeSpan.Zero), 24);
        row.SetClassificationOverride(new(Type: DeviceType.SmartPlug) { IconId = "fa-solid:bolt" });
        Assert.Equal("Bolt", row.IconText);
        Assert.Equal(DeviceIconCatalog.AwesomeFont, row.IconFontFamily);
        row.SetClassificationOverride(row.ClassificationOverride! with { Type = DeviceType.Laptop });
        Assert.Equal(DeviceType.Laptop, row.Type);
        Assert.Equal("Bolt", row.IconText);
        row.SetClassificationOverride(row.ClassificationOverride! with { IconId = null });
        Assert.Equal(DeviceIconCatalog.ForType(DeviceType.Laptop).Glyph, row.IconGlyph);
        row.SetClassificationOverride(new() { IconId = "future:icon" });
        Assert.Equal("Unavailable saved icon (generic)", row.IconText);
        Assert.Equal("future:icon", row.ClassificationOverride!.IconId);
        row.SetClassificationOverride(new(Icon: DeviceType.Phone));
        Assert.Equal(DeviceIconCatalog.FluentFont, row.IconFontFamily);
        Assert.Equal(ScanResultRow.GetIconGlyph(DeviceType.Phone), row.IconGlyph);
    }

    [Theory]
    [InlineData("192.168.0.1")]
    [InlineData("192.168.0.15")]
    [InlineData("192.168.0.255")]
    public void HostSizeEmphasis_UsesApprovedRangesForEverySelectedPrefix(string address)
    {
        var ip = IPAddress.Parse(address);
        var row = new ScanResultRow(new ScanResult(ip, HostStatus.Alive, 1, TimeSpan.Zero), 20);
        for (var prefix = 0; prefix <= 32; prefix++)
        {
            var network = FingVibe.Core.Networking.SubnetCalculator.GetNetworkAddress(ip, prefix);
            row.SetSelectedNetwork(new("Test", ip, network, prefix, false));
            var networkOctets = Math.Min(prefix / 8, 3);
            var expectedPrefix = networkOctets == 0 ? string.Empty
                : string.Join(".", address.Split('.').Take(networkOctets)) + ".";
            Assert.Equal(expectedPrefix, row.DisplayAddressPrefix);
            Assert.Equal(address[expectedPrefix.Length..], row.DisplayAddressHost);
            Assert.Equal(address, row.DisplayAddressPrefix + row.DisplayAddressHost);
            Assert.Equal(3, (row.DisplayAddressPrefix + row.DisplayAddressHost).Count(character => character == '.'));
            Assert.Equal(12 * 1.1, row.AddressHostFontSize, 5);
        }
    }

    [Fact]
    public void HostSizeEmphasis_SelectionChangesNotifyAndLeaveOtherNetworksAndIpv6Unchanged()
    {
        var row = CreateRow(prefix: 20);
        var changes = new List<string?>();
        row.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        var ip = IPAddress.Parse(row.AddressText);
        row.SetSelectedNetwork(new("Test", ip, IPAddress.Parse("192.168.0.0"), 24, false));
        Assert.Equal(13.2, row.AddressHostFontSize);
        Assert.Contains(nameof(row.AddressHostFontSize), changes);
        Assert.Contains(nameof(row.DisplayAddressPrefix), changes);
        Assert.Contains(nameof(row.DisplayAddressHost), changes);
        foreach (var network in new LanNetwork?[]
        {
            null,
            new("Other", IPAddress.Parse("10.0.0.1"), IPAddress.Parse("10.0.0.0"), 24, false),
            new("Partial", IPAddress.Parse("192.169.0.1"), IPAddress.Parse("192.168.128.0"), 17, false),
            new("IPv6", IPAddress.IPv6Loopback, IPAddress.IPv6Loopback, 32, false)
        })
        {
            row.SetSelectedNetwork(network);
            Assert.Equal(12, row.AddressHostFontSize);
            Assert.Equal(row.AddressPrefix, row.DisplayAddressPrefix);
            Assert.Equal(row.AddressHost, row.DisplayAddressHost);
        }
        var ipv6 = new ScanResultRow(new ScanResult(IPAddress.IPv6Loopback, HostStatus.Alive, 1, TimeSpan.Zero), 24);
        ipv6.SetSelectedNetwork(new("Test", ip, IPAddress.Parse("192.168.0.0"), 0, false));
        Assert.Equal(12, ipv6.AddressHostFontSize);
        Assert.Equal("::1", ipv6.DisplayAddressPrefix + ipv6.DisplayAddressHost);
    }

    [Theory]
    [InlineData("127.1")]
    [InlineData("127.0.1")]
    [InlineData("2130706433")]
    public void HostSizeEmphasis_PreservesImportedNonDottedQuadNotation(string address)
    {
        Assert.True(IPAddress.TryParse(address, out _));
        var row = new ScanResultRow(new InventoryDevice("001122334455",
            new ImportedDeviceMetadata(Address: address), []), 24);
        row.SetSelectedNetwork(new("Loopback", IPAddress.Loopback, IPAddress.Loopback, 32, false));
        Assert.Equal(12, row.AddressHostFontSize);
        Assert.Equal(address, row.DisplayAddressPrefix + row.DisplayAddressHost);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void MergedAssignments_TrackValuesAndAccessibleDescriptions(bool person, bool room)
    {
        var row = CreateRow();
        var changes = new List<string?>();
        row.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        row.SetPeopleRoomAssignments(person ? Guid.NewGuid() : null, "0", "Person zero",
            room ? Guid.NewGuid() : null, "0\uFE0F\u20E3", "Ground floor");

        Assert.Equal(person, row.HasPersonAssignment);
        Assert.Equal(room, row.HasRoomAssignment);
        Assert.Equal(!person && !room, row.HasNoAssignments);
        Assert.Equal(person ? "Person: Person zero" : "Person: Unassigned", row.PersonAssignmentDescription);
        Assert.Equal(room ? "Room: Ground floor" : "Room: Unassigned", row.RoomAssignmentDescription);
        foreach (var property in new[] { nameof(row.HasPersonAssignment), nameof(row.HasRoomAssignment),
            nameof(row.HasNoAssignments), nameof(row.PersonAssignmentDescription), nameof(row.RoomAssignmentDescription) })
            Assert.Contains(property, changes);

        row.SetPeopleRoomAssignments(Guid.NewGuid(), "", "Person", Guid.NewGuid(), " ", "Room");
        Assert.True(row.HasNoAssignments);
        row.SetPeopleRoomAssignments(null, null, null, null, null, null);
        Assert.True(row.HasNoAssignments);
        Assert.Equal("Person: Unassigned", row.PersonAssignmentDescription);
        Assert.Equal("Room: Unassigned", row.RoomAssignmentDescription);
    }

    [Fact]
    public void PrivateMacVendor_UsesSimplePresentationWithoutErasingEvidence()
    {
        var row = new ScanResultRow(new ScanResult(IPAddress.Parse("192.0.2.1"),
            HostStatus.Alive, 2, TimeSpan.FromMilliseconds(2), VendorName: "Private/Randomized"), 24);
        Assert.Equal("Randomized MAC", row.VendorDisplayText);
        Assert.Equal("Private/Randomized", row.VendorText);
        Assert.Contains("Locally administered", row.VendorDescription);
        Assert.Contains("does not prove random generation or rotation", row.VendorDescription);
        Assert.True(row.MatchesFilter("Randomized MAC"));
        Assert.False(row.IsVirtualIdentity);
        Assert.Empty(row.VirtualIdentityDescription);
    }

    [Fact]
    public void PrivateRegistryVendorLooksUnknownWithoutChangingIdentityOrOverridingKnownMetadata()
    {
        var row = new ScanResultRow(new ScanResult(IPAddress.Parse("192.0.2.1"),
            HostStatus.Alive, 1, TimeSpan.Zero, VendorName: "Private"), 24);
        Assert.Equal("Private", row.VendorText);
        Assert.Equal("Unknown", row.VendorDisplayText);
        Assert.Equal(0.65, row.VendorOpacity);
        Assert.Contains("registry lists this prefix as Private", row.VendorDescription);
        Assert.True(row.MatchesFilter("Unknown"));
        row.SetClassificationOverride(new(Brand: "Known manufacturer"));
        Assert.Equal("Known manufacturer", row.VendorDisplayText);
        Assert.Equal(1, row.VendorOpacity);
    }

    [Fact]
    public void AlternateRow_NotifiesOnlyWhenVisibleParityChanges()
    {
        var row = new ScanResultRow(new ScanResult(
            System.Net.IPAddress.Parse("192.0.2.1"), HostStatus.Alive, 2, TimeSpan.FromMilliseconds(2)), 24);
        var changes = new List<string?>();
        row.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        Assert.False(row.IsAlternateRow);
        row.IsAlternateRow = true;
        row.IsAlternateRow = true;
        row.IsAlternateRow = false;

        Assert.Equal(new[]
        {
            nameof(ScanResultRow.IsAlternateRow), nameof(ScanResultRow.HasStripe),
            nameof(ScanResultRow.IsAlternateRow), nameof(ScanResultRow.HasStripe)
        }, changes);
    }

    [Fact]
    public void Stripe_YieldsToHoverAndSelection()
    {
        var row = new ScanResultRow(new ScanResult(
            System.Net.IPAddress.Parse("192.0.2.1"), HostStatus.Alive, 2, TimeSpan.FromMilliseconds(2)), 24)
        {
            IsAlternateRow = true
        };

        Assert.True(row.HasStripe);
        row.IsPointerOver = true;
        Assert.False(row.HasStripe);
        row.IsSelected = true;
        row.IsPointerOver = false;
        Assert.False(row.HasStripe);
        row.IsSelected = false;
        Assert.True(row.HasStripe);
    }

    [Theory]
    [InlineData(24, "192.168.0.", "100")]
    [InlineData(16, "192.168.", "0.100")]
    [InlineData(20, "192.168.", "0.100")]
    [InlineData(25, "192.168.0.", "100")]
    [InlineData(32, "192.168.0.", "100")]
    [InlineData(0, "", "192.168.0.100")]
    public void AddressEmphasis_UsesOnlyCompleteNetworkOctets(int prefix, string network, string host)
    {
        var row = CreateRow(prefix: prefix);

        Assert.Equal(network, row.AddressPrefix);
        Assert.Equal(host, row.AddressHost);
        Assert.Equal(row.AddressText, row.AddressPrefix + row.AddressHost);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(33)]
    public void InvalidPrefix_IsRejected(int prefix) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateRow(prefix: prefix));

    [Fact]
    public void FallbackNameAndUnknownVendor_AreMuted()
    {
        var fallback = CreateRow();
        var result = Assert.IsType<ScanResult>(fallback.Result);
        var named = new ScanResultRow(result with { DeviceName = "Router", VendorName = "Vendor" }, 24);
        var addressName = new ScanResultRow(result with { DeviceName = fallback.AddressText }, 24);

        Assert.True(fallback.NameOpacity < 1);
        Assert.True(addressName.NameOpacity < 1);
        Assert.True(fallback.VendorOpacity < 1);
        Assert.Equal(1, named.NameOpacity);
        Assert.Equal(1, named.VendorOpacity);
    }

    [Fact]
    public void AssignmentOpacity_MutesOnlyUnassignedValuesAndNotifiesOnChanges()
    {
        var row = CreateRow();
        var notifications = new List<string?>();
        row.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);

        Assert.Equal("-", row.PersonShortName);
        Assert.Equal("-", row.RoomShortName);
        Assert.Equal("Unassigned", row.PersonFullName);
        Assert.Equal("Unassigned", row.RoomFullName);
        Assert.Equal(0.65, row.PersonOpacity);
        Assert.Equal(0.65, row.RoomOpacity);

        var personId = Guid.NewGuid();
        row.SetPeopleRoomAssignments(personId, "II", "Igor Iric", null, null, null);
        Assert.Equal(1, row.PersonOpacity);
        Assert.Equal(0.65, row.RoomOpacity);
        Assert.Contains(nameof(ScanResultRow.PersonOpacity), notifications);
        Assert.Contains(nameof(ScanResultRow.RoomOpacity), notifications);

        notifications.Clear();
        row.SetPeopleRoomAssignments(null, null, null, Guid.NewGuid(), "LR", "Living Room");
        Assert.Equal(0.65, row.PersonOpacity);
        Assert.Equal(1, row.RoomOpacity);
        Assert.Equal("-", row.PersonShortName);
        Assert.Equal("Living Room", row.RoomFullName);
        Assert.Contains(nameof(ScanResultRow.PersonOpacity), notifications);
        Assert.Contains(nameof(ScanResultRow.RoomOpacity), notifications);
    }

    [Fact]
    public void Assignments_IgnoreUnassignedStaleTextButPreserveAssignedDigitsAndEmoji()
    {
        var row = CreateRow();
        row.SetPeopleRoomAssignments(null, "0", "Stale", null, "0", "Stale");
        Assert.Equal("-", row.PersonShortName);
        Assert.Equal("-", row.RoomShortName);
        row.SetPeopleRoomAssignments(Guid.NewGuid(), "0", "Person", Guid.NewGuid(), "0\uFE0F\u20E3", "Ground floor");
        Assert.Equal("0", row.PersonShortName);
        Assert.Equal("0\uFE0F\u20E3", row.RoomShortName);
        row.SetPeopleRoomAssignments(Guid.NewGuid(), "", "Person", Guid.NewGuid(), " ", "Room");
        Assert.Equal("-", row.PersonShortName);
        Assert.Equal("-", row.RoomShortName);
        Assert.Equal(0.65, row.PersonOpacity);
        Assert.Equal(0.65, row.RoomOpacity);
    }

    [Fact]
    public void CustomName_OverridesDisplayWithoutChangingDiscoveredName()
    {
        var discovered = CreateRow();
        var row = new ScanResultRow(Assert.IsType<ScanResult>(discovered.Result) with { DeviceName = "router.local" }, 24, "Kitchen router");

        Assert.Equal("Kitchen router", row.NameText);
        Assert.Equal("router.local", row.HostnameText);

        row.SetCustomName(null);

        Assert.Equal("router.local", row.NameText);
    }

    [Theory]
    [InlineData(DeviceOperatingSystem.Unknown, DeviceType.Unknown, 0.65, 0.65)]
    [InlineData(DeviceOperatingSystem.Windows, DeviceType.Computer, 1, 1)]
    [InlineData(DeviceOperatingSystem.Unknown, DeviceType.Phone, 0.65, 1)]
    [InlineData(DeviceOperatingSystem.Android, DeviceType.Unknown, 1, 0.65)]
    [InlineData(DeviceOperatingSystem.Other, DeviceType.SmartDevice, 1, 1)]
    public void ClassificationOpacity_MutesOnlyUnknownValues(
        DeviceOperatingSystem os, DeviceType type, double osOpacity, double typeOpacity)
    {
        var row = new ScanResultRow(Assert.IsType<ScanResult>(CreateRow().Result) with
        {
            Classification = new(os, type)
        }, 24);

        Assert.Equal(osOpacity, row.OperatingSystemOpacity);
        Assert.Equal(typeOpacity, row.DeviceTypeOpacity);
    }

    [Fact]
    public void ClassificationOpacity_UpdatesWhenOverridesAreSavedAndReset()
    {
        var row = CreateRow();
        var notifications = new List<string?>();
        row.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);

        row.SetClassificationOverride(new(DeviceOperatingSystem.Android, DeviceType.Phone));

        Assert.Equal(1, row.OperatingSystemOpacity);
        Assert.Equal(1, row.DeviceTypeOpacity);
        Assert.Contains(nameof(ScanResultRow.OperatingSystemOpacity), notifications);
        Assert.Contains(nameof(ScanResultRow.DeviceTypeOpacity), notifications);

        row.SetClassificationOverride(null);

        Assert.Equal(0.65, row.OperatingSystemOpacity);
        Assert.Equal(0.65, row.DeviceTypeOpacity);

        var detected = new ScanResultRow(Assert.IsType<ScanResult>(row.Result) with
        {
            Classification = new(DeviceOperatingSystem.Android, DeviceType.Phone)
        }, 24);
        detected.SetClassificationOverride(new(DeviceOperatingSystem.Unknown, DeviceType.Unknown));
        Assert.Equal(0.65, detected.OperatingSystemOpacity);
        Assert.Equal(0.65, detected.DeviceTypeOpacity);
        detected.SetClassificationOverride(null);
        Assert.Equal(1, detected.OperatingSystemOpacity);
        Assert.Equal(1, detected.DeviceTypeOpacity);
    }

    [Fact]
    public void ClassificationOverrides_AreIndependentOfAutomaticEvidenceAndResettable()
    {
        var classification = new DeviceClassification(DeviceOperatingSystem.Linux, DeviceType.Printer,
            "SSDP SERVER advertises Linux.", "UPnP printer.");
        var row = new ScanResultRow(Assert.IsType<ScanResult>(CreateRow().Result) with { Classification = classification }, 24);
        var notifications = new List<string?>();
        row.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);
        var originalIcon = row.IconGlyph;

        row.SetClassificationOverride(new(DeviceOperatingSystem.Windows, DeviceType.Computer));
        Assert.Equal("Windows", row.OperatingSystemText);
        Assert.Equal("Computer", row.DeviceTypeText);
        Assert.NotEqual(originalIcon, row.IconGlyph);
        Assert.Contains("User-selected", row.OperatingSystemSource);
        Assert.Contains("Linux", row.OperatingSystemSource);
        Assert.Equal(classification, Assert.IsType<ScanResult>(row.Result).Classification);
        Assert.Contains(nameof(ScanResultRow.IconGlyph), notifications);
        Assert.Contains(nameof(ScanResultRow.OperatingSystemText), notifications);

        row.SetClassificationOverride(new(Type: DeviceType.Phone, Icon: DeviceType.Storage));
        var customIcon = row.IconGlyph;
        row.SetClassificationOverride(new(Type: DeviceType.Tablet, Icon: DeviceType.Storage));
        Assert.Equal(customIcon, row.IconGlyph);
        Assert.Contains("User-selected", row.IconSource);

        row.SetClassificationOverride(null);
        Assert.Equal("Linux", row.OperatingSystemText);
        Assert.Equal("Printer", row.DeviceTypeText);
        Assert.Equal(originalIcon, row.IconGlyph);
        Assert.DoesNotContain("User-selected", row.DeviceTypeSource);
    }

    [Fact]
    public void InferredClassifications_AreVisiblyMarkedUntilManuallyOverridden()
    {
        var row = new ScanResultRow(Assert.IsType<ScanResult>(CreateRow().Result) with
        {
            Classification = new(DeviceOperatingSystem.Android, DeviceType.MediaDevice,
                "Discovered Android hostname.", "Media product identity.",
                OperatingSystemIsInferred: true, TypeIsInferred: true)
        }, 24);
        Assert.Equal("Android (likely)", row.OperatingSystemText);
        Assert.Equal("TV/media device (likely)", row.DeviceTypeText);
        Assert.Equal(1, row.OperatingSystemOpacity);
        Assert.Equal(1, row.DeviceTypeOpacity);
        row.SetClassificationOverride(new(DeviceOperatingSystem.Android, DeviceType.MediaDevice));
        Assert.Equal("Android", row.OperatingSystemText);
        Assert.Equal("TV/media device", row.DeviceTypeText);
        row.SetClassificationOverride(null);
        Assert.Equal("Android (likely)", row.OperatingSystemText);
    }

    [Fact]
    public void ClassificationChoices_SurviveAddressChangeWhenReappliedByMac()
    {
        var mac = PhysicalAddress.Parse("001122334455");
        var choice = new DeviceClassificationOverride(DeviceOperatingSystem.Android, DeviceType.Phone);
        var first = new ScanResultRow(Assert.IsType<ScanResult>(CreateRow().Result) with { MacAddress = mac }, 24,
            classificationOverride: choice);
        var second = new ScanResultRow(Assert.IsType<ScanResult>(first.Result) with { Address = IPAddress.Parse("192.168.0.101") }, 24,
            classificationOverride: choice);
        Assert.Equal(first.OperatingSystemText, second.OperatingSystemText);
        Assert.Equal(first.IconGlyph, second.IconGlyph);
    }

    [Fact]
    public void Filter_FindsEffectiveAndDetectedClassifications()
    {
        var row = new ScanResultRow(Assert.IsType<ScanResult>(CreateRow().Result) with
        {
            Classification = new(DeviceOperatingSystem.Linux, DeviceType.Storage)
        }, 24, classificationOverride: new(DeviceOperatingSystem.MacOS, DeviceType.GameConsole));
        Assert.True(row.MatchesFilter(" MACos "));
        Assert.True(row.MatchesFilter("game console"));
        Assert.True(row.MatchesFilter("Linux"));
        Assert.True(row.MatchesFilter("NAS"));
        Assert.False(row.MatchesFilter("Android"));
    }

    [Fact]
    public void DeviceTypesKeepLegacyIconsAndProvideDefaultsForTheExpandedCatalog()
    {
        var row = CreateRow();
        var icons = Enum.GetValues<DeviceType>().Select(type =>
        {
            row.SetClassificationOverride(new(Type: type));
            Assert.False(row.UsesVirtualIcon);
            Assert.Equal(ScanResultRow.GetIconGlyph(type), row.IconGlyph);
            Assert.Equal(type.Label(), row.IconText);
            Assert.Equal($"Icon follows device type: {type.Label()}", row.IconSource);
            row.SetClassificationOverride(new(Icon: type));
            Assert.Equal(ScanResultRow.GetIconGlyph(type), row.IconGlyph);
            Assert.Equal($"User-selected icon: {type.Label()}", row.IconSource);
            return row.IconGlyph;
        }).ToArray();
        Assert.All(icons, glyph => Assert.Single(glyph));
        var legacy = Enum.GetValues<DeviceType>().Where(type => type <= DeviceType.SmartDevice)
            .Select(ScanResultRow.GetIconGlyph).ToArray();
        Assert.Equal(legacy.Length, legacy.Distinct().Count());
        foreach (var type in Enum.GetValues<DeviceType>().Where(type => type > DeviceType.SmartDevice))
        {
            Assert.NotEqual(ScanResultRow.GetIconGlyph(DeviceType.Unknown), ScanResultRow.GetIconGlyph(type));
            Assert.Equal(DeviceIconCatalog.AwesomeFont, DeviceIconCatalog.ForType(type).FontFamily);
        }
    }

    [Fact]
    public void MacParts_PreserveAllBytesAndSeparators()
    {
        var row = CreateRow();
        row = new ScanResultRow(Assert.IsType<ScanResult>(row.Result) with { MacAddress = PhysicalAddress.Parse("00-11-22-AB-CD-EF") }, 24);

        Assert.Equal("00-11-22", row.MacOui);
        Assert.Equal("-AB-CD-EF", row.MacNic);
        Assert.Equal(row.MacAddressText, row.MacOui + row.MacNic);
        Assert.Equal("MAC unavailable", CreateRow().MacOui);
        Assert.Equal("", CreateRow().MacNic);
        Assert.Equal("MAC unavailable", CreateRow().MacAddressText);
        Assert.Equal("-", CreateRow(status: HostStatus.Unreachable).MacAddressText);
    }

    [Theory]
    [InlineData(0, 0, 100, 20)]
    [InlineData(10, 10, 100, 20)]
    [InlineData(55, 10, 100, 60)]
    [InlineData(100, 10, 100, 100)]
    [InlineData(0, 0, 0, 20)]
    [InlineData(10, 10, 10, 20)]
    public void LatencyFill_MapsFastestToTwentyAndSlowestToOneHundred(long latency, long minimum, long maximum, double fill)
    {
        var row = CreateRow(latency);

        row.UpdateLatencyRange(minimum, maximum);

        Assert.Equal(fill, row.LatencyFill);
        Assert.Equal($"{latency} ms", row.LatencyLabel);
    }

    [Fact]
    public void ChangingLatencyRange_NotifiesBindingsAndRescalesExistingRows()
    {
        var row = CreateRow(50);
        var notifications = new List<string?>();
        row.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);
        row.UpdateLatencyRange(0, 50);
        Assert.Equal(100, row.LatencyFill);

        row.UpdateLatencyRange(0, 100);

        Assert.Equal(60, row.LatencyFill);
        Assert.Contains(nameof(ScanResultRow.LatencyFraction), notifications);
        Assert.Contains(nameof(ScanResultRow.LatencyFill), notifications);
        notifications.Clear();
        row.UpdateLatencyRange(0, 100);
        Assert.Empty(notifications);
    }

    [Theory]
    [InlineData(HostStatus.Unreachable, null)]
    [InlineData(HostStatus.Unreachable, 100L)]
    [InlineData(HostStatus.Alive, null)]
    [InlineData(HostStatus.Alive, -1L)]
    public void MissingOrOfflineLatency_HasNoBar(HostStatus status, long? latency)
    {
        var row = CreateRow(latency, status: status);
        row.UpdateLatencyRange(0, 100);

        Assert.False(row.HasLatency);
        Assert.Equal(0, row.LatencyFill);
        Assert.Equal("-", row.LatencyLabel);
        Assert.Equal(status == HostStatus.Alive ? "Online" : "Offline", row.StatusLabel);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(10, 1)]
    public void InvalidLatencyBounds_AreRejected(long minimum, long maximum) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateRow().UpdateLatencyRange(minimum, maximum));

    private static ScanResultRow CreateRow(long? latency = 0, int prefix = 24, HostStatus status = HostStatus.Alive) =>
        new(new ScanResult(IPAddress.Parse("192.168.0.100"), status, latency, TimeSpan.Zero), prefix);
}
