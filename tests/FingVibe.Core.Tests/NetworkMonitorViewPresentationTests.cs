using System.Globalization;
using System.Net;
using FingVibe.App;
using FingVibe.Core.Models;
using FingVibe.Core.Networking;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class NetworkMonitorViewPresentationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 25, 0, TimeSpan.Zero);
    private static readonly LanNetwork Network = new("Ethernet", IPAddress.Parse("192.168.0.10"),
        IPAddress.Parse("192.168.0.0"), 24, true, IPAddress.Parse("192.168.0.1"));

    private static NetworkMonitorView View(NetworkMonitorState state, NetworkMonitorObservation? observation, string detail = "Status.",
        NetworkHealthAssessment? health = null) =>
        NetworkMonitorViewPresentation.Create(new(state, Now, null, observation, detail) { Health = health },
            Now, TimeZoneInfo.Utc, CultureInfo.InvariantCulture);

    private static NetworkHealthAssessment Health(NetworkHealthVerdict verdict, DateTimeOffset at, int recovery = 0) =>
        new(verdict, at, (verdict is NetworkHealthVerdict.Verifying or NetworkHealthVerdict.Problem)
            ? [new(NetworkHealthSymptomKind.HighLatency, NetworkMonitorTarget.Cloudflare, "High latency: Cloudflare 1.1.1.1 210 ms median (limit 150 ms)")]
            : [], recovery, 7, verdict == NetworkHealthVerdict.Uncertain ? ["More than one active network route is available."] : []);

    [Fact]
    public void OffWithoutResultStaysExplicitlyNotHealthy()
    {
        var view = View(NetworkMonitorState.Off, null, "Off. No background network checks are scheduled.");

        Assert.Equal(NetworkMonitorIndicatorKind.Off, view.Kind);
        Assert.Equal("Monitoring off", view.Title);
        Assert.Equal(NetworkMonitorViewPresentation.OffDetail, view.Detail);
        Assert.Equal("No raw check has completed yet.", view.LastCheck);
        Assert.Empty(view.Rows);
        Assert.Equal("Network monitoring: Monitoring off. No raw check has completed yet. Opens Network health.", view.IndicatorName);
        Assert.EndsWith("will not overwrite the file.", View(NetworkMonitorState.Off, null,
            "Off. No background network checks are scheduled. " + NetworkMonitorPresentation.LoadFailedMessage).Detail);
    }

    [Fact]
    public void StatesAndResultAgesStayDistinct()
    {
        var fresh = NetworkMonitorReviewFixture.Create(Network, Now.AddSeconds(-30));
        var old = NetworkMonitorReviewFixture.Create(Network, Now.AddMinutes(-3).AddSeconds(-1));
        var views = new[]
        {
            View(NetworkMonitorState.Off, null), View(NetworkMonitorState.Paused, fresh, health: Health(NetworkHealthVerdict.Problem, fresh.CompletedAt)),
            View(NetworkMonitorState.Waiting, null), View(NetworkMonitorState.Checking, null), View(NetworkMonitorState.Waiting, fresh),
            View(NetworkMonitorState.Waiting, old, health: Health(NetworkHealthVerdict.Healthy, old.CompletedAt)),
            View(NetworkMonitorState.Checking, fresh, health: Health(NetworkHealthVerdict.Learning, fresh.CompletedAt)),
            View(NetworkMonitorState.Waiting, fresh, health: Health(NetworkHealthVerdict.Healthy, fresh.CompletedAt)),
            View(NetworkMonitorState.Waiting, fresh, health: Health(NetworkHealthVerdict.Verifying, fresh.CompletedAt)),
            View(NetworkMonitorState.Waiting, fresh, health: Health(NetworkHealthVerdict.Problem, fresh.CompletedAt, 2)),
            View(NetworkMonitorState.Waiting, fresh, health: Health(NetworkHealthVerdict.Uncertain, fresh.CompletedAt))
        };

        Assert.Equal(Enum.GetValues<NetworkMonitorIndicatorKind>(), views.Select(view => view.Kind).ToArray());
        Assert.Equal(views.Length, views.Select(view => view.Title).Distinct().Count());
        Assert.Equal(
        [
            "Turn on monitoring or run diagnostics to check your connection.",
            "Background checks are paused, so there is no current health result.",
            "Waiting for the first background health check.",
            "Checking your connection in the background.",
            "Check results are available, but connection health has not been assessed.",
            "The last result is too old to show current connection health.",
            "No problems found while learning your connection's normal behavior.",
            "No problems found with your connection.",
            "Checking a possible connection problem before confirming it.",
            "A connection problem needs attention; open network health for details.",
            "Checks may use another connection, so the selected LAN's health is unconfirmed."
        ], views.Select(view => view.Summary).ToArray());
        Assert.Equal("Last raw check: today 09:24:30. Not current: monitoring is paused.", views[1].LastCheck);
        Assert.Equal("Last raw check: today 09:21:59. Not current: no newer result has been delivered.", views[5].LastCheck);
        Assert.StartsWith("No check has completed for over three minutes", views[5].Detail);
        Assert.StartsWith("No problems found. Learning normal latency: 7 of 20 healthy checks", views[6].Detail);
        Assert.StartsWith("High latency: Cloudflare 1.1.1.1 210 ms median (limit 150 ms). Checking again every 8 seconds", views[8].Detail);
        Assert.Contains("Recovery: 2 of 5 consecutive healthy checks.", views[9].Detail);
        Assert.Equal("Network monitoring: Problem confirmed. Last raw check: today 09:24:30. Opens Network health.", views[9].IndicatorName);
        Assert.StartsWith("This is a routing limitation, not a confirmed connection problem.", views[10].Detail);
        Assert.Contains("Status.", views[9].Detail);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AmbiguousRoutesExplainGreenCheckpointsWithoutClaimingHealthyOrFailed(bool allResponded)
    {
        var observation = NetworkMonitorReviewFixture.Create(Network, Now);
        if (allResponded)
        {
            observation = observation with
            {
                PingSamples = observation.PingSamples.Select(sample => sample with
                {
                    Observation = sample.Observation with { State = DiagnosticState.Responded, RoundtripMilliseconds = 3 }
                }).ToArray(),
                DnsObservations = observation.DnsObservations.Select(sample => sample with
                {
                    Observation = sample.Observation with { State = DiagnosticState.Responded, RoundtripMilliseconds = 9 }
                }).ToArray()
            };
        }
        var health = new NetworkHealthEvaluator().Evaluate(observation, "selected-lan", ambiguousRoute: true);
        var view = View(NetworkMonitorState.Waiting, observation, "Next check around 09:26.", health);

        Assert.Equal(NetworkMonitorIndicatorKind.Uncertain, view.Kind);
        Assert.Equal("Selected LAN health unconfirmed", view.Title);
        Assert.Contains("not a confirmed connection problem", view.Detail);
        Assert.Contains("Green checkpoints mean those probes received replies", view.Detail);
        Assert.Contains("do not prove which connection Windows used", view.Detail);
        Assert.Contains("another adapter or VPN", view.Detail);
        Assert.Contains("Next check around 09:26.", view.Detail);
        Assert.Equal(DiagnosticSummaryKind.Warning, view.DiagramSummary.Kind);
        Assert.Equal(view.Detail, view.DiagramSummary.Explanation);
        Assert.NotEmpty(view.Rows);
        Assert.Equal(allResponded ? DiagnosticState.Responded : DiagnosticState.Error,
            Assert.Single(view.DiagramObservations(), item => item.Checkpoint == DiagnosticCheckpoint.GoogleDns).State);
    }

    [Fact]
    public void RowsSummarizeEachTargetAndResolverWithoutAVerdict()
    {
        var rows = NetworkMonitorViewPresentation.Rows(NetworkMonitorReviewFixture.Create(Network, Now));

        Assert.Equal(
        [
            new("Gateway 192.168.0.1", "5/5 ping responses, 2-4 ms"),
            new("Cloudflare 1.1.1.1", "5/5 ping responses, 11-14 ms"),
            new("Google 8.8.8.8", "4/5 ping responses, 15-17 ms"),
            new("Windows DNS (may use cache)", "Resolved, 9 ms"),
            new("Cloudflare DNS", "Resolved, 15 ms"),
            new("Google DNS", "Error: Timed out after 2 seconds")
        ], rows);
    }

    [Theory]
    [InlineData(NetworkHealthVerdict.Verifying, DiagnosticSummaryKind.Warning)]
    [InlineData(NetworkHealthVerdict.Problem, DiagnosticSummaryKind.Problem)]
    public void DiagramKeepsLatencyAndRecoveryVerdictsEvenWhenPingsRespond(
        NetworkHealthVerdict verdict, DiagnosticSummaryKind expected)
    {
        var observation = NetworkMonitorReviewFixture.Create(Network, Now, problem: true);
        var view = View(NetworkMonitorState.Waiting, observation, health: Health(verdict, Now, recovery: 2));
        Assert.Equal(expected, view.DiagramSummary.Kind);
        Assert.Equal(view.Title, view.DiagramSummary.Status);
        Assert.Equal(view.Detail, view.DiagramSummary.Explanation);
        Assert.Contains("High latency", view.DiagramAttention(DiagnosticCheckpoint.CloudflarePing)?.Description);
        Assert.Null(view.DiagramAttention(DiagnosticCheckpoint.Gateway));
        Assert.Equal(DiagnosticState.Responded, Assert.Single(view.DiagramObservations(),
            item => item.Checkpoint == DiagnosticCheckpoint.CloudflarePing).State);
        var recovered = View(NetworkMonitorState.Waiting, observation, health: Health(NetworkHealthVerdict.Healthy, Now));
        Assert.Null(recovered.DiagramAttention(DiagnosticCheckpoint.CloudflarePing));
        Assert.Equal(DiagnosticSummaryKind.Good, recovered.DiagramSummary.Kind);
    }

    [Fact]
    public void DiagramPreservesPartialPingFailuresAndEachDnsOutcome()
    {
        var view = View(NetworkMonitorState.Waiting, NetworkMonitorReviewFixture.Create(Network, Now));
        var diagram = view.DiagramObservations();
        var google = Assert.Single(diagram, item => item.Checkpoint == DiagnosticCheckpoint.GooglePing);
        Assert.Equal(DiagnosticState.Unanswered, google.State);
        Assert.Contains("4/5", google.Detail);
        Assert.Equal(DiagnosticState.Responded, Assert.Single(diagram,
            item => item.Checkpoint == DiagnosticCheckpoint.ConfiguredDns).State);
        Assert.Equal(DiagnosticState.Error, Assert.Single(diagram,
            item => item.Checkpoint == DiagnosticCheckpoint.GoogleDns).State);
    }

    [Fact]
    public void InterruptedMonitorCheckDoesNotHideTheConfirmedProblemDuringManualDiagnostics()
    {
        var observation = NetworkMonitorReviewFixture.Create(Network, Now) with { Cancelled = true };
        var view = View(NetworkMonitorState.Waiting, observation, health: Health(NetworkHealthVerdict.Problem, Now));
        Assert.True(view.HasCurrentEvidence);
        Assert.Equal(DiagnosticSummaryKind.Problem, view.DiagramSummary.Kind);
        Assert.NotNull(view.DiagramAttention(DiagnosticCheckpoint.CloudflarePing));
        Assert.Empty(view.DiagramObservations());
    }

    [Theory]
    [InlineData(NetworkMonitorState.Off, false)]
    [InlineData(NetworkMonitorState.Paused, false)]
    [InlineData(NetworkMonitorState.Waiting, true)]
    [InlineData(NetworkMonitorState.Checking, true)]
    public void DiagramUsesOnlyCurrentCompletedMonitoringEvidence(NetworkMonitorState state, bool current)
    {
        var observation = NetworkMonitorReviewFixture.Create(Network, Now);
        var view = View(state, observation);
        Assert.Equal(current, view.HasCurrentEvidence);
        Assert.Equal(current, view.DiagramObservations().Count > 0);
        Assert.Empty(View(state, observation with { Cancelled = true }).DiagramObservations());
        Assert.Empty(View(state, observation with { CompletedAt = Now.AddMinutes(-4) }).DiagramObservations());
    }
}
