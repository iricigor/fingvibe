using System.Net;
using System.Net.NetworkInformation;
using FingVibe.App;
using FingVibe.Core.Models;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class OverviewLanPresentationTests
{
    private const string Subnet = "192.0.2.0/24";
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static ScanResult Response(string mac, int host) => new(IPAddress.Parse($"192.0.2.{host}"),
        HostStatus.Alive, 1, TimeSpan.Zero, null, PhysicalAddress.Parse(mac), mac.StartsWith("D0C907") ? "Private" : "Example");
    private static OverviewLanSummary Summarize(IEnumerable<ScanResultRow> rows, ScanSnapshot? snapshot,
        ScanDisplayStatus status = ScanDisplayStatus.Completed, string network = "home", DateTimeOffset? now = null) =>
        OverviewLanSummary.Create(rows, snapshot, snapshot is null ? null : new(Subnet, Now, status),
            network, Subnet, now ?? Now, false);
    private static ScanSnapshot Snapshot(params ScanResult[] results) => new(Subnet, Now, results)
        { NetworkId = "home", State = ScanCheckpointState.Complete };

    [Fact]
    public void PeopleIconsRetainAssignedDevicesAndDistinguishResponsesAbsenceAndMissingEvidence()
    {
        var first = Snapshot(Response("001122AA0001", 1), Response("001122AA0002", 2), Response("001122AA0003", 3))
            with { CompletedAt = Now.AddDays(-1) };
        var current = Snapshot(Response("001122AA0001", 1));
        var inventory = DeviceInventoryData.Empty.ObserveCompletedScan("home", first).ObserveCompletedScan("home", current);
        var rows = ScanResultRow.CreateInventoryRows(inventory).OrderBy(row => row.IdentityKey).ToArray();
        rows[0].SetClassificationOverride(new(Type: DeviceType.Laptop));
        var respondingPerson = new ManagedPerson(Guid.NewGuid(), "Responding", "R");
        var absentPerson = new ManagedPerson(Guid.NewGuid(), "Absent", "A");
        var unknownPerson = new ManagedPerson(Guid.NewGuid(), "Unknown", "U");
        var noDevicesPerson = new ManagedPerson(Guid.NewGuid(), "No devices", "N");
        var people = new PeopleRoomsData([respondingPerson, absentPerson, unknownPerson, noDevicesPerson], [],
            new Dictionary<string, DeviceAssignment>
            {
                [rows[0].IdentityKey] = new(respondingPerson.Id),
                [rows[1].IdentityKey] = new(respondingPerson.Id),
                [rows[2].IdentityKey] = new(absentPerson.Id),
                ["001122AA0009"] = new(unknownPerson.Id)
            });
        var assigned = rows.Select(row => new AssignedDeviceListRow(row.IdentityKey, row))
            .Append(new("001122AA0009", null)).ToArray();
        var projected = Summarize(rows, current).PeopleRows(people, assigned);
        Assert.True(projected[0].HasOverviewResponse);
        Assert.Equal("2 devices", projected[0].DeviceCountText);
        Assert.Equal("1 responding", projected[0].OverviewStatusText);
        Assert.Equal(new bool?[] { true, false }, projected[0].OverviewDevices.Select(icon => icon.Responded));
        Assert.Equal(rows[0].IconGlyph, projected[0].OverviewDevices[0].Glyph);
        Assert.Equal(1, projected[0].OverviewDevices[0].Opacity);
        Assert.True(projected[0].OverviewDevices[1].Opacity < 1);
        Assert.Contains("no response in last scan", projected[0].OverviewDevices[1].Description);
        Assert.True(projected[1].HasKnownNoOverviewResponse);
        Assert.Equal("No response", projected[1].OverviewStatusText);
        Assert.False(projected[2].HasKnownNoOverviewResponse);
        Assert.Null(Assert.Single(projected[2].OverviewDevices).Responded);
        Assert.Equal("Unknown", projected[2].OverviewStatusText);
        Assert.False(projected[3].HasKnownNoOverviewResponse);
        Assert.Contains("No assigned devices", projected[3].OverviewAccessibleName);
        Assert.Equal("No assigned devices", projected[3].OverviewStatusText);
        Assert.All(Summarize(rows, current, ScanDisplayStatus.Incomplete).PeopleRows(people, assigned),
            person => Assert.False(person.HasKnownNoOverviewResponse));
        Assert.All(Summarize(rows, null).PeopleRows(people, assigned).SelectMany(person => person.OverviewDevices),
            icon => Assert.Null(icon.Responded));
        Assert.All(Summarize(rows, current, network: "office").PeopleRows(people, assigned),
            person => Assert.Equal("Evidence unavailable", person.OverviewStatusText));
    }

    [Fact]
    public void PreviewOrdersNewestScopedFirstSeenFirstAndUnknownLast()
    {
        var data = DeviceInventoryData.Empty
            .ObserveCompletedScan("home", Snapshot(Response("001122AA0001", 1)) with { CompletedAt = Now.AddDays(-8) })
            .ObserveCompletedScan("home", Snapshot(Response("001122AA0002", 2)) with { CompletedAt = Now.AddDays(-3) })
            .ObserveCompletedScan("home", Snapshot(Response("001122AA0003", 3)) with { CompletedAt = Now.AddHours(-22) });
        var unknown = new ScanResult(IPAddress.Parse("192.0.2.9"), HostStatus.Alive, 1, TimeSpan.Zero);
        var current = Snapshot(Response("001122AA0001", 1), Response("001122AA0002", 2), Response("001122AA0003", 3), unknown);
        data = data.ObserveCompletedScan("home", current);
        var rows = ScanResultRow.CreateInventoryRows(data).Append(new ScanResultRow(unknown, 24));
        var preview = Summarize(rows, current).UnlabeledPreview;
        Assert.Equal(new[] { "192.0.2.3", "192.0.2.2", "192.0.2.1", "192.0.2.9" }, preview.Select(row => row.Address));
        Assert.Equal("22 hours ago", preview[0].FirstSeen);
        Assert.Null(preview[^1].FirstSeenAt);
    }

    [Fact]
    public void ReviewSeparatesRecentSightingsAndRecognitionAndKeepsMaclessRespondersUnresolved()
    {
        var named = Response("001122AA0001", 1);
        var earlier = Response("001122AA0002", 2);
        var expired = Response("001122AA0003", 3);
        var unknown = new ScanResult(IPAddress.Parse("192.0.2.9"), HostStatus.Alive, 1, TimeSpan.Zero);
        var current = Snapshot(named, unknown);
        var inventory = DeviceInventoryData.Empty
            .ObserveCompletedScan("home", Snapshot(expired) with { CompletedAt = Now.AddDays(-30).AddSeconds(-1) })
            .ObserveCompletedScan("home", Snapshot(earlier) with { CompletedAt = Now.AddDays(-30) })
            .ObserveCompletedScan("home", current);
        var rows = ScanResultRow.CreateInventoryRows(inventory).Append(new ScanResultRow(unknown, 24)).ToArray();
        var namedRow = rows.Single(row => Equals(row.MacAddress, named.MacAddress));
        var earlierRow = rows.Single(row => Equals(row.MacAddress, earlier.MacAddress));
        var unknownRow = rows.Single(row => row.MacAddress is null);
        namedRow.SetCustomName("Study computer");

        var lan = Summarize(rows, current);
        var initial = DeviceReviewSummary.Create(lan, Now, new HashSet<string>());
        Assert.Contains(namedRow, initial.SeenInLastScan);
        Assert.Same(earlierRow, Assert.Single(initial.SeenEarlier));
        Assert.Equal(3, initial.TotalCount);
        Assert.Equal(initial.SeenInLastScan.Select(row => row.IdentityKey).Order(),
            initial.LatestPreview.Select(item => item.Identity).Order());

        var recognized = new HashSet<string> { namedRow.IdentityKey, earlierRow.IdentityKey, unknownRow.IdentityKey };
        var review = DeviceReviewSummary.Create(lan, Now, recognized);
        Assert.Same(unknownRow, Assert.Single(review.SeenInLastScan));
        Assert.Equal(unknownRow.IdentityKey, Assert.Single(review.LatestPreview).Identity);
        Assert.Empty(review.SeenEarlier);
        Assert.Equal(2, review.RecognizedUnassigned.Count);
        Assert.Equal(2, review.AccountedForCount);
        Assert.False(review.AllAccountedFor);
    }

    [Fact]
    public void ReviewCompletionRequiresRecentCompleteEvidence()
    {
        var scan = Snapshot(Response("001122AA0001", 1));
        var rows = ScanResultRow.CreateInventoryRows(DeviceInventoryData.Empty.ObserveCompletedScan("home", scan)).ToArray();
        var recognized = new HashSet<string> { Assert.Single(rows).IdentityKey };
        bool IsComplete(DateTimeOffset now, ScanDisplayStatus status) =>
            DeviceReviewSummary.Create(Summarize(rows, scan, status, now: now), now, recognized).AllAccountedFor;

        Assert.True(IsComplete(Now.AddHours(2), ScanDisplayStatus.Completed));
        Assert.False(IsComplete(Now.AddHours(2).AddSeconds(1), ScanDisplayStatus.Completed));
        Assert.False(IsComplete(Now, ScanDisplayStatus.Incomplete));
    }

    [Fact]
    public void DeviceLabelsAppendScopedIpAndOmitGeneratedPrivateNames()
    {
        Assert.Equal("Living room TV · 192.0.2.9", OverviewLanSummary.DeviceLabel("Living room TV", "192.0.2.9"));
        Assert.Equal("linux · 192.0.2.9", OverviewLanSummary.DeviceLabel("linux", "192.0.2.9"));
        Assert.Equal("Private D0-C9-07 -2 · 192.0.2.9",
            OverviewLanSummary.DeviceLabel("Private D0-C9-07 -2", "192.0.2.9", "Private D0-C9-07 -2",
                customName: "Private D0-C9-07 -2"));
        Assert.Equal("192.0.2.9", OverviewLanSummary.DeviceLabel("Private D0-C9-07 -2", "192.0.2.9", "Private D0-C9-07 -2"));
        foreach (var name in new[] { "-", "Unknown", "raspberrypi.local", "192.0.2.1", "00-11-22-AA-00-01", "" })
            Assert.Equal("192.0.2.9", OverviewLanSummary.DeviceLabel(name, "192.0.2.9"));
    }

    [Fact]
    public void PreviewUsesResponseIpInsteadOfAnotherNetworksRepresentative()
    {
        var home = Snapshot(Response("001122AA0001", 1));
        var data = DeviceInventoryData.Empty.ObserveCompletedScan("home", home)
            .ObserveCompletedScan("office", Snapshot(Response("001122AA0001", 8)) with { CompletedAt = Now.AddMinutes(1) });
        var rows = ScanResultRow.CreateInventoryRows(data).ToArray();
        rows[0].SetCustomName("Study computer");
        var preview = Assert.Single(Summarize(rows, home).UnlabeledPreview);
        Assert.Equal("192.0.2.1", preview.Address);
        Assert.Equal("Study computer · 192.0.2.1", preview.Name);
    }

    [Fact]
    public void PreviewUsesNetworkScopedFirstSeenRawMacVendorAndListsEveryUnlabeledResponder()
    {
        var first = Snapshot(Response("001122AA0001", 1)) with { CompletedAt = Now.AddDays(-8) };
        var snapshot = Snapshot(Response("001122AA0001", 1), Response("021122AA0002", 2),
            Response("001122AA0003", 3) with { VendorName = "Unknown" }, Response("001122AA0004", 4));
        var data = DeviceInventoryData.Empty.ObserveCompletedScan("home", first).ObserveCompletedScan("home", snapshot);
        var summary = Summarize(ScanResultRow.CreateInventoryRows(data), snapshot);
        Assert.Equal(summary.Unlabeled.Count, summary.UnlabeledPreview.Count);
        Assert.Equal(4, summary.UnlabeledPreview.Count);
        Assert.Contains(summary.UnlabeledPreview, row => row.FirstSeen == "8 days ago" && row.Vendor.Contains("Example"));
        Assert.Contains(summary.UnlabeledPreview, row => row.Vendor == "Randomized MAC");
        Assert.Contains(summary.UnlabeledPreview, row => row.Vendor == "Unknown");
        Assert.All(summary.UnlabeledPreview, row =>
        {
            Assert.Contains(row.Name, row.AccessibleDescription);
            Assert.Contains("Online in last scan", row.AccessibleDescription);
            Assert.Contains(row.Address, row.AccessibleDescription);
            Assert.Contains(row.VendorDescription, row.AccessibleDescription);
            Assert.Contains(row.FirstSeen, row.FirstSeenDescription);
            Assert.DoesNotContain("online now", row.AccessibleDescription, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Equal("2 months", OverviewLanSummary.FormatFirstSeenAge(TimeSpan.FromDays(65)));
    }

    [Fact]
    public void LinkedAndPrivateGroupsCountOnceWhileImportedOnlyAndOtherNetworksDoNot()
    {
        var snapshot = Snapshot(Response("001122AA0001", 1), Response("001122AA0002", 2),
            Response("D0C907000001", 3), Response("D0C907000002", 4));
        var data = DeviceInventoryData.Empty.ObserveCompletedScan("office",
            new(Subnet, Now.AddMinutes(-5), [Response("001122AA0005", 5)]))
            .ObserveCompletedScan("home", snapshot);
        data = data.LinkDevices("001122AA0001", "001122AA0002",
            new("Laptop", new(DeviceOperatingSystem.Windows, DeviceType.Laptop, null, null, null, null), null, null), Now);
        data = data with
        {
            Devices = data.Devices.Append(new KeyValuePair<string, InventoryDevice>("001122AA0006",
                new("001122AA0006", new(Name: "Imported"), []))).ToDictionary(item => item.Key, item => item.Value)
        };
        var rows = ScanResultRow.CreateInventoryRows(data).ToArray();
        var summary = Summarize(rows, snapshot);
        Assert.Equal(3, summary.Responders.Count); // one linked, two simultaneous private slots
        Assert.Equal(2, summary.Responders.Count(row => row.VirtualDevice is not null));
        Assert.Equal(3, summary.Retained.Count);
        Assert.Equal(3, summary.Unlabeled.Count);
        var filter = new DeviceResultFilter(false, false, "")
            { OverviewIdentities = summary.Unlabeled.Select(row => row.IdentityKey).ToHashSet() };
        Assert.Equal(summary.Unlabeled, rows.Where(filter.Matches));
        Assert.False(filter.Matches(rows.Single(row => row.IsFingOnly)));
    }

    [Fact]
    public void PersonOrRoomSufficesAndMaclessResponseRemainsExplicitlyUnassignable()
    {
        var unidentified = new ScanResult(IPAddress.Parse("192.0.2.9"), HostStatus.Alive, 1, TimeSpan.Zero);
        var snapshot = Snapshot(Response("001122AA0001", 1), Response("001122AA0002", 2), unidentified);
        var data = DeviceInventoryData.Empty.ObserveCompletedScan("home", snapshot);
        var rows = ScanResultRow.CreateInventoryRows(data).Append(new ScanResultRow(unidentified, 24)).ToArray();
        rows[0].SetPeopleRoomAssignments(Guid.NewGuid(), "A", "Person", null, null, null);
        rows[1].SetPeopleRoomAssignments(null, null, null, Guid.NewGuid(), "R", "Room");
        var summary = Summarize(rows, snapshot);
        Assert.Equal(3, summary.Responders.Count);
        Assert.Null(Assert.Single(summary.Unlabeled).MacAddress);
        Assert.False(summary.CanCelebrate);
        Assert.True(Summarize(rows.Take(2), Snapshot(snapshot.Results.Take(2).ToArray())).CanCelebrate);
    }

    [Fact]
    public void RotatedPrivateIdentityUsesOnlyTheApplicableSnapshotAndRetainedStatusStaysNetworkScoped()
    {
        var first = Snapshot(Response("D0C907000001", 1), Response("001122AA0003", 3));
        var rotated = Snapshot(Response("D0C907000002", 2)) with { CompletedAt = Now.AddMinutes(1) };
        var data = DeviceInventoryData.Empty.ObserveCompletedScan("home", first)
            .ObserveCompletedScan("home", rotated)
            .ObserveCompletedScan("office", new(Subnet, Now.AddMinutes(2), [Response("001122AA0003", 8)]));
        var rows = ScanResultRow.CreateInventoryRows(data).ToArray();
        var summary = Summarize(rows, rotated, now: Now.AddMinutes(3));
        Assert.Single(summary.Responders);
        Assert.NotNull(summary.Responders[0].VirtualDevice);
        Assert.Equal("192.0.2.2", Assert.Single(summary.UnlabeledPreview).Name);
        Assert.Equal(2, summary.Retained.Count);
        Assert.Equal(1, summary.RetainedOnline);
        Assert.Equal(1, summary.RetainedOffline);
        Assert.Single(summary.Unlabeled);
    }

    [Theory]
    [InlineData(ScanDisplayStatus.Cancelled)]
    [InlineData(ScanDisplayStatus.Failed)]
    [InlineData(ScanDisplayStatus.Scanning)]
    [InlineData(ScanDisplayStatus.Incomplete)]
    public void PartialErrorsEmptyStaleAndMismatchedEvidenceNeverReassure(ScanDisplayStatus status)
    {
        var snapshot = Snapshot(Response("001122AA0001", 1));
        var rows = ScanResultRow.CreateInventoryRows(DeviceInventoryData.Empty.ObserveCompletedScan("home", snapshot)).ToArray();
        rows[0].SetPeopleRoomAssignments(Guid.NewGuid(), "A", "Person", null, null, null);
        Assert.False(Summarize(rows, snapshot, status).CanCelebrate);
        Assert.False(Summarize(rows, Snapshot()).CanCelebrate);
        Assert.False(Summarize(rows, snapshot, now: Now.AddHours(3)).CanCelebrate);
        Assert.False(Summarize(rows, null).CanCelebrate);
        var mismatch = Summarize(rows, snapshot, network: "office");
        Assert.Empty(mismatch.Responders);
        Assert.NotNull(mismatch.Unavailable);
    }
}
