using System.Net;
using System.Net.Sockets;
using System.Reflection;

namespace FingVibe.Core.RouteMap;

public sealed record CdnProvider(string Name, string ShortName);

/// <summary>
/// Labels hops that belong to a few major CDNs, using only the local ASN database and bundled provider-published
/// address lists. Addresses outside this known set get no label; a label is not proof of where a site is hosted.
/// </summary>
public sealed class CdnClassifier
{
    public static readonly CdnProvider Akamai = new("Akamai", "Akamai");
    public static readonly CdnProvider CloudFront = new("Amazon CloudFront", "CloudFront");
    public static readonly CdnProvider Cloudflare = new("Cloudflare", "Cloudflare");
    public static readonly CdnProvider Fastly = new("Fastly", "Fastly");
    public static readonly CdnProvider Google = new("Google", "Google");
    public static readonly CdnProvider Meta = new("Meta", "Meta");
    public static readonly CdnProvider Microsoft = new("Microsoft Azure Front Door", "Microsoft");

    // Networks that carry only the operator's own edge and services, not customer hosting.
    private static readonly IReadOnlyDictionary<long, CdnProvider> EdgeNetworks = new Dictionary<long, CdnProvider>
    {
        [16625] = Akamai, [20940] = Akamai, [21342] = Akamai, [35994] = Akamai,
        [13335] = Cloudflare, [209242] = Cloudflare,
        [54113] = Fastly,
        [15169] = Google, [36040] = Google,
        [32934] = Meta, [63293] = Meta
    };

    private readonly IReadOnlyList<Ipv4Range> _cloudFront;
    private readonly IReadOnlyList<Ipv4Range> _frontDoor;
    private readonly IReadOnlyList<Ipv4Range> _googleCloud;

    public CdnClassifier(TextReader ranges)
    {
        var sections = new Dictionary<string, List<Ipv4Range>>(StringComparer.OrdinalIgnoreCase);
        List<Ipv4Range>? current = null;
        while (ranges.ReadLine() is { } line)
        {
            line = line.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                current = sections[line[1..^1]] = [];
                continue;
            }
            if (current is null || !Ipv4Range.TryParse(line, out var range))
                throw new InvalidDataException($"Invalid CDN range line: {line}");
            current.Add(range);
        }
        _cloudFront = sections.GetValueOrDefault("cloudfront") ?? [];
        _frontDoor = sections.GetValueOrDefault("microsoft-front-door") ?? [];
        _googleCloud = sections.GetValueOrDefault("google-cloud") ?? [];
    }

    public static CdnClassifier LoadBundled()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("FingVibe.Core.RouteMap.CdnRanges.txt")
            ?? throw new InvalidOperationException("The bundled CDN range list is missing.");
        using var reader = new StreamReader(stream);
        return new CdnClassifier(reader);
    }

    public CdnProvider? Classify(IPAddress address, RouteOperator? networkOperator)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return null;
        if (_cloudFront.Any(range => range.Contains(address))) return CloudFront;
        if (_frontDoor.Any(range => range.Contains(address))) return Microsoft;
        if (networkOperator is null || !EdgeNetworks.TryGetValue(networkOperator.Number, out var provider)) return null;
        return provider == Google && _googleCloud.Any(range => range.Contains(address)) ? null : provider;
    }

    private readonly record struct Ipv4Range(uint Network, uint Mask)
    {
        public bool Contains(IPAddress address) => (ToUInt32(address) & Mask) == Network;

        public static bool TryParse(string text, out Ipv4Range range)
        {
            range = default;
            var parts = text.Split('/');
            if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var address)
                || address.AddressFamily != AddressFamily.InterNetwork
                || !int.TryParse(parts[1], out var length) || length is < 0 or > 32)
                return false;
            var mask = length == 0 ? 0u : uint.MaxValue << (32 - length);
            range = new(ToUInt32(address) & mask, mask);
            return true;
        }

        private static uint ToUInt32(IPAddress address)
        {
            var bytes = address.GetAddressBytes();
            return (uint)(bytes[0] << 24 | bytes[1] << 16 | bytes[2] << 8 | bytes[3]);
        }
    }
}
