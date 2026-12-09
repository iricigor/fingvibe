using FingVibe.Core.Networking;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class ServiceStatusPresentationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 25, 0, TimeSpan.Zero);

    [Fact]
    public void CatalogHasTheApprovedSixProviderPairs()
    {
        var entries = ServiceStatusCatalog.Entries;
        Assert.Equal(12, entries.Count);
        Assert.Equal(12, entries.Select(entry => entry.Id).Distinct().Count());
        foreach (var provider in entries.GroupBy(entry => entry.Provider))
        {
            Assert.Equal([ServiceStatusCategory.Consumer, ServiceStatusCategory.Infrastructure],
                provider.Select(entry => entry.Category).ToArray());
        }
        Assert.Equal(["Microsoft", "Google", "Amazon", "Cloudflare", "Apple", "GitHub"],
            entries.Select(entry => entry.Provider).Distinct().ToArray());
        Assert.All(entries, entry => Assert.Equal(Uri.UriSchemeHttps, entry.Link.Scheme));
    }

    [Fact]
    public void ControlledFixtureDistinguishesEveryPresentationState()
    {
        var rows = ServiceStatusPresentation.Rows(ControlledServiceStatusSource.Create(Now), Now);

        Assert.Equal(
        [
            ProviderReportState.NoIncidents, ProviderReportState.Incident, ProviderReportState.Unavailable,
            ProviderReportState.Stale, ProviderReportState.Malformed
        ], rows.Select(row => row.State).Distinct().Order().ToArray());
        var headlines = rows.GroupBy(row => row.State).ToDictionary(group => group.Key,
            group => Assert.Single(group.Select(row => row.Headline).Distinct()));
        Assert.Equal(5, headlines.Values.Distinct().Count());
        var incident = Assert.Single(rows, row => row.State == ProviderReportState.Incident);
        Assert.Equal(("Degraded service", "Example: europe-west1", "Provider updated 09:21", "View incident"),
            (incident.Headline, incident.Detail, incident.TimestampLine, incident.LinkLabel));
        Assert.All(rows.Where(row => row.State is ProviderReportState.Unavailable or ProviderReportState.Stale
            or ProviderReportState.Malformed), row => Assert.Equal(ServiceStatusTone.Attention, row.Tone));
        Assert.Equal("1 incident reported · 3 feeds without current data", ServiceStatusPresentation.Summary(rows));
        Assert.Equal("Updated now", ServiceStatusPresentation.RetrievalText(ControlledServiceStatusSource.Create(Now), Now));
    }

    [Fact]
    public async Task UnconnectedSourceNeverPresentsHealth()
    {
        var snapshot = await new UnconnectedServiceStatusSource().GetReportsAsync(false, CancellationToken.None);
        var rows = ServiceStatusPresentation.Rows(snapshot, Now);

        Assert.DoesNotContain(rows, row => row.Tone == ServiceStatusTone.Good);
        Assert.Equal(12, rows.Count(row => row.State == ProviderReportState.NotConnected));
        Assert.Equal("12 entries not monitored", ServiceStatusPresentation.Summary(rows));
        Assert.Equal("Not retrieved yet", ServiceStatusPresentation.RetrievalText(snapshot, Now));
        var overview = ServiceStatusPresentation.Overview(snapshot, rows, Now);
        Assert.Equal(("Not checked yet", ServiceStatusTone.Neutral), (overview.Headline, overview.Tone));
    }

    [Fact]
    public void EveryCatalogEntryIsMonitoredThroughAnOfficialFeed()
    {
        Assert.All(ServiceStatusCatalog.Entries, entry => Assert.Equal(ServiceStatusSourceKind.OfficialFeed, entry.SourceKind));
        Assert.DoesNotContain(ServiceStatusCatalog.Entries, entry => entry.Id == "amazon-shopping");
        Assert.Equal("Ring", ServiceStatusCatalog.Entries.Single(entry => entry.Id == "amazon-ring").Service);
    }

    [Fact]
    public void AttentionCountsProvidersAndRowsCarryCompactProviderTime()
    {
        var rows = ServiceStatusPresentation.Rows(ControlledServiceStatusSource.Create(Now), Now);

        Assert.Equal(3, ServiceStatusPresentation.AttentionProviderCount(rows));
        Assert.Equal("4 minutes ago", rows.Single(row => row.Entry.Id == "google-cloud").ProviderTime);
        Assert.Null(rows.Single(row => row.Entry.Id == "github-actions").ProviderTime);
        Assert.Null(rows.Single(row => row.Entry.Id == "cloudflare-network").ProviderTime);
    }

    [Fact]
    public void DirectoryCountsOnlyCurrentAllClearReports()
    {
        var snapshot = ControlledServiceStatusSource.Create(Now);
        Assert.Equal("8 services with no incidents reported",
            ServiceStatusPresentation.DirectorySummary(ServiceStatusPresentation.Rows(snapshot, Now)));

        var rows = ServiceStatusCatalog.Entries.Select((entry, index) => ServiceStatusPresentation.Row(entry,
            new ProviderReport(entry.Id, index == 0 ? ProviderReportState.NoIncidents : ProviderReportState.Incident), Now)).ToList();
        Assert.Equal("1 service with no incidents reported", ServiceStatusPresentation.DirectorySummary(rows));
        Assert.Equal("No current all-clear reports",
            ServiceStatusPresentation.DirectorySummary(ServiceStatusPresentation.Rows(
                ServiceStatusPresentation.MarkStale(snapshot, Now), Now)));
        Assert.Equal("No current all-clear reports",
            ServiceStatusPresentation.DirectorySummary(ServiceStatusPresentation.Rows(null, Now)));
    }

    [Fact]
    public void OverviewSummarizesAttentionOrAllClear()
    {
        var snapshot = ControlledServiceStatusSource.Create(Now);
        var attention = ServiceStatusPresentation.Overview(snapshot, ServiceStatusPresentation.Rows(snapshot, Now), Now);
        Assert.Equal(("3 providers need attention", ServiceStatusTone.Attention), (attention.Headline, attention.Tone));
        Assert.Equal("1 incident reported · 3 feeds without current data. Updated now.", attention.Detail);

        var clear = snapshot with
        {
            Reports = [.. ServiceStatusCatalog.Entries.Select(entry => new ProviderReport(entry.Id, ProviderReportState.NoIncidents))]
        };
        var overview = ServiceStatusPresentation.Overview(clear, ServiceStatusPresentation.Rows(clear, Now), Now);
        Assert.Equal(("No incidents reported", ServiceStatusTone.Good), (overview.Headline, overview.Tone));
    }

    [Theory]
    [InlineData(-60, "now")]
    [InlineData(0, "now")]
    [InlineData(59, "now")]
    [InlineData(60, "now")]
    [InlineData(119, "now")]
    [InlineData(120, "2 minutes ago")]
    [InlineData(3599, "59 minutes ago")]
    [InlineData(3600, "1 hour ago")]
    [InlineData(7200, "2 hours ago")]
    [InlineData(86400, "1 day ago")]
    [InlineData(172800, "2 days ago")]
    public void RelativeTimesUseWholeUnitsAndKeepExactProviderTimeInDetails(int seconds, string expected)
    {
        var updated = Now.AddSeconds(-seconds);
        var row = ServiceStatusPresentation.Row(ServiceStatusCatalog.Entries[0],
            new ProviderReport(ServiceStatusCatalog.Entries[0].Id, ProviderReportState.NoIncidents, ProviderUpdated: updated), Now);
        var snapshot = new ServiceStatusSnapshot([], updated);

        Assert.Equal(expected, row.ProviderTime);
        Assert.Equal($"Updated {expected}", ServiceStatusPresentation.RetrievalText(snapshot, Now));
        Assert.StartsWith("Provider updated ", row.TimestampLine);
        Assert.Contains(updated.ToString("HH:mm"), row.TimestampLine);
        Assert.Equal("\u2713", row.CompactHeadline);
        Assert.Contains("No incidents reported", row.AccessibleName);
    }

    [Fact]
    public async Task RelativeTimesAdvanceWithoutRetrievingAgain()
    {
        var time = new FakeTimeProvider(Now);
        time.SetLocalTimeZone(TimeZoneInfo.Utc);
        var source = new SequenceSource(ControlledServiceStatusSource.Create(Now));
        var model = new ServiceStatusPageModel(source, time);
        await model.LoadAsync(false, CancellationToken.None);
        var incident = model.AllRows.Single(row => row.Entry.Id == "google-cloud");
        Assert.Equal(incident.Headline, incident.CompactHeadline);
        time.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal("Updated 2 minutes ago", model.RetrievalText);
        Assert.Equal("6 minutes ago", model.AllRows.Single(row => row.Entry.Id == "google-cloud").ProviderTime);
        Assert.Equal([false], source.Requests);
    }

    [Fact]
    public async Task FailedRefreshKeepsReportsButMarksThemOutdated()
    {
        var time = new FakeTimeProvider(Now);
        time.SetLocalTimeZone(TimeZoneInfo.Utc);
        var source = new SequenceSource(ControlledServiceStatusSource.Create(Now));
        var model = new ServiceStatusPageModel(source, time);
        await model.LoadAsync(false, CancellationToken.None);
        time.Advance(TimeSpan.FromMinutes(7));

        await model.LoadAsync(true, CancellationToken.None);

        Assert.Equal([false, true], source.Requests);
        Assert.Contains("Provider reports could not be retrieved: offline", model.RequestError);
        Assert.DoesNotContain(model.AllRows, row => row.State is ProviderReportState.NoIncidents or ProviderReportState.Incident);
        var azure = Assert.Single(model.AllRows, row => row.Entry.Id == "microsoft-azure");
        Assert.Equal(("Report outdated", "Retained from 09:25 - not current", "Refresh failed at 09:32"),
            (azure.Headline, azure.Detail, azure.TimestampLine));
    }

    private sealed class SequenceSource(ServiceStatusSnapshot first) : IServiceStatusSource
    {
        public List<bool> Requests { get; } = [];

        public Task<ServiceStatusSnapshot> GetReportsAsync(bool refresh, CancellationToken cancellationToken)
        {
            Requests.Add(refresh);
            return Requests.Count == 1 ? Task.FromResult(first) : throw new HttpRequestException("offline");
        }
    }
}
