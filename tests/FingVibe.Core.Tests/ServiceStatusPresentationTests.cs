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
        Assert.Equal("Updated today, 09:25", ServiceStatusPresentation.RetrievalText(ControlledServiceStatusSource.Create(Now), Now));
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
    public void NeedsAttentionKeepsWholeProvidersWithAnyAttentionEntry()
    {
        var rows = ServiceStatusPresentation.Rows(ControlledServiceStatusSource.Create(Now), Now);

        Assert.Equal(12, ServiceStatusPresentation.Filter(rows, ServiceStatusFilter.All).Count);
        var attention = ServiceStatusPresentation.Filter(rows, ServiceStatusFilter.NeedsAttention);
        Assert.Equal(["Google", "Cloudflare", "GitHub"], attention.Select(row => row.Entry.Provider).Distinct().ToArray());
        Assert.Equal(6, attention.Count);
        Assert.Equal((6, 3), (ServiceStatusPresentation.ProviderCount(rows), ServiceStatusPresentation.AttentionProviderCount(rows)));
    }

    [Fact]
    public void OverviewSummarizesAttentionOrAllClear()
    {
        var snapshot = ControlledServiceStatusSource.Create(Now);
        var attention = ServiceStatusPresentation.Overview(snapshot, ServiceStatusPresentation.Rows(snapshot, Now), Now);
        Assert.Equal(("3 providers need attention", ServiceStatusTone.Attention), (attention.Headline, attention.Tone));
        Assert.Equal("1 incident reported · 3 feeds without current data. Updated today, 09:25.", attention.Detail);

        var clear = snapshot with
        {
            Reports = [.. ServiceStatusCatalog.Entries.Select(entry => new ProviderReport(entry.Id, ProviderReportState.NoIncidents))]
        };
        var overview = ServiceStatusPresentation.Overview(clear, ServiceStatusPresentation.Rows(clear, Now), Now);
        Assert.Equal(("No incidents reported", ServiceStatusTone.Good), (overview.Headline, overview.Tone));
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
