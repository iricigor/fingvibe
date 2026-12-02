using System.Net;
using FingVibe.Core.RouteMap;

namespace FingVibe.App;

/// <summary>
/// Synthetic Route map data for UI review and tests: scripted probe replies, one resolution and local locations and
/// operators. It sends no probes and downloads nothing. Routes follow the issue's reference traces from Prague.
/// </summary>
internal sealed class RouteMapReviewFixture : IRouteProbe, IRouteResolver, IRouteGeoLookup
{
    private static readonly RouteLocation Prague = new("Prague", "Prague", "CZ", "Czechia", 50.0755, 14.4378);
    private static readonly RouteLocation Strizkov = new("Střížkov", "Prague", "CZ", "Czechia", 50.1262, 14.4894);

    private readonly Dictionary<int, FixtureHop> _hops;
    private readonly TimeSpan _probeDelay;

    private RouteMapReviewFixture(string name, string destination, string target, IEnumerable<FixtureHop> hops, TimeSpan probeDelay)
    {
        Name = name;
        Destination = destination;
        Target = IPAddress.Parse(target);
        _hops = hops.ToDictionary(hop => hop.Number);
        _probeDelay = probeDelay;
    }

    public string Name { get; }
    public string Destination { get; }
    public IPAddress Target { get; }

    public static IReadOnlyList<string> Names { get; } = ["multi-country", "cdn", "unreached"];

    /// <summary>A small fixed suggestion catalog, so review checks don't depend on the curated bundled lists.</summary>
    public static RouteDestinationCatalog Destinations { get; } = new(RouteDestinationCatalog.Schema,
    [
        new("CZ", "Czechia",
        [
            Suggestion("www.cesnet.cz", "CESNET research network", "Research network", "Prague"),
            Suggestion("cuni.cz", "Charles University", "University", "Prague")
        ]),
        new("ES", "Spain",
        [
            Suggestion("www.rediris.es", "RedIRIS research and education network", "Research network", "Madrid"),
            Suggestion("www.upm.es", "Technical University of Madrid", "University", "Madrid"),
            Suggestion("www.ucm.es", "Complutense University of Madrid", "University", "Madrid"),
            Suggestion("www.uv.es", "University of Valencia", "University", "Burjassot"),
            Suggestion("www.us.es", "University of Seville", "University", "Seville")
        ])
    ],
    [
        Company(1, "www.apple.com", "Apple", 5_177_000_000_000, "2026-11-14"),
        Company(2, "www.microsoft.com", "Microsoft", 3_890_000_000_000, "2026-11-14"),
        Company(3, "www.amazon.com", "Amazon", 2_883_000_000_000, "2026-11-14")
    ]);

    private static RouteDestinationEntry Suggestion(string hostname, string name, string category, string city) =>
        new(hostname, name, category, city, "UI review fixture", "2026-11-25");

    private static RouteDestinationEntry Company(int rank, string hostname, string name, long value, string date) =>
        new(hostname, name, "Company", null, "UI review fixture", "2026-11-25", rank, value, date);

    public static RouteMapReviewFixture Create(string name, TimeSpan? probeDelay = null)
    {
        var delay = probeDelay ?? TimeSpan.FromMilliseconds(15);
        return name switch
        {
            "cdn" => new(name, "www.amazon.com", "13.227.224.215",
            [
                Hop(1, "192.168.1.1", null, null, 0.6, 1),
                Hop(2, "100.64.0.1", null, null, 2, 11),
                Hop(3, "185.8.164.3", Strizkov, Isp, 2, 2),
                Hop(4, "185.8.164.4", Strizkov, Isp, 2, 2),
                Hop(5, "185.8.165.5", Prague, Isp, 3, 3),
                Hop(10, "13.227.224.215", Prague, Amazon, 2, 6, 4)
            ], delay),
            "unreached" => new(name, "unreachable.example.net", "45.60.12.9",
            [
                Hop(1, "192.168.1.1", null, null, 1, 1),
                Hop(2, "100.64.0.1", null, null, 3, 4),
                Hop(3, "185.8.164.3", Prague, Isp, 2, 3),
                Hop(4, "80.81.192.20", new("Frankfurt am Main", "Hesse", "DE", "Germany", 50.1109, 8.6821), null, 9, 11),
                Hop(5, "195.66.224.31", new("London", "England", "GB", "United Kingdom", 51.5072, -0.1276), null, 21, 24)
            ], delay),
            _ => new("multi-country", "www.rediris.es", "130.206.13.20",
            [
                Hop(1, "192.168.1.1", null, null, 4, 5),
                Hop(2, "100.64.0.1", null, null, 1, 1),
                Hop(3, "185.8.164.3", Strizkov, Isp, 1, 2),
                Hop(4, "185.8.164.4", Strizkov, Isp, 2, 2),
                Hop(5, "185.8.165.5", Prague, Isp, 2, 3),
                Hop(6, "62.115.32.254", new("Newark", "New Jersey", "US", "United States", 40.7357, -74.1724), 1299, 3, 3),
                Hop(8, "130.117.14.81", new("Amsterdam", "North Holland", "NL", "Netherlands", 52.3676, 4.9041), 174, 3, 4),
                Hop(9, "154.54.77.129", new("Hamburg", "Hamburg", "DE", "Germany", 53.5511, 9.9937), 174, 13, 15),
                Hop(10, "154.54.38.205", new("Krakow", "Lesser Poland", "PL", "Poland", 50.0647, 19.945), 174, 20, 20),
                Hop(11, "130.117.2.142", new("Paris", "Ile-de-France", "FR", "France", 48.8566, 2.3522), 174, 22, 49),
                Hop(12, "154.54.61.113", Marseille, 174, 40, 40),
                Hop(13, "154.54.61.130", Marseille, 174, 40, 40),
                Hop(14, "154.54.36.82", new("Nuremberg", "Bavaria", "DE", "Germany", 49.4521, 11.0767), 174, 40, 45),
                Hop(15, "149.14.241.18", Madrid, 174, 40, 40, 2),
                Hop(16, "130.206.245.42", Madrid, 766, 40, 40),
                Hop(18, "130.206.13.20", Madrid, 766, 40, 40)
            ], delay)
        };
    }

    public RouteMapReviewFixture WithDelay(TimeSpan delay) => new(Name, Destination, Target.ToString(), _hops.Values, delay);

    private static readonly RouteLocation Marseille = new("Marseille", "Provence", "FR", "France", 43.2965, 5.3698);
    private static readonly RouteLocation Madrid = new("Madrid", "Madrid", "ES", "Spain", 40.4168, -3.7038);
    private const long Amazon = 16509;
    private const long Isp = 24641;

    public async Task<RouteProbeReply> ProbeAsync(IPAddress target, int ttl, CancellationToken cancellationToken)
    {
        if (_probeDelay > TimeSpan.Zero) await Task.Delay(_probeDelay, cancellationToken);
        if (!_hops.TryGetValue(ttl, out var hop)) return new(RouteProbeStatus.Timeout);
        var probe = hop.NextProbe();
        if (probe is null) return new(RouteProbeStatus.Timeout);
        var reached = hop.Address.Equals(Target);
        return new(reached ? RouteProbeStatus.Reached : RouteProbeStatus.TtlExpired, hop.Address, probe);
    }

    public Task<IPAddress?> ResolveAsync(string hostname, CancellationToken cancellationToken) =>
        Task.FromResult<IPAddress?>(Target);

    public RouteLocation? Locate(IPAddress address) =>
        _hops.Values.FirstOrDefault(hop => hop.Address.Equals(address))?.Location;

    public RouteOperator? FindOperator(IPAddress address) =>
        _hops.Values.FirstOrDefault(hop => hop.Address.Equals(address)) is { Asn: { } asn }
            ? new(asn, asn switch { Amazon => "Amazon.com, Inc.", 174 => "Cogent Communications", 1299 => "Arelion Sweden AB",
                766 => "Entidad Publica Empresarial Red.es", Isp => "FASTER CZ spol. s r.o.", _ => "Fixture network" })
            : null;

    private static FixtureHop Hop(int number, string address, RouteLocation? location, long? asn, double min, double max,
        int timeoutProbe = 0) =>
        new(number, IPAddress.Parse(address), location, asn, min, max, timeoutProbe);

    /// <summary>Replies min, (min+max)/2 and max; <c>TimeoutProbe</c> (1-based) is one unanswered probe.</summary>
    private sealed record FixtureHop(int Number, IPAddress Address, RouteLocation? Location, long? Asn,
        double Minimum, double Maximum, int TimeoutProbe)
    {
        private int _probe;

        public double? NextProbe()
        {
            var index = Interlocked.Increment(ref _probe) - 1;
            var position = index % RouteTracer.ProbesPerHop;
            if (position + 1 == TimeoutProbe) return null;
            return position switch { 0 => Minimum, 1 => (Minimum + Maximum) / 2, _ => Maximum };
        }
    }
}
