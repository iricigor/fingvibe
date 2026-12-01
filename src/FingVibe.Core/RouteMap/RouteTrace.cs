using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace FingVibe.Core.RouteMap;

public enum RouteProbeStatus { TtlExpired, Reached, Timeout, Error }

/// <summary>One ICMP echo with a limited TTL. A responder is the router (or destination) that answered.</summary>
public sealed record RouteProbeReply(RouteProbeStatus Status, IPAddress? Responder = null, double? RoundtripMilliseconds = null)
{
    public bool Answered => Status is RouteProbeStatus.TtlExpired or RouteProbeStatus.Reached && Responder is not null;
}

public sealed record RouteHop(int Number, IReadOnlyList<RouteProbeReply> Probes)
{
    public IReadOnlyList<IPAddress> Responders =>
        Probes.Where(probe => probe.Answered).Select(probe => probe.Responder!).Distinct().ToArray();

    public IPAddress? Responder => Responders.FirstOrDefault();

    public int Timeouts => Probes.Count(probe => !probe.Answered);

    public bool IsReached => Probes.Any(probe => probe.Status == RouteProbeStatus.Reached);

    public double? MinimumRoundtrip => Roundtrips.Count == 0 ? null : Roundtrips.Min();

    public double? MaximumRoundtrip => Roundtrips.Count == 0 ? null : Roundtrips.Max();

    private List<double> Roundtrips => Probes
        .Where(probe => probe.Answered && probe.RoundtripMilliseconds is not null)
        .Select(probe => probe.RoundtripMilliseconds!.Value).ToList();
}

public enum RouteTraceOutcome { Reached, NotReached, Cancelled }

public sealed record RouteTraceResult(
    string Destination, IPAddress TracedAddress, IReadOnlyList<RouteHop> Hops, RouteTraceOutcome Outcome);

public enum RouteAddressScope { Public, Private, SharedCgnat, Special }

public static class RouteAddressClassifier
{
    /// <summary>Private, shared (CGNAT) and special-purpose addresses are listed but never located or mapped.</summary>
    public static RouteAddressScope Classify(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetwork) return RouteAddressScope.Special;
        var bytes = address.GetAddressBytes();
        return (bytes[0], bytes[1]) switch
        {
            (10, _) => RouteAddressScope.Private,
            (172, >= 16 and <= 31) => RouteAddressScope.Private,
            (192, 168) => RouteAddressScope.Private,
            (100, >= 64 and <= 127) => RouteAddressScope.SharedCgnat,
            (0, _) or (127, _) or (169, 254) or (>= 224, _) => RouteAddressScope.Special,
            (192, 0) when bytes[2] is 0 or 2 => RouteAddressScope.Special,
            (198, 18 or 19) => RouteAddressScope.Special,
            (198, 51) when bytes[2] == 100 => RouteAddressScope.Special,
            (203, 0) when bytes[2] == 113 => RouteAddressScope.Special,
            _ => RouteAddressScope.Public
        };
    }
}

public static class RouteDestination
{
    /// <summary>Accepts one IPv4 address or DNS hostname; rejects URLs, ports, IPv6 and malformed names with a reason.</summary>
    public static bool TryParse(string? input, out string destination, out string? error)
    {
        destination = (input ?? string.Empty).Trim().TrimEnd('.');
        error = null;
        if (destination.Length == 0)
        {
            error = "Enter a hostname, such as www.example.com, or an IPv4 address, such as 192.0.2.10.";
            return false;
        }
        if (destination.Contains("://", StringComparison.Ordinal) || destination.Contains('/'))
        {
            error = "Enter only the hostname, without http:// or a path.";
            return false;
        }
        if (destination.Contains(':'))
        {
            error = IPAddress.TryParse(destination, out var v6) && v6.AddressFamily == AddressFamily.InterNetworkV6
                ? "IPv6 tracing isn't supported. Enter an IPv4 address or a hostname."
                : "Enter the hostname without a port number.";
            return false;
        }
        if (destination.All(character => char.IsAsciiDigit(character) || character == '.'))
        {
            if (destination.Split('.') is { Length: 4 } parts
                && parts.All(part => part.Length is > 0 and <= 3 && int.Parse(part, CultureInfo.InvariantCulture) <= 255))
            {
                destination = IPAddress.Parse(destination).ToString();
                return true;
            }
            error = $"{destination} isn't a valid IPv4 address.";
            return false;
        }

        string ascii;
        try
        {
            ascii = new IdnMapping().GetAscii(destination);
        }
        catch (ArgumentException)
        {
            error = $"{destination} isn't a valid hostname.";
            return false;
        }
        var labels = ascii.Split('.');
        if (ascii.Length > 253 || labels.Any(label => label.Length is 0 or > 63
                || label.StartsWith('-') || label.EndsWith('-')
                || !label.All(character => char.IsAsciiLetterOrDigit(character) || character == '-')))
        {
            error = $"{destination} isn't a valid hostname.";
            return false;
        }
        destination = destination.ToLowerInvariant();
        return true;
    }
}

public interface IRouteProbe
{
    Task<RouteProbeReply> ProbeAsync(IPAddress target, int ttl, CancellationToken cancellationToken);
}

public interface IRouteResolver
{
    /// <summary>Resolves once to an IPv4 address; the caller traces and locates exactly this address.</summary>
    Task<IPAddress?> ResolveAsync(string hostname, CancellationToken cancellationToken);
}

public sealed class IcmpRouteProbe : IRouteProbe
{
    public async Task<RouteProbeReply> ProbeAsync(IPAddress target, int ttl, CancellationToken cancellationToken)
    {
        using var ping = new Ping();
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var reply = await ping.SendPingAsync(target, TimeSpan.FromMilliseconds(RouteTracer.ProbeTimeoutMilliseconds),
                new byte[32], new PingOptions(ttl, false), cancellationToken).ConfigureAwait(false);
            var elapsed = stopwatch.Elapsed.TotalMilliseconds;
            return reply.Status switch
            {
                // Windows reports 0 ms for TTL-expired replies, so measure those locally.
                IPStatus.Success => new(RouteProbeStatus.Reached, reply.Address, reply.RoundtripTime > 0 ? reply.RoundtripTime : elapsed),
                IPStatus.TtlExpired or IPStatus.TimeExceeded => new(RouteProbeStatus.TtlExpired, reply.Address, elapsed),
                IPStatus.TimedOut => new(RouteProbeStatus.Timeout),
                _ => new(RouteProbeStatus.Error)
            };
        }
        catch (Exception exception) when (exception is PingException or SocketException or InvalidOperationException)
        {
            return new(RouteProbeStatus.Error);
        }
    }
}

public sealed class DnsRouteResolver : IRouteResolver
{
    public async Task<IPAddress?> ResolveAsync(string hostname, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(hostname, out var literal)) return literal;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(hostname, AddressFamily.InterNetwork, deadline.Token)
                .ConfigureAwait(false);
            return addresses.FirstOrDefault();
        }
        catch (SocketException)
        {
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}

public sealed class RouteTracer(IRouteProbe probe)
{
    public const int MaximumHops = 30;
    public const int ProbesPerHop = 3;
    public const int ProbeTimeoutMilliseconds = 750;

    /// <summary>Worst case: every probe of every hop times out (67.5 seconds).</summary>
    public static TimeSpan WorstCaseDuration =>
        TimeSpan.FromMilliseconds(MaximumHops * ProbesPerHop * ProbeTimeoutMilliseconds);

    public async Task<RouteTraceResult> TraceAsync(string destination, IPAddress target,
        IProgress<RouteHop>? progress, CancellationToken cancellationToken)
    {
        var hops = new List<RouteHop>();
        try
        {
            for (var ttl = 1; ttl <= MaximumHops; ttl++)
            {
                var probes = new List<RouteProbeReply>(ProbesPerHop);
                for (var index = 0; index < ProbesPerHop; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var reply = await probe.ProbeAsync(target, ttl, cancellationToken).ConfigureAwait(false);
                    // Only an echo reply from the traced address itself counts as reaching the destination.
                    if (reply.Status == RouteProbeStatus.Reached && !target.Equals(reply.Responder))
                        reply = reply with { Status = RouteProbeStatus.TtlExpired };
                    probes.Add(reply);
                }
                var hop = new RouteHop(ttl, probes);
                hops.Add(hop);
                progress?.Report(hop);
                if (hop.IsReached) return new(destination, target, hops, RouteTraceOutcome.Reached);
            }
            return new(destination, target, hops, RouteTraceOutcome.NotReached);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(destination, target, hops, RouteTraceOutcome.Cancelled);
        }
    }
}
