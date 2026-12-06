using System.Net;
using System.Net.NetworkInformation;
using FingVibe.App;
using FingVibe.Core.Models;
using FingVibe.Core.Storage;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class NetworkActivityTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-07T18:00:00Z");
    private static readonly LogicalDeviceId[] Ids = Enumerable.Range(1, 30)
        .Select(index => LogicalDeviceId.Mac($"001122{index:X6}")).ToArray();

    private static AnalyticsScanEvidence Scan(string time, params AnalyticsResponse[] responses)
    {
        var instant = DateTimeOffset.Parse(time);
        return new(Guid.NewGuid(), instant, instant, ScanCheckpointState.Complete, 0, responses);
    }

    private static AnalyticsEvidence Evidence(IReadOnlyList<AnalyticsScanEvidence> scans, int count = 3,
        DateTimeOffset? now = null, TimeZoneInfo? zone = null)
    {
        var time = now ?? Now;
        zone ??= TimeZoneInfo.Utc;
        var last = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, zone).DateTime);
        return new(Guid.NewGuid(), "network-a", "192.0.2.0/24", time, zone.Id, last.AddDays(-29), last,
            time.AddDays(-30), Ids.Take(count).Select(id => new AnalyticsDevice(id, time.AddDays(-50), false)).ToArray(),
            scans.Select(scan => scan with { LocalCompletedAt = TimeZoneInfo.ConvertTime(scan.CompletedAt, zone) }).ToArray(), null);
    }

    private static IReadOnlyList<ActivityCountDay> Count(AnalyticsEvidence evidence, int hours = 1,
        IReadOnlyList<ActivityContributor>? contributors = null, ActivityCountFilter? filter = null) =>
        NetworkActivity.Count(DeviceActivity.Group(evidence, hours),
            contributors ?? evidence.Devices.Select(device => new ActivityContributor(device.Identity, null,
                DeviceType.Unknown, DeviceUsageCategory.Unclassified)).ToArray(), filter ?? new());

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void UnionNotSumOrPeakAndRepeatedScansDoNotInflate(int hours)
    {
        var first = Scan("2026-11-06T12:00:00Z", AnalyticsResponse.Responded, AnalyticsResponse.Responded, AnalyticsResponse.DidNotRespond);
        var second = Scan("2026-11-06T12:30:00Z", AnalyticsResponse.DidNotRespond, AnalyticsResponse.Responded, AnalyticsResponse.Responded);
        var day = Assert.Single(Count(Evidence([first, first, second]), hours), day => day.Count > 0);
        Assert.Equal(3, day.Count);
        Assert.Equal(2, day.CompletedScans);
        Assert.Equal(AnalyticsCoverage.Exact, day.Coverage);
        Assert.Equal(12, day.StartHour);
    }

    [Theory]
    [InlineData(12, 12)]
    [InlineData(0, 8)]
    public void ExactWeekdayMeansIncludeZeroAndExcludeUnknown(int middle, int mean)
    {
        var scans = new[] { (14, 10), (21, middle), (28, 14) }.Select(item =>
            Scan($"2026-10-{item.Item1}T12:00:00Z", Enumerable.Range(0, 14)
                .Select(index => index < item.Item2 ? AnalyticsResponse.Responded : AnalyticsResponse.DidNotRespond).ToArray())).ToArray();
        var days = Count(Evidence(scans, 14));
        var weekday = NetworkActivity.ByWeekday(days).Single(day => day.Day == DayOfWeek.Wednesday && day.StartHour == 12);
        Assert.Equal((mean, 3, 4, 1, 0), (weekday.Mean, weekday.ExactDates, weekday.ApplicableDates, weekday.UnknownDates, weekday.PartialDates));
        Assert.Equal(mean * 3, weekday.Numerator);
        Assert.Null(NetworkActivity.ByWeekday(days).Single(day => day.Day == DayOfWeek.Wednesday && day.StartHour == 13).Mean);
    }

    [Fact]
    public void MissingFirstSightingLegacyAndUnidentifiedEvidenceRemainLowerBounds()
    {
        var evidence = Evidence([
            Scan("2026-10-14T12:00:00Z", AnalyticsResponse.Responded, AnalyticsResponse.Responded, AnalyticsResponse.Unknown),
            Scan("2026-10-21T12:00:00Z", AnalyticsResponse.Responded, AnalyticsResponse.Responded, AnalyticsResponse.Responded),
            Scan("2026-10-28T12:00:00Z", AnalyticsResponse.DidNotRespond, AnalyticsResponse.DidNotRespond, AnalyticsResponse.DidNotRespond) with { UnidentifiedResponses = 1 },
            Scan("2026-11-04T12:00:00Z", AnalyticsResponse.Responded, AnalyticsResponse.Unknown, AnalyticsResponse.Unknown) with { ScanId = null, State = null }
        ]);
        var days = Count(evidence);
        Assert.Equal((2, AnalyticsCoverage.Partial), (days.Single(day => day.Date.Day == 14 && day.StartHour == 12).Count,
            days.Single(day => day.Date.Day == 14 && day.StartHour == 12).Coverage));
        var weekday = NetworkActivity.ByWeekday(days).Single(day => day.Day == DayOfWeek.Wednesday && day.StartHour == 12);
        Assert.Equal((3m, 1, 3), (weekday.Mean, weekday.ExactDates, weekday.PartialDates));
        var imported = evidence with { Devices = evidence.Devices.Select(device => device with { FirstReliableSighting = null }).ToArray() };
        Assert.All(Count(imported).Where(day => day.CompletedScans > 0), day =>
        {
            Assert.Equal(0, day.Count);
            Assert.Equal(AnalyticsCoverage.Partial, day.Coverage);
        });
    }

    [Fact]
    public void FiltersAreConjunctiveAndRecomputeExactCoverageForSelectedContributors()
    {
        var room = Guid.NewGuid();
        var contributors = new[]
        {
            new ActivityContributor(Ids[0], room, DeviceType.Computer, DeviceUsageCategory.Permanent),
            new ActivityContributor(Ids[1], room, DeviceType.Phone, DeviceUsageCategory.Personal),
            new ActivityContributor(Ids[2], null, DeviceType.Unknown, DeviceUsageCategory.Unclassified)
        };
        var evidence = Evidence([Scan("2026-11-06T12:00:00Z", AnalyticsResponse.Responded, AnalyticsResponse.Responded, AnalyticsResponse.Unknown)]);
        ActivityCountDay Selected(ActivityCountFilter filter) => Assert.Single(Count(evidence, contributors: contributors, filter: filter),
            day => day.CompletedScans > 0);
        Assert.Equal(AnalyticsCoverage.Partial, Selected(new()).Coverage);
        Assert.Equal((1, AnalyticsCoverage.Exact), (Selected(new(room, Type: DeviceType.Computer,
            Category: DeviceUsageCategory.Permanent)).Count, Selected(new(room)).Coverage));
        Assert.Equal((0, AnalyticsCoverage.Partial), (Selected(new(UnassignedRoomOnly: true)).Count,
            Selected(new(Type: DeviceType.Unknown, Category: DeviceUsageCategory.Unclassified)).Coverage));
        Assert.Equal((0, AnalyticsCoverage.Exact), (Selected(new(room, Category: DeviceUsageCategory.Guest)).Count,
            Selected(new(room, Category: DeviceUsageCategory.Guest)).Coverage));
        contributors[0] = contributors[0] with { RoomId = null, Category = DeviceUsageCategory.Guest };
        Assert.Equal(0, Selected(new(room, Type: DeviceType.Computer)).Count);
        Assert.Equal(1, Selected(new(UnassignedRoomOnly: true, Category: DeviceUsageCategory.Guest)).Count);
    }

    [Fact]
    public void EmptyCompletedScanIsKnownZeroButNoScansIsUnknown()
    {
        var days = Count(Evidence([Scan("2026-11-06T12:00:00Z")], 0));
        var zero = Assert.Single(days, day => day.Coverage == AnalyticsCoverage.Exact);
        Assert.Equal(0, zero.Count);
        Assert.Equal(AnalyticsCoverage.Unknown, days[0].Coverage);
        Assert.Equal(0m, NetworkActivity.ByWeekday(days).Single(day => day.Day == DayOfWeek.Friday && day.StartHour == 12).Mean);
    }

    [Fact]
    public void DstSkippedAndRepeatedHoursAndFutureEvidenceUseSharedBuckets()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        var spring = Count(Evidence([], 0, DateTimeOffset.Parse("2026-03-29T12:00:00Z"), zone));
        Assert.False(spring.Single(day => day.Date.Day == 29 && day.StartHour == 2).IsApplicable);
        var weekday = NetworkActivity.ByWeekday(spring).Single(day => day.Day == DayOfWeek.Sunday && day.StartHour == 2);
        Assert.Equal((5, 4), (weekday.IncludedDates, weekday.ApplicableDates));
        var autumn = Count(Evidence([
            Scan("2026-10-25T02:30:00+02:00", AnalyticsResponse.Responded),
            Scan("2026-10-25T02:30:00+01:00", AnalyticsResponse.Responded),
            Scan("2026-10-25T13:00:00Z", AnalyticsResponse.Responded)
        ], 1, DateTimeOffset.Parse("2026-10-25T12:00:00Z"), zone));
        var repeated = Assert.Single(autumn, day => day.Count > 0);
        Assert.Equal((1, 2, 2), (repeated.Count, repeated.CompletedScans, repeated.StartHour));
        Assert.True(repeated.IsPartialDate);
    }

    [Fact]
    public void PresentationExposesExactFractionsLowerBoundsAndHonestZeroScale()
    {
        var data = DeviceInventoryData.Empty with { Revision = Guid.NewGuid() };
        var empty = Evidence([], 0) with { Revision = data.Revision };
        var unknown = NetworkActivityPresentation.Create(empty, data, 1, true, new());
        Assert.Contains("unavailable", unknown.Legend);
        Assert.All(unknown.Cells, cell => Assert.True(cell.Hatched));
        Assert.All(unknown.Cells, cell =>
        {
            Assert.Equal("", cell.Glyph(deviceStyle: false));
            Assert.False(cell.NeedsEvidenceMarker);
        });
        var zero = NetworkActivityPresentation.Create(empty with { Scans = [Scan("2026-11-06T12:00:00Z")] }, data, 1, false, new());
        Assert.Contains("0 only", zero.Legend);
        Assert.Contains(zero.Cells, cell => cell.Value == "0" && !cell.Hatched);
        Assert.All(zero.Cells.Where(cell => cell.Value == "0"), cell =>
        {
            Assert.Equal("0", cell.Glyph(deviceStyle: false));
            Assert.False(cell.NeedsEvidenceMarker);
        });
        var partial = NetworkActivityPresentation.Create(empty with
        {
            Scans = [Scan("2026-11-06T12:00:00Z") with { UnidentifiedResponses = 1 }]
        }, data, 1, false, new());
        Assert.Contains(partial.Cells, cell => cell.Value == "0" && cell.Hatched && cell.Details.Contains("At least 0"));
        Assert.All(partial.Cells.Where(cell => cell.Value == "0"), cell =>
        {
            Assert.Equal("0", cell.Glyph(deviceStyle: false));
            Assert.False(cell.NeedsEvidenceMarker);
        });
        Assert.Contains("lower bound 0 only", partial.Legend);
        Assert.DoesNotContain("no positive range", partial.Legend);
        Assert.Equal(0m, partial.Minimum);
        Assert.Equal(0m, partial.Maximum);
        Assert.Null(unknown.Minimum);
        Assert.Null(unknown.Maximum);
    }

    [Fact]
    public void ObservedRangeUses24To30WithPartialCountsAndRecomputesForGroupingAndFilters()
    {
        var scans = Enumerable.Range(24, 7).Select(count =>
            Scan($"2026-11-06T{count - 16:00}:00:00Z", Enumerable.Range(0, 30)
                .Select(index => index < count ? AnalyticsResponse.Responded : AnalyticsResponse.DidNotRespond).ToArray())
                with { UnidentifiedResponses = 1 }).ToArray();
        var evidence = Evidence(scans, 30);
        var room = Guid.NewGuid();
        var contributors = evidence.Devices.Select((device, index) => new ActivityContributor(device.Identity,
            index < 25 ? room : null, index < 25 ? DeviceType.Computer : DeviceType.Phone,
            index < 25 ? DeviceUsageCategory.Permanent : DeviceUsageCategory.Personal)).ToArray();
        NetworkActivityDisplay Display(int hours = 1, ActivityCountFilter? filter = null) =>
            NetworkActivityPresentation.Create(evidence, contributors, hours, false, filter ?? new());
        var display = Display();
        Assert.Equal((24m, 30m), (display.Minimum, display.Maximum));
        var cells = display.Cells.Where(cell => cell.Fraction is not null).ToArray();
        Assert.Equal(7, cells.Length);
        for (var index = 0; index < cells.Length; index++)
        {
            Assert.Equal((24 + index).ToString(), cells[index].Glyph(false));
            Assert.Equal(index / 6m, cells[index].Fraction);
            Assert.Contains($"At least {24 + index}", cells[index].Details);
            Assert.False(cells[index].NeedsEvidenceMarker);
        }
        Assert.Contains("24 to 30", display.Legend);
        Assert.Equal(new[] { 24m, 25.5m, 27m, 28.5m, 30m }, NetworkActivityPresentation.LegendValues(24, 30));
        var grouped = Display(3);
        Assert.Equal(new decimal?[] { 0, .5m, 1 }, grouped.Cells.Where(cell => cell.Fraction is not null).Select(cell => cell.Fraction));
        foreach (var filter in new[] { new ActivityCountFilter(RoomId: room),
            new ActivityCountFilter(Type: DeviceType.Computer), new ActivityCountFilter(Category: DeviceUsageCategory.Permanent) })
            Assert.Equal((24m, 25m), (Display(filter: filter).Minimum, Display(filter: filter).Maximum));
        var equal = Display(filter: new(Type: DeviceType.Phone, Category: DeviceUsageCategory.Permanent));
        Assert.Equal((0m, 0m), (equal.Minimum, equal.Maximum));
        Assert.All(equal.Cells.Where(cell => cell.Fraction is not null), cell => Assert.Equal(0m, cell.Fraction));
        Assert.Equal(new[] { 0m }, NetworkActivityPresentation.LegendValues(0, 0));
        var single = Display(4, new(room));
        Assert.Equal((25m, 25m), (single.Minimum, single.Maximum));
        Assert.All(single.Cells.Where(cell => cell.Fraction is not null), cell => Assert.Equal(.5m, cell.Fraction));
        Assert.Contains("25 only; one green shade", single.Legend);
        Assert.Equal(new[] { 25m }, NetworkActivityPresentation.LegendValues(25, 25));
    }

    [Fact]
    public void GapsFutureCurrentGroupedAndDstIntervalsRemainDistinct()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        var evidence = Evidence([Scan("2026-03-29T11:15:00Z", AnalyticsResponse.Responded)],
            1, DateTimeOffset.Parse("2026-03-29T11:30:00Z"), zone);
        var contributors = new[] { new ActivityContributor(Ids[0], null, DeviceType.Unknown, DeviceUsageCategory.Unclassified) };
        var display = NetworkActivityPresentation.Create(evidence, contributors, 1, false, new());
        var today = display.Cells.Where(cell => cell.RowLabel == "Sun 29 Mar").ToArray();
        Assert.Equal("-", today[2].Glyph(false));
        Assert.False(today[2].IsFuture);
        Assert.Contains("skipped DST hour", today[2].Details);
        Assert.Equal("", today[12].Glyph(false));
        Assert.Contains("No scan evidence", today[12].Details);
        Assert.False(today[12].IsFuture);
        Assert.Equal("1", today[13].Glyph(false));
        Assert.Contains("collected so far", today[13].Details);
        Assert.False(today[13].IsFuture);
        Assert.Equal("\u00B7", today[14].Glyph(false));
        Assert.Contains("has not occurred", today[14].Details);
        Assert.True(today[14].IsFuture);
        var grouped = NetworkActivityPresentation.Create(evidence, contributors, 4, false, new()).Cells
            .Single(cell => cell.RowLabel == "Sun 29 Mar" && cell.StartHour == 12);
        Assert.False(grouped.IsFuture);
        Assert.Equal("1", grouped.Glyph(false));
        Assert.Contains("collected so far", grouped.Details);
        Assert.Equal((1m, 1m), (display.Minimum, display.Maximum));

        var beforeJump = Evidence([], 1, DateTimeOffset.Parse("2026-03-29T00:30:00Z"), zone);
        var skippedStart = NetworkActivityPresentation.Create(beforeJump, contributors, 2, false, new()).Cells
            .Single(cell => cell.RowLabel == "Sun 29 Mar" && cell.StartHour == 2);
        Assert.True(skippedStart.IsApplicable);
        Assert.True(skippedStart.IsFuture);
        var repeated = Evidence([Scan("2026-10-25T00:30:00Z", AnalyticsResponse.Responded)],
            1, DateTimeOffset.Parse("2026-10-25T01:15:00Z"), zone);
        var repeatedHour = NetworkActivityPresentation.Create(repeated, contributors, 1, false, new()).Cells
            .Single(cell => cell.RowLabel == "Sun 25 Oct" && cell.StartHour == 2);
        Assert.False(repeatedHour.IsFuture);
        Assert.Equal("1", repeatedHour.Glyph(false));
    }

    [Fact]
    public void FractionalMeanKeepsExactNumeratorAndCurrentSevenDateClassification()
    {
        var evidence = Evidence([
            Scan("2026-10-14T12:00:00Z", AnalyticsResponse.Responded, AnalyticsResponse.DidNotRespond),
            Scan("2026-10-21T12:00:00Z", AnalyticsResponse.Responded, AnalyticsResponse.Responded),
            Scan("2026-11-06T09:00:00Z", AnalyticsResponse.DidNotRespond, AnalyticsResponse.Responded)
        ], 2);
        var data = DeviceInventoryData.Empty with
        {
            Revision = evidence.Revision,
            Devices = Ids.Take(2).ToDictionary(id => id.Id,
                id => new InventoryDevice(id.Id, new ImportedDeviceMetadata(), []))
        };
        var display = NetworkActivityPresentation.Create(evidence, data, 1, true, new());
        var wednesday = display.Cells.Single(cell => cell.RowLabel == "Wed" && cell.StartHour == 12);
        Assert.Equal("1.5", wednesday.Value);
        Assert.Contains("Sum 3 / 2 observed dates", wednesday.Details);
        Assert.Contains("Observed daily counts: 1, 2", wednesday.Details);
        Assert.Contains("2 / 4 applicable dates observed", wednesday.Details);
        Assert.True(wednesday.Hatched);
        Assert.Equal("1.5", wednesday.Glyph(deviceStyle: false));
        Assert.False(wednesday.NeedsEvidenceMarker);
        Assert.Equal((1m, 1.5m), (display.Minimum, display.Maximum));
        Assert.Equal(1m, wednesday.Fraction);
        var contributors = NetworkActivityPresentation.Contributors(data, evidence);
        Assert.Equal(DeviceUsageCategory.Guest, contributors[0].Category);
        Assert.Equal(DeviceUsageCategory.Permanent, contributors[1].Category);
        Assert.Equal(0m, NetworkActivityPresentation.Create(evidence, data, 1, false,
            new(Category: DeviceUsageCategory.Guest)).Cells.Single(cell =>
                cell.RowLabel == "Fri 6 Nov" && cell.StartHour == 9).Fraction);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 3)]
    public void WeekdayAveragesIncludeOneOrFivePartialDatesAtGroupedIntervals(int dates, int expectedMean)
    {
        var now = DateTimeOffset.Parse("2026-11-30T18:00:00Z");
        var scans = Enumerable.Range(0, dates).Select(index =>
            Scan($"2026-11-{2 + index * 7:00}T13:00:00Z", Enumerable.Range(0, 5)
                .Select(device => device <= index ? AnalyticsResponse.Responded : AnalyticsResponse.DidNotRespond).ToArray())
                with { UnidentifiedResponses = 1 }).ToArray();
        var evidence = Evidence(scans, 5, now);
        var contributors = evidence.Devices.Select(device => new ActivityContributor(device.Identity, null,
            DeviceType.Computer, DeviceUsageCategory.Permanent)).ToArray();
        var display = NetworkActivityPresentation.Create(evidence, contributors, 4, true, new());
        var monday = display.Cells.Single(cell => cell.RowLabel == "Mon" && cell.StartHour == 12);
        Assert.Equal(expectedMean.ToString(), monday.Value);
        Assert.Contains($"Average at least {expectedMean} observed devices", monday.Details);
        Assert.Contains($"Sum {dates * expectedMean} / {dates} observed dates", monday.Details);
        Assert.Contains($"{dates} / 5 applicable dates observed", monday.Details);
        Assert.Contains($"{dates} partial dates included", monday.Details);
        Assert.Contains($"{5 - dates} unknown dates excluded", monday.Details);
        Assert.True(monday.Hatched);
        Assert.Equal((expectedMean, expectedMean), (display.Minimum, display.Maximum));
        Assert.DoesNotContain("unavailable", display.Legend);
        var legacy = NetworkActivityPresentation.Create(evidence, contributors, 4, true, new(), networkStyle: false);
        Assert.Equal("", legacy.Cells.Single(cell => cell.RowLabel == "Mon" && cell.StartHour == 12).Value);
    }

    [Fact]
    public void ObservedWeekdayMeanIncludesZeroAndPartialCountsButNotMissingDates()
    {
        var evidence = Evidence([
            Scan("2026-10-14T12:00:00Z", AnalyticsResponse.DidNotRespond, AnalyticsResponse.DidNotRespond),
            Scan("2026-10-21T12:00:00Z", AnalyticsResponse.Responded, AnalyticsResponse.Responded) with { UnidentifiedResponses = 1 }
        ], 2);
        var contributors = evidence.Devices.Select(device => new ActivityContributor(device.Identity, null,
            DeviceType.Computer, DeviceUsageCategory.Permanent)).ToArray();
        var display = NetworkActivityPresentation.Create(evidence, contributors, 1, true, new());
        var wednesday = display.Cells.Single(cell => cell.RowLabel == "Wed" && cell.StartHour == 12);
        Assert.Equal("1", wednesday.Value);
        Assert.Contains("Sum 2 / 2 observed dates", wednesday.Details);
        Assert.Contains("Observed daily counts: 0, 2", wednesday.Details);
        Assert.Contains("1 exact dates; 1 partial dates included; 2 unknown dates excluded", wednesday.Details);
        var noEvidence = display.Cells.Single(cell => cell.RowLabel == "Wed" && cell.StartHour == 13);
        Assert.Equal("", noEvidence.Glyph(false));
        Assert.Null(noEvidence.Fraction);
        var filtered = NetworkActivityPresentation.Create(evidence, contributors, 1, true, new(Type: DeviceType.Phone));
        Assert.Equal("0", filtered.Cells.Single(cell => cell.RowLabel == "Wed" && cell.StartHour == 12).Value);
        Assert.Equal((0m, 0m), (filtered.Minimum, filtered.Maximum));
        var summary = NetworkActivity.ByWeekday(Count(evidence)).Single(day => day.Day == DayOfWeek.Wednesday && day.StartHour == 12);
        Assert.Equal(0m, summary.Mean);
        Assert.Equal(1m, summary.ObservedMean);
    }

    [Fact]
    public void AvailableAverageRowUsesDailySamplesRatherThanWeekdayMeansAndExcludesGaps()
    {
        var evidence = Evidence([
            Scan("2026-10-14T12:00:00Z", AnalyticsResponse.DidNotRespond, AnalyticsResponse.DidNotRespond),
            Scan("2026-10-21T12:00:00Z", AnalyticsResponse.Responded, AnalyticsResponse.Responded),
            Scan("2026-10-22T12:00:00Z", AnalyticsResponse.Responded, AnalyticsResponse.Responded) with { UnidentifiedResponses = 1 }
        ], 2);
        var contributors = evidence.Devices.Select(device => new ActivityContributor(device.Identity, null,
            DeviceType.Computer, DeviceUsageCategory.Permanent)).ToArray();
        foreach (var weekdays in new[] { false, true })
        {
            var display = NetworkActivityPresentation.Create(evidence, contributors, 1, weekdays, new());
            Assert.Equal(24, display.AverageCells.Count);
            var average = display.AverageCells.Single(cell => cell.StartHour == 12);
            Assert.Equal("1.3", average.Value);
            Assert.Contains("sum 4 / 3 observed dates; 1 partial dates included", average.Details);
            Assert.Contains("Average at least", average.Details);
            Assert.True(average.Hatched);
            var missing = display.AverageCells.Single(cell => cell.StartHour == 13);
            Assert.Equal("", missing.Glyph(false));
            Assert.Null(missing.Fraction);
            Assert.False(missing.IsFuture);
        }
        Assert.Empty(NetworkActivityPresentation.Create(evidence, contributors, 1, true, new(),
            networkStyle: false).AverageCells);
    }

    [Fact]
    public async Task CurrentMetadataOverridesVirtualAliasesAndNetworkIsolationUseProductionQuery()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fingvibe-network-count-{Guid.NewGuid():N}");
        try
        {
            var store = new DeviceInventoryStore(Path.Combine(directory, "inventory.sqlite"));
            const string mac = "001122000001", privateMac = "D0C907000001";
            ScanResult Response(string id, string address) => new(IPAddress.Parse(address), HostStatus.Alive, 1, TimeSpan.Zero,
                MacAddress: PhysicalAddress.Parse(id), VendorName: id == privateMac ? "Private" : "Example");
            ScanSnapshot Snapshot(DateTimeOffset time, string network, params ScanResult[] rows) =>
                new("192.0.2.0/24", time, rows) { NetworkId = network, ScanId = Guid.NewGuid() };
            var data = DeviceInventoryData.Empty;
            foreach (var scan in new[]
            {
                Snapshot(Now.AddDays(-40), "network-a", Response(mac, "192.0.2.1"), Response(privateMac, "192.0.2.2")),
                Snapshot(Now.AddDays(-1), "network-a", Response(mac, "192.0.2.1"), Response(mac, "192.0.2.3"), Response(privateMac, "192.0.2.2")),
                Snapshot(Now.AddMinutes(-1), "network-b", Response("001122000099", "192.0.2.99"))
            }) data = await store.SaveAsync(data.ObserveCompletedScan(scan.NetworkId, scan), data.Revision);
            var room = new ManagedRoom(Guid.NewGuid(), "Office", "OFF");
            data = await store.SaveAsync(data with
            {
                PeopleRooms = new PeopleRoomsData(rooms: [room], assignments: new Dictionary<string, DeviceAssignment>
                    { [mac] = new(RoomId: room.Id) }),
                Classifications = new Dictionary<string, DeviceClassificationOverride> { [mac] = new(Type: DeviceType.Computer) }
            }, data.Revision);
            data = await store.SaveAsync(data.SetUsageCategoryOverride(LogicalDeviceId.Mac(mac), DeviceUsageCategory.Guest), data.Revision);
            var evidence = await store.QueryAnalyticsAsync(new("network-a", "192.0.2.0/24", Now, 30, TimeZoneInfo.Utc, data.Revision));
            Assert.Equal(2, evidence.Devices.Count);
            Assert.Contains(evidence.Devices, device => device.Identity.Kind == "virtual");
            Assert.DoesNotContain(evidence.Devices, device => device.Identity == LogicalDeviceId.Mac(privateMac));
            var all = NetworkActivityPresentation.Create(evidence, data, 1, false, new());
            Assert.Equal(2, all.Contributors);
            Assert.Contains(all.Cells, cell => cell.Value == "2" && !cell.Hatched);
            var filtered = NetworkActivityPresentation.Create(evidence, data, 1, false,
                new(room.Id, Type: DeviceType.Computer, Category: DeviceUsageCategory.Guest));
            Assert.Equal(1, filtered.Contributors);
            Assert.Contains(filtered.Cells, cell => cell.Value == "1" && cell.Fraction == .5m);
            Assert.Contains("1 only", filtered.Legend);
            Assert.Throws<InvalidOperationException>(() => NetworkActivityPresentation.Create(evidence,
                data with { Revision = Guid.NewGuid() }, 1, false, new()));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void LinkedDeviceContributesOnceWithSharedTypeRoomAndUsage()
    {
        var evidence = Evidence([]);
        var linkedId = LogicalDeviceId.Linked(Guid.NewGuid());
        evidence = evidence with { Devices = [new(linkedId, Now.AddDays(-40), false)] };
        var room = new ManagedRoom(Guid.NewGuid(), "Office", "OFF");
        var person = new ManagedPerson(Guid.NewGuid(), "Owner", "OW");
        var linked = new LinkedDevice(Guid.Parse(linkedId.Id),
            [new(Ids[0].Id, Now.AddDays(-10)), new(Ids[1].Id, Now.AddDays(-10))],
            "Shared laptop", new(DeviceOperatingSystem.Windows, DeviceType.Computer),
            new("Shared laptop", new(DeviceOperatingSystem.Windows, DeviceType.Computer)),
            new(person.Id, room.Id), DeviceUsageCategory.Personal);
        var data = DeviceInventoryData.Empty with
        {
            Revision = evidence.Revision,
            Devices = Ids.Take(2).ToDictionary(id => id.Id,
                id => new InventoryDevice(id.Id, new ImportedDeviceMetadata(), [])),
            PeopleRooms = new PeopleRoomsData([person], [room]),
            LinkedDevices = [linked]
        };

        var contributors = NetworkActivityPresentation.Contributors(data, evidence);

        Assert.Equal(new ActivityContributor(linkedId, room.Id, DeviceType.Computer,
            DeviceUsageCategory.Personal), Assert.Single(contributors));
        var display = NetworkActivityPresentation.Create(evidence, contributors, 1, false, new());
        Assert.Equal(1, display.Contributors);
    }

    [Theory]
    [InlineData("mac")]
    [InlineData("linked")]
    [InlineData("virtual")]
    public void CurrentPersonAssignmentAndManualOverrideApplyToEveryLogicalIdentity(string kind)
    {
        var evidence = Evidence([]);
        var person = new ManagedPerson(Guid.NewGuid(), "Owner", "OW");
        var assignment = new DeviceAssignment(PersonId: person.Id);
        var observation = new DeviceObservation("network-a", "192.0.2.0/24", "192.0.2.1", null,
            "Example", DeviceClassification.Unknown, [], null, TimeSpan.Zero,
            Now.AddDays(-40), Now, Now, true);
        var data = DeviceInventoryData.Empty with
        {
            Revision = evidence.Revision,
            Devices = Ids.Take(2).ToDictionary(id => id.Id, id => new InventoryDevice(id.Id, new(), [observation])),
            PeopleRooms = new PeopleRoomsData([person])
        };
        LogicalDeviceId identity;
        if (kind == "linked")
        {
            var linked = new LinkedDevice(Guid.NewGuid(),
                [new(Ids[0].Id, Now.AddDays(-40)), new(Ids[1].Id, Now.AddDays(-40))],
                "Shared", new(), new("Shared", new()), assignment);
            data = data with { LinkedDevices = [linked] };
            identity = LogicalDeviceId.Linked(linked.Id);
        }
        else if (kind == "virtual")
        {
            var slot = new PrivateVirtualDevice(Guid.NewGuid(), "network-a", "192.0.2.0/24", "001122", 1,
                Ids[0].Id, Now, true, [new(Ids[0].Id, observation, false)], Assignment: assignment);
            data = data with { VirtualDevices = [slot] };
            identity = LogicalDeviceId.Virtual(slot.Id);
        }
        else
        {
            data = data with { PeopleRooms = data.PeopleRooms.AssignPerson(Ids[0].Id, person.Id) };
            identity = Ids[0];
        }
        evidence = evidence with { Devices = [new(identity, Now.AddDays(-40), false)] };
        Assert.Equal(DeviceUsageCategory.Personal, Assert.Single(NetworkActivityPresentation.Contributors(data, evidence)).Category);
        Assert.Equal(1, NetworkActivityPresentation.Create(evidence, data, 1, false,
            new(Category: DeviceUsageCategory.Personal)).Contributors);
        var overridden = data.SetUsageCategoryOverride(identity, DeviceUsageCategory.Guest);
        Assert.Equal(DeviceUsageCategory.Guest, Assert.Single(NetworkActivityPresentation.Contributors(overridden, evidence)).Category);
        Assert.Equal(0, NetworkActivityPresentation.Create(evidence, overridden, 1, false,
            new(Category: DeviceUsageCategory.Personal)).Contributors);
        var cleared = overridden.SetUsageCategoryOverride(identity, null);
        Assert.Equal(DeviceUsageCategory.Personal, Assert.Single(NetworkActivityPresentation.Contributors(cleared, evidence)).Category);
    }

    [Fact]
    public void CancellationAndContributorMisalignmentFailExplicitly()
    {
        var evidence = Evidence([]);
        var buckets = DeviceActivity.Group(evidence, 1);
        var contributors = evidence.Devices.Select(device => new ActivityContributor(device.Identity, null,
            DeviceType.Unknown, DeviceUsageCategory.Unclassified)).ToArray();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => NetworkActivity.Count(buckets, contributors, new(), cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => NetworkActivity.ByWeekday(Count(evidence), cancellation.Token));
        Assert.Throws<ArgumentException>(() => NetworkActivity.Count(buckets, contributors.Reverse().ToArray(), new()));
    }

    [Fact]
    public void ComparisonUsesSameClockAverageOrRowAverageAndSkipsGaps()
    {
        static DeviceActivityCell Cell(string row, int hour, decimal? value) =>
            new(row, "", hour, 12, true, AnalyticsResponse.Responded, null, false, "", "") { Measure = value };
        DeviceActivityCell[] average = [Cell("Available avg.", 0, 10m), Cell("Available avg.", 12, 20m)];
        DeviceActivityCell[] cells = [Cell("Mon", 0, 14m), Cell("Mon", 12, 18m), Cell("Tue", 0, null), Cell("Tue", 12, 25m)];

        var clock = ActivityComparer.Compare(average, cells, ActivityCompareMode.SameClock);
        Assert.Equal(-5m, clock[0]!.Delta);
        Assert.Equal(5m, clock[1]!.Delta);
        Assert.Equal(4m, clock[2]!.Delta);
        Assert.Null(clock[4]);
        Assert.Equal(5m, clock[5]!.Delta);

        var day = ActivityComparer.Compare(average, cells, ActivityCompareMode.SameDay);
        Assert.Equal(-5m, day[0]!.Delta);
        Assert.Equal(-2m, day[2]!.Delta);
        Assert.Equal(2m, day[3]!.Delta);
        Assert.Equal(0m, day[5]!.Delta);
    }
}
