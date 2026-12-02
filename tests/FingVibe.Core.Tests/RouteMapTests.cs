using System.Net;
using FingVibe.App;
using FingVibe.Core.RouteMap;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class RouteMapTracerTests
{
    [Fact]
    public async Task TracesThreeProbesPerHopAndStopsWhenTheTracedAddressReplies()
    {
        var fixture = RouteMapReviewFixture.Create("multi-country", TimeSpan.Zero);
        var reported = new List<int>();

        var result = await new RouteTracer(fixture).TraceAsync(fixture.Destination, fixture.Target,
            new SynchronousProgress<RouteHop>(hop => reported.Add(hop.Number)), CancellationToken.None);

        Assert.Equal(RouteTraceOutcome.Reached, result.Outcome);
        Assert.Equal(Enumerable.Range(1, 18), reported);
        Assert.All(result.Hops, hop => Assert.Equal(RouteTracer.ProbesPerHop, hop.Probes.Count));
        Assert.Equal(3, result.Hops[6].Timeouts);
        Assert.Equal("40 ms *", RouteAnalyzer.FormatRoundtripRange(result.Hops[14]));
        Assert.Equal("* * *", RouteAnalyzer.FormatRoundtripRange(result.Hops[6]));
        Assert.Equal(IPAddress.Parse("130.206.13.20"), result.Hops[^1].Responder);
    }

    [Fact]
    public async Task UnreachedTraceStopsAfterThirtyHopsAndDocumentsTheWorstCase()
    {
        var fixture = RouteMapReviewFixture.Create("unreached", TimeSpan.Zero);

        var result = await new RouteTracer(fixture).TraceAsync(fixture.Destination, fixture.Target, null, CancellationToken.None);

        Assert.Equal(RouteTraceOutcome.NotReached, result.Outcome);
        Assert.Equal(RouteTracer.MaximumHops, result.Hops.Count);
        Assert.Equal(TimeSpan.FromSeconds(67.5), RouteTracer.WorstCaseDuration);
    }

    [Fact]
    public async Task EchoReplyFromAnotherAddressDoesNotReachTheDestination()
    {
        var probe = new ScriptedProbe(_ => new(RouteProbeStatus.Reached, IPAddress.Parse("203.0.113.9"), 5));

        var result = await new RouteTracer(probe).TraceAsync("example.com", IPAddress.Parse("198.51.100.1"), null, CancellationToken.None);

        Assert.Equal(RouteTraceOutcome.NotReached, result.Outcome);
        Assert.All(result.Hops, hop => Assert.False(hop.IsReached));
    }

    [Fact]
    public async Task CancellationStopsProbingAndKeepsMeasuredHops()
    {
        using var cancellation = new CancellationTokenSource();
        var probe = new ScriptedProbe(ttl =>
        {
            if (ttl == 3) cancellation.Cancel();
            return new(RouteProbeStatus.TtlExpired, IPAddress.Parse($"203.0.113.{ttl}"), 1);
        });

        var result = await new RouteTracer(probe).TraceAsync("example.com", IPAddress.Parse("198.51.100.1"), null, cancellation.Token);

        Assert.Equal(RouteTraceOutcome.Cancelled, result.Outcome);
        Assert.Equal(2, result.Hops.Count);
        Assert.True(probe.Calls <= 7);
    }

    [Theory]
    [InlineData("www.rediris.es", true, "www.rediris.es")]
    [InlineData(" WWW.Example.COM. ", true, "www.example.com")]
    [InlineData("130.206.13.20", true, "130.206.13.20")]
    [InlineData("bücher.example", true, "bücher.example")]
    [InlineData("", false, null)]
    [InlineData("https://www.example.com/path", false, null)]
    [InlineData("www.example.com:443", false, null)]
    [InlineData("2001:db8::1", false, null)]
    [InlineData("300.1.1.1", false, null)]
    [InlineData("1.2.3", false, null)]
    [InlineData("-bad-.example", false, null)]
    [InlineData("two words", false, null)]
    public void ValidatesHostnamesAndIpv4Addresses(string input, bool valid, string? expected)
    {
        Assert.Equal(valid, RouteDestination.TryParse(input, out var destination, out var error));
        if (valid) Assert.Equal(expected, destination);
        else Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("192.168.1.1", RouteAddressScope.Private)]
    [InlineData("10.20.30.40", RouteAddressScope.Private)]
    [InlineData("172.31.0.1", RouteAddressScope.Private)]
    [InlineData("172.32.0.1", RouteAddressScope.Public)]
    [InlineData("100.64.0.1", RouteAddressScope.SharedCgnat)]
    [InlineData("100.127.255.254", RouteAddressScope.SharedCgnat)]
    [InlineData("100.128.0.1", RouteAddressScope.Public)]
    [InlineData("169.254.1.1", RouteAddressScope.Special)]
    [InlineData("130.206.13.20", RouteAddressScope.Public)]
    public void ClassifiesAddressesThatCanNeverBeLocated(string address, RouteAddressScope expected) =>
        Assert.Equal(expected, RouteAddressClassifier.Classify(IPAddress.Parse(address)));

    private sealed class ScriptedProbe(Func<int, RouteProbeReply> reply) : IRouteProbe
    {
        public int Calls { get; private set; }

        public Task<RouteProbeReply> ProbeAsync(IPAddress target, int ttl, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(reply(ttl));
        }
    }

    private sealed class SynchronousProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}

public sealed class RouteMapAnalysisTests
{
    private static async Task<RouteAnalysis> AnalyzeAsync(string name, CdnClassifier? cdn = null)
    {
        var fixture = RouteMapReviewFixture.Create(name, TimeSpan.Zero);
        var trace = await new RouteTracer(fixture).TraceAsync(fixture.Destination, fixture.Target, null, CancellationToken.None);
        return RouteAnalyzer.Analyze(trace, fixture, cdn ?? CdnClassifier.LoadBundled());
    }

    [Fact]
    public async Task ReferenceTraceStartsAtTheFirstLocatedPublicHopAndFlagsOnlyNewark()
    {
        var analysis = await AnalyzeAsync("multi-country");

        Assert.Equal(3, analysis.StartHopNumber);
        var suspicious = Assert.Single(analysis.Suspicious);
        Assert.Equal(6, suspicious.Number);
        Assert.Equal("Newark", suspicious.Location!.City);
        Assert.InRange(suspicious.MinimumPlausibleRoundtrip!.Value, 42.5, 43.5);
        Assert.All(analysis.Hops.Where(hop => hop.Number != 6), hop => Assert.False(hop.IsSuspicious));
        Assert.Null(analysis.Hops[0].Location);
        Assert.Null(analysis.Hops[1].Location);
        Assert.Equal(18, analysis.Destination!.Number);
    }

    [Fact]
    public void AnycastAddressLocatedFarAwayIsFlagged()
    {
        var lookup = new FakeLookup
        {
            ["185.8.164.3"] = new("Prague", null, "CZ", "Czechia", 50.0755, 14.4378),
            ["104.16.1.1"] = new("Toronto", null, "CA", "Canada", 43.6532, -79.3832)
        };
        var trace = Trace(("185.8.164.3", 2), ("104.16.1.1", 3));

        var analysis = RouteAnalyzer.Analyze(trace, lookup, null);

        Assert.True(analysis.Hops[1].IsSuspicious);
    }

    [Theory]
    [InlineData(200, 0)]
    [InlineData(500, 2.0014)]
    public void LightSpeedFloorIgnoresTheFirst200Km(double km, double expected) =>
        Assert.Equal(expected, RouteAnalyzer.MinimumPlausibleRoundtrip(km), 3);

    [Fact]
    public void FloorEqualToMeasuredPlusAllowanceIsNotFlaggedButAnythingAboveIs()
    {
        var start = new RouteLocation("Start", null, null, null, 0, 0);
        var hop = new RouteHop(2, [new(RouteProbeStatus.TtlExpired, IPAddress.Parse("8.8.4.4"), 1)]);
        var atBoundary = new RouteHopAnalysis(hop, RouteAddressScope.Public, start, null, null, 1099.37, 6);
        var above = atBoundary with { MinimumPlausibleRoundtrip = 6.01 };

        Assert.False(atBoundary.IsSuspicious);
        Assert.True(above.IsSuspicious);
    }

    [Fact]
    public void WithoutALocatedPublicHopThereIsNoStartAndNoSuspiciousCheck()
    {
        var lookup = new FakeLookup();
        var trace = Trace(("192.168.1.1", 1), ("100.64.0.1", 2), ("8.8.8.8", 3));

        var analysis = RouteAnalyzer.Analyze(trace, lookup, null);

        Assert.Null(analysis.StartHopNumber);
        Assert.Null(analysis.Start);
        Assert.Empty(analysis.Suspicious);
        Assert.Empty(analysis.MappedHops(excludeSuspicious: true));
    }

    [Fact]
    public void PrivateAndSharedHopsAreNeverLocatedEvenIfALookupWouldAnswer()
    {
        var lookup = new FakeLookup
        {
            ["192.168.1.1"] = new("Nowhere", null, null, null, 1, 1),
            ["100.64.0.1"] = new("Nowhere", null, null, null, 1, 1)
        };

        var analysis = RouteAnalyzer.Analyze(Trace(("192.168.1.1", 1), ("100.64.0.1", 2)), lookup, null);

        Assert.All(analysis.Hops, hop => Assert.Null(hop.Location));
        Assert.Null(analysis.StartHopNumber);
    }

    [Fact]
    public async Task CdnDestinationIsLabelledFromAsnAndPublishedRanges()
    {
        var analysis = await AnalyzeAsync("cdn");

        var destination = analysis.Destination!;
        Assert.Equal(CdnClassifier.CloudFront, destination.Cdn);
        Assert.Equal(3, analysis.StartHopNumber);
        Assert.All(analysis.Hops.Where(hop => hop.Number != 10), hop => Assert.Null(hop.Cdn));
    }

    [Theory]
    [InlineData("13.227.224.215", 16509, "CloudFront")]
    [InlineData("3.5.140.2", 16509, null)]
    [InlineData("13.107.246.40", 8075, "Microsoft")]
    [InlineData("20.50.2.1", 8075, null)]
    [InlineData("104.16.1.1", 13335, "Cloudflare")]
    [InlineData("151.101.1.1", 54113, "Fastly")]
    [InlineData("23.1.2.3", 20940, "Akamai")]
    [InlineData("157.240.1.1", 32934, "Meta")]
    [InlineData("142.250.1.1", 15169, "Google")]
    [InlineData("34.0.0.10", 15169, null)]
    [InlineData("130.206.13.20", 766, null)]
    public void ClassifiesOnlyTheKnownCdnSet(string address, long asn, string? expected)
    {
        var provider = CdnClassifier.LoadBundled().Classify(IPAddress.Parse(address), new(asn, null));

        Assert.Equal(expected, provider?.ShortName);
    }

    [Theory]
    [InlineData(new[] { 3, 4, 5 }, "3–5")]
    [InlineData(new[] { 10, 3, 5, 4 }, "3–5, 10")]
    [InlineData(new[] { 9 }, "9")]
    [InlineData(new[] { 12, 13, 15, 16, 18 }, "12–13, 15–16, 18")]
    public void FormatsHopRanges(int[] hops, string expected) => Assert.Equal(expected, RouteAnalyzer.FormatHopRanges(hops));

    [Fact]
    public async Task OverlappingHopsShareOneStopAndStartAndDestinationAreEmphasized()
    {
        var analysis = await AnalyzeAsync("multi-country");
        var viewport = MapViewport.World(1000, 700) with { Scale = 6000, CenterX = MapProjection.Project(48, 8).X, CenterY = MapProjection.Project(48, 8).Y };

        var drawing = RouteStopLayout.Build(analysis, excludeSuspicious: true, ToScreen(viewport), 16);

        var start = Assert.Single(drawing.Stops, stop => stop.Role == RouteStopRole.Start);
        Assert.Equal("3–5", start.HopRanges);
        Assert.Equal("Prague · Start · hops 3–5", start.Label);
        var destination = Assert.Single(drawing.Stops, stop => stop.Role == RouteStopRole.Destination);
        Assert.Equal("Madrid · Destination · hops 15–16, 18", destination.Label);
        Assert.Contains(drawing.Stops, stop => stop.Label == "12–13 · Marseille");
        Assert.DoesNotContain(drawing.Stops, stop => stop.City == "Newark");
        Assert.Equal(RouteLinkStyle.Gap, drawing.Links[0].Style);
        Assert.Equal(RouteLinkStyle.Solid, drawing.Links[1].Style);
    }

    [Fact]
    public async Task ShowingSuspiciousHopsDrawsThemWithAmberLinks()
    {
        var analysis = await AnalyzeAsync("multi-country");
        var viewport = MapViewport.World(1000, 700);

        var drawing = RouteStopLayout.Build(analysis, excludeSuspicious: false, ToScreen(viewport), 16);

        var newark = drawing.Stops.Select((stop, index) => (stop, index)).Single(item => item.stop.City == "Newark").index;
        Assert.All(drawing.Links.Where(link => link.From == newark || link.To == newark),
            link => Assert.Equal(RouteLinkStyle.Suspicious, link.Style));
    }

    [Fact]
    public async Task SharedStartAndDestinationStopIsLabelledAsBoth()
    {
        var analysis = await AnalyzeAsync("cdn");
        var viewport = MapViewport.Fit([MapProjection.Project(50.08, 14.44)], 1000, 700, 40);

        var drawing = RouteStopLayout.Build(analysis, true, ToScreen(viewport), 16);

        var stop = Assert.Single(drawing.Stops);
        Assert.Equal(RouteStopRole.StartAndDestination, stop.Role);
        Assert.Equal("Prague · Start and destination · hops 3–5, 10", stop.Label);
        Assert.Equal(CdnClassifier.CloudFront, stop.Cdn);
        Assert.Empty(drawing.Links);
    }

    [Fact]
    public async Task UnreachedDestinationIsNotStyledAsTheDestination()
    {
        var analysis = await AnalyzeAsync("unreached");

        var drawing = RouteStopLayout.Build(analysis, true, ToScreen(MapViewport.World(1000, 700) with { Scale = 4000 }), 16);

        Assert.Null(analysis.Destination);
        Assert.DoesNotContain(drawing.Stops, stop => stop.Role is RouteStopRole.Destination or RouteStopRole.StartAndDestination);
        Assert.Equal("5 · London", drawing.Stops[^1].Label);
    }

    private static Func<RouteLocation, MapPoint> ToScreen(MapViewport viewport) =>
        location => viewport.ToScreen(MapProjection.Project(location.Latitude, location.Longitude));

    private static RouteTraceResult Trace(params (string Address, double Rtt)[] hops) =>
        new("example", IPAddress.Parse(hops[^1].Address),
            hops.Select((hop, index) => new RouteHop(index + 1,
                [new(RouteProbeStatus.TtlExpired, IPAddress.Parse(hop.Address), hop.Rtt)])).ToArray(),
            RouteTraceOutcome.NotReached);

    private sealed class FakeLookup : Dictionary<string, RouteLocation>, IRouteGeoLookup
    {
        public RouteLocation? Locate(IPAddress address) => TryGetValue(address.ToString(), out var location) ? location : null;
        public RouteOperator? FindOperator(IPAddress address) => null;
    }
}

public sealed class RouteMapGeometryTests
{
    private static readonly MapPoint[] Zigzag =
        [new(100, 400), new(300, 120), new(330, 420), new(600, 380), new(620, 100), new(900, 300)];

    [Fact]
    public void SmoothCurvesPassThroughEveryStopWithCappedHandlesAndNoLoops()
    {
        var segments = RouteCurveBuilder.Build(Zigzag, smooth: true);

        Assert.Equal(Zigzag.Length - 1, segments.Count);
        for (var index = 0; index < segments.Count; index++)
        {
            var segment = segments[index];
            Assert.Equal(Zigzag[index], segment.Start);
            Assert.Equal(Zigzag[index + 1], segment.End);
            var shorter = Math.Min(segment.End.DistanceTo(segment.Start),
                index > 0 ? Zigzag[index].DistanceTo(Zigzag[index - 1]) : double.MaxValue);
            Assert.True(segment.Control1.DistanceTo(segment.Start) <= RouteCurveBuilder.HandleCap * shorter + 1e-9);
            var chord = (segment.End - segment.Start).Normalized;
            var progress = segment.Sample(64).Select(point => (point - segment.Start).Dot(chord)).ToArray();
            Assert.True(progress.Zip(progress.Skip(1)).All(pair => pair.Second >= pair.First - 1e-9), "segment loops back");
            Assert.True(progress[^1] <= segment.End.DistanceTo(segment.Start) + 1e-9, "segment overshoots its stop");
        }
    }

    [Fact]
    public void SharpTurnsShrinkHandles()
    {
        var gentle = RouteCurveBuilder.Build([new(0, 0), new(100, 0), new(200, 20)], true)[1];
        var sharp = RouteCurveBuilder.Build([new(0, 0), new(100, 0), new(10, 20)], true)[1];

        Assert.True(sharp.Control1.DistanceTo(sharp.Start) < gentle.Control1.DistanceTo(gentle.Start) / 3);
    }

    [Fact]
    public void StraightModeDrawsStraightSegments()
    {
        var segments = RouteCurveBuilder.Build(Zigzag, smooth: false);

        Assert.All(segments, segment =>
        {
            Assert.Equal(segment.Start, segment.Control1);
            Assert.Equal(segment.End, segment.Control2);
        });
    }

    [Fact]
    public void CurvesBendAroundUnrelatedStops()
    {
        MapPoint[] path = [new(0, 200), new(400, 200)];
        var obstacles = new[]
        {
            new MapObstacle(new(0, 200), RouteCurveBuilder.EmphasizedClearance),
            new MapObstacle(new(200, 203), RouteCurveBuilder.StopClearance),
            new MapObstacle(new(400, 200), RouteCurveBuilder.EmphasizedClearance)
        };

        var segment = Assert.Single(RouteCurveBuilder.Build(path, true, obstacles));

        Assert.True(RouteCurveBuilder.Clearance(segment, obstacles[1]) >= 0);
        Assert.Equal(path[0], segment.Start);
        Assert.Equal(path[1], segment.End);
        Assert.True(segment.Sample().All(point => point.Y <= 200 + 1e-9), "bends away from the stop below the chord");
    }

    [Fact]
    public void BendChoosesTheSideWithLessBundling()
    {
        // An earlier link runs parallel just below the bent segment, so bending down would bundle against it.
        MapPoint[] path = [new(400, 220), new(0, 220), new(0, 200), new(400, 200)];
        var stop = new MapObstacle(new(200, 200), RouteCurveBuilder.StopClearance);

        var segments = RouteCurveBuilder.Build(path, true, [stop]);

        Assert.True(RouteCurveBuilder.Clearance(segments[2], stop) >= 0);
        Assert.True(segments[2].At(0.5).Y < 200, "bends up, away from the parallel link");
    }

    [Fact]
    public void FitNeverZoomsCloserThanAbout1000KmAcross()
    {
        var prague = MapProjection.Project(50.0755, 14.4378);

        var fitted = MapViewport.Fit([prague, prague], 1000, 600, 48);

        Assert.True(fitted.IsAtClosestZoom);
        Assert.InRange(fitted.AcrossKm, 999, 1001);
        var zoomed = fitted.ZoomBy(MapViewport.ZoomStep);
        Assert.Equal(fitted.Scale, zoomed.Scale, 6);
    }

    [Fact]
    public void FitShowsAWideRouteAndZoomOutStopsAtTheWholeWorld()
    {
        var fitted = MapViewport.Fit([MapProjection.Project(50, 14), MapProjection.Project(40, -3.7)], 1000, 600, 48);

        Assert.False(fitted.IsAtClosestZoom);
        Assert.InRange(fitted.AcrossKm, 1500, 5000);
        var world = Enumerable.Range(0, 20).Aggregate(fitted, (viewport, _) => viewport.ZoomBy(1 / MapViewport.ZoomStep));
        Assert.Equal(MapViewport.MinimumScale(1000, 600), world.Scale, 6);
    }

    [Fact]
    public void WorldFillsTheWidthAndResizePreservesTheViewedLongitudeRange()
    {
        var world = MapViewport.Fit([], 900, 520, 48);
        Assert.Equal(0d, world.ToScreen(new(0, 0.5)).X, 8);
        Assert.Equal(900d, world.ToScreen(new(1, 0.5)).X, 8);

        var zoomed = world.ZoomBy(2).PanBy(80, 30);
        foreach (var width in new[] { 1400d, 640d })
        {
            var resized = zoomed.Resize(width, 520);
            Assert.Equal(zoomed.ToWorld(new(0, 260)), resized.ToWorld(new(0, 260)));
            Assert.Equal(zoomed.ToWorld(new(900, 260)), resized.ToWorld(new(width, 260)));
        }
    }

    [Fact]
    public void ZoomKeepsTheAnchorPointFixed()
    {
        var viewport = MapViewport.World(800, 600) with { Scale = 2000 };
        var anchor = new MapPoint(200, 150);
        var before = viewport.ToWorld(anchor);

        var after = viewport.ZoomBy(1.5, anchor).ToWorld(anchor);

        Assert.Equal(before.X, after.X, 9);
        Assert.Equal(before.Y, after.Y, 9);
    }

    [Fact]
    public void ScaleBarUsesRoundDistancesWithinTheLimit()
    {
        var viewport = MapViewport.Fit([MapProjection.Project(50, 14)], 1000, 600, 48);

        var (km, pixels) = viewport.ScaleBar(120);

        Assert.Equal(100, km);
        Assert.InRange(pixels, 60, 120);
    }

    [Fact]
    public void LabelsAvoidEachOtherAndEveryMarker()
    {
        var requests = new[]
        {
            new MapLabelRequest(new(300, 300), 9, 160, 40),
            new MapLabelRequest(new(320, 310), 6, 110, 22),
            new MapLabelRequest(new(290, 330), 6, 110, 22),
            new MapLabelRequest(new(340, 280), 6, 110, 22)
        };

        var placements = MapLabelLayout.Place(requests, 800, 600);

        for (var first = 0; first < placements.Count; first++)
        {
            for (var second = first + 1; second < placements.Count; second++)
                Assert.False(placements[first].Bounds.Intersects(placements[second].Bounds));
            Assert.All(requests, marker => Assert.False(placements[first].Bounds.IntersectsCircle(marker.Marker, marker.MarkerRadius)));
            Assert.Equal(requests[first].MarkerRadius, placements[first].LeaderStart.DistanceTo(requests[first].Marker), 6);
        }
    }

    [Fact]
    public void FitKeepsTheRouteInsideTheAreaClearOfMapControls()
    {
        MapPoint[] points = [MapProjection.Project(50, 14), MapProjection.Project(40, -3.7)];
        var area = new MapRect(64, 120, 872, 400);

        var fitted = MapViewport.Fit(points, 1000, 600, area);

        Assert.All(points.Select(fitted.ToScreen), point =>
        {
            Assert.InRange(point.X, area.Left - 0.5, area.Right + 0.5);
            Assert.InRange(point.Y, area.Top - 0.5, area.Bottom + 0.5);
        });
    }

    [Fact]
    public void LabelsAvoidReservedMapControls()
    {
        var controls = new MapRect(560, 0, 240, 120);
        var request = new MapLabelRequest(new(600, 80), 6, 120, 24);

        var placement = Assert.Single(MapLabelLayout.Place([request], 800, 600, [controls]));

        Assert.False(placement.Bounds.Intersects(controls));
    }

    [Fact]
    public void BundledBasemapParsesCountryOutlines()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "countries-50m.txt");
        using var reader = File.OpenText(path);

        var countries = WorldBasemap.Parse(reader);

        Assert.InRange(countries.Count, 200, 260);
        var czechia = Assert.Single(countries, country => country.Name == "Czechia");
        Assert.InRange(czechia.LabelLatitude, 48, 51);
        Assert.All(czechia.Rings.SelectMany(ring => ring), point => Assert.InRange(point.Latitude, 48, 51.2));
    }
}

public sealed class RouteMapPresentationTests
{
    private static async Task<RouteAnalysis> AnalyzeAsync(string name)
    {
        var fixture = RouteMapReviewFixture.Create(name, TimeSpan.Zero);
        var trace = await new RouteTracer(fixture).TraceAsync(fixture.Destination, fixture.Target, null, CancellationToken.None);
        return RouteAnalyzer.Analyze(trace, fixture, CdnClassifier.LoadBundled());
    }

    [Fact]
    public async Task HeaderStatusAndNotesDescribeTheReferenceTrace()
    {
        var analysis = await AnalyzeAsync("multi-country");

        Assert.Equal("Prague → www.rediris.es", RouteMapPresentation.Title(analysis));
        Assert.Equal("Reached · 18 hops · 40 ms", RouteMapPresentation.Status(analysis.Trace));
        Assert.StartsWith("Hops 7, 17 did not answer; later hops and the destination did.", RouteMapPresentation.SilentHopsNote(analysis.Trace));
        Assert.Equal("1 suspicious location excluded from the map", RouteMapPresentation.SuspiciousTitle(analysis, excluded: true));
        Assert.Contains("Hop 6 · Newark estimate · measured RTT 3 ms · light-speed minimum 43 ms",
            RouteMapPresentation.SuspiciousDetails(analysis, excluded: true));
        Assert.Null(RouteMapPresentation.CdnExplanation(analysis));
        Assert.Equal("Newark · suspicious", RouteMapPresentation.Row(analysis.Hops[5], excludeSuspicious: false).PlaceText);
    }

    [Fact]
    public async Task CdnDestinationIsExplainedBelowTheMap()
    {
        var analysis = await AnalyzeAsync("cdn");

        Assert.Equal("www.amazon.com answered from Amazon CloudFront, a content delivery network (CDN), 2 ms away in Prague. "
            + "CDNs keep copies of large websites close to visitors, so this route ends at the nearest copy, not at the site's own servers.",
            RouteMapPresentation.CdnExplanation(analysis));
        Assert.Equal("CDN · CloudFront", RouteMapPresentation.Row(analysis.Hops[^1], true).CdnTag);
        Assert.StartsWith("Hops 6–9 did not answer", RouteMapPresentation.SilentHopsNote(analysis.Trace));
    }

    [Fact]
    public async Task TrailingTimeoutsAreNotExplainedAsSilentHops()
    {
        var analysis = await AnalyzeAsync("unreached");

        Assert.Equal("Not reached · 30 hops", RouteMapPresentation.Status(analysis.Trace));
        Assert.Null(RouteMapPresentation.SilentHopsNote(analysis.Trace));
    }

    [Fact]
    public void DatabaseStatusShowsMonthAgeFailureAndMeteredRefresh()
    {
        var now = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        var built = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var city = new DbIpDatabaseInfo(DbIpDatabaseKind.City, true, built, now.AddDays(-31), "The download was truncated.");
        var asn = new DbIpDatabaseInfo(DbIpDatabaseKind.Asn, true, built, now.AddDays(-2), null);

        var status = RouteMapPresentation.DatabaseStatus(city, asn, now, refreshWaitsForUnmetered: true);

        Assert.Contains("Lite databases (City, ASN)", status);
        Assert.Contains("downloaded 31 days ago", status);
        Assert.Contains("City update failed: The download was truncated.", status);
        Assert.EndsWith("automatic refresh waits for an unmetered connection", status);
    }
}

public sealed class DbIpDatabaseStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "fingvibe-dbip-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));

    private static byte[] CityDatabase(string city) =>
        MmdbTestWriter.Gzip(MmdbTestWriter.Create("DBIP-City-Lite", MmdbTestWriter.City(city, 50.0755, 14.4378)));

    private static byte[] AsnDatabase() =>
        MmdbTestWriter.Gzip(MmdbTestWriter.Create("DBIP-ASN-Lite", MmdbTestWriter.Asn(13335, "Cloudflare, Inc.")));

    [Fact]
    public async Task DownloadsValidatesAndLooksUpBothDatabasesLocally()
    {
        var handler = new FakeHandler { ["city-lite-2026-12"] = CityDatabase("Prague"), ["asn-lite-2026-12"] = AsnDatabase() };
        using var store = new DbIpDatabaseStore(_directory, new HttpClient(handler), _time);
        var progress = new List<DbIpDownloadProgress>();

        var result = await store.UpdateAsync(DbIpDatabaseStore.AllKinds, new SyncProgress(progress.Add), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.True(store.IsInstalled);
        Assert.Equal("Prague", store.Locate(IPAddress.Parse("130.206.13.20"))!.City);
        Assert.Equal(13335, store.FindOperator(IPAddress.Parse("1.1.1.1"))!.Number);
        Assert.Contains(progress, item => item.Kind == DbIpDatabaseKind.City && item.TotalBytes == item.BytesReceived);
        Assert.Empty(store.DueKinds());
        Assert.Equal(2, handler.Requests.Count);
        Assert.DoesNotContain(handler.Requests, uri => uri.Contains("130.206", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FallsBackToThePreviousMonthWhenThisMonthIsNotPublished()
    {
        var handler = new FakeHandler { ["city-lite-2026-11"] = CityDatabase("Prague") };
        using var store = new DbIpDatabaseStore(_directory, new HttpClient(handler), _time);

        var result = await store.UpdateAsync([DbIpDatabaseKind.City], null, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { "dbip-city-lite-2026-12.mmdb.gz", "dbip-city-lite-2026-11.mmdb.gz" },
            handler.Requests.Select(uri => uri[(uri.LastIndexOf('/') + 1)..]));
    }

    [Fact]
    public async Task RefreshIsDueAfterThirtyDays()
    {
        var handler = new FakeHandler { ["city-lite-2026-12"] = CityDatabase("Prague"), ["asn-lite-2026-12"] = AsnDatabase() };
        using var store = new DbIpDatabaseStore(_directory, new HttpClient(handler), _time);
        await store.UpdateAsync(DbIpDatabaseStore.AllKinds, null, CancellationToken.None);

        _time.Advance(TimeSpan.FromDays(29.9));
        Assert.Empty(store.DueKinds());
        _time.Advance(TimeSpan.FromDays(0.1));
        Assert.Equal(DbIpDatabaseStore.AllKinds, store.DueKinds());
        Assert.Equal(TimeSpan.FromDays(30), store.GetInfo(DbIpDatabaseKind.City).Age(_time.GetUtcNow()));
    }

    [Theory]
    [InlineData("truncated")]
    [InlineData("invalid")]
    [InlineData("wrong-type")]
    [InlineData("server-error")]
    public async Task FailedDownloadKeepsThePreviousValidCopyAndReportsTheError(string failure)
    {
        using (var first = new DbIpDatabaseStore(_directory, new HttpClient(new FakeHandler { ["city-lite-2026-12"] = CityDatabase("Prague") }), _time))
            Assert.True((await first.UpdateAsync([DbIpDatabaseKind.City], null, CancellationToken.None)).Succeeded);
        var installed = File.GetLastWriteTimeUtc(Path.Combine(_directory, DbIpDatabaseStore.FileName(DbIpDatabaseKind.City)));
        _time.Advance(TimeSpan.FromDays(31));
        var good = CityDatabase("Brno");
        var handler = new FakeHandler();
        switch (failure)
        {
            case "truncated": handler["city-lite-2026-12"] = good[..(good.Length / 2)]; break;
            case "invalid": handler["city-lite-2026-12"] = MmdbTestWriter.Gzip("not a database"u8.ToArray()); break;
            case "wrong-type": handler["city-lite-2026-12"] = AsnDatabase(); break;
            default: handler.Status = HttpStatusCode.InternalServerError; break;
        }
        using var store = new DbIpDatabaseStore(_directory, new HttpClient(handler), _time);

        var result = await store.UpdateAsync([DbIpDatabaseKind.City], null, CancellationToken.None);

        Assert.False(result.Succeeded);
        var info = store.GetInfo(DbIpDatabaseKind.City);
        Assert.True(info.Installed);
        Assert.False(string.IsNullOrWhiteSpace(info.LastError));
        Assert.Equal(installed, info.InstalledAt!.Value.UtcDateTime);
        Assert.Equal("Prague", store.Locate(IPAddress.Parse("8.8.8.8"))!.City);
        Assert.True(info.IsDue(_time.GetUtcNow()));
        Assert.Empty(Directory.GetFiles(_directory, "*.download"));
    }

    [Fact]
    public async Task CancelledDownloadLeavesNoPartialFile()
    {
        using var cancellation = new CancellationTokenSource();
        var handler = new FakeHandler { ["city-lite-2026-12"] = CityDatabase("Prague"), OnRequest = cancellation.Cancel };
        using var store = new DbIpDatabaseStore(_directory, new HttpClient(handler), _time);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.UpdateAsync([DbIpDatabaseKind.City], null, cancellation.Token));

        Assert.False(store.GetInfo(DbIpDatabaseKind.City).Installed);
        Assert.Empty(Directory.Exists(_directory) ? Directory.GetFiles(_directory) : []);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, byte[]> _files = new();
        public List<string> Requests { get; } = [];
        public HttpStatusCode? Status { get; set; }
        public Action? OnRequest { get; init; }

        public byte[] this[string key]
        {
            set => _files[key] = value;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.ToString());
            OnRequest?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            if (Status is { } status) return Task.FromResult(new HttpResponseMessage(status));
            var file = _files.FirstOrDefault(pair => request.RequestUri!.AbsolutePath.Contains(pair.Key, StringComparison.Ordinal));
            return Task.FromResult(file.Value is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(file.Value) });
        }
    }

    private sealed class SyncProgress(Action<DbIpDownloadProgress> report) : IProgress<DbIpDownloadProgress>
    {
        public void Report(DbIpDownloadProgress value) => report(value);
    }
}
