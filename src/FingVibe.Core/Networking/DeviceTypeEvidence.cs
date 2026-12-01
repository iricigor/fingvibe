using System.Text.RegularExpressions;
using FingVibe.Core.Models;

namespace FingVibe.Core.Networking;

internal static class DeviceTypeEvidence
{
    private static readonly (DeviceType Type, Regex Pattern)[] Products =
    [
        Product(DeviceType.Laptop, @"MacBook(?:Air|Pro)?[\w,.-]*"),
        Product(DeviceType.Desktop, @"(?:iMac|Macmini|MacPro|MacStudio)[\w,.-]*"),
        Product(DeviceType.SingleBoardComputer, @"Raspberry[ -]?Pi(?:[ -]?\d+)?"),
        Product(DeviceType.Smartwatch, @"Apple[ -]?Watch[\w,.-]*"),
        Product(DeviceType.EReader, @"Kindle[\w.-]*|Kobo[ -](?:Clara|Libra|Elipsa|Sage)[\w.-]*"),
        Product(DeviceType.SmartTv, @"BRAVIA[\w.-]*|Android[ -]?TV"),
        Product(DeviceType.StreamingPlayer, @"Apple[ -]?TV[\w,.-]*|Fire[ -]?TV[\w.-]*|Chromecast[\w.-]*|Roku[ -](?:Ultra|Express|Streaming)[\w -]*"),
        Product(DeviceType.SmartSpeaker, @"HomePod[\w,.-]*|Amazon[ -]Echo(?:[ -](?:Dot|Studio|Pop))?|Google[ -](?:Home|Nest[ -](?:Mini|Audio))"),
        Product(DeviceType.SmartPlug, @"ShellyPlug[\w.-]*|(?:Tapo|Kasa)[ -]P(?:100|105|110|115|125)\b"),
        Product(DeviceType.SmartHomeHub, @"Hue[ -]?Bridge|SmartThings[ -]?Hub"),
        Product(DeviceType.RobotVacuum, @"Roomba[\w.-]*|Roborock[\w.-]*"),
        Product(DeviceType.Thermostat, @"Nest[ -](?:Learning[ -])?Thermostat"),
        Product(DeviceType.VideoDoorbell, @"Ring[ -](?:Video[ -])?Doorbell"),
        Product(DeviceType.Alarm, @"(?:smart[ -])?siren"),
        Product(DeviceType.Blinds, @"(?:smart[ -])?(?:blinds|curtains)"),
        Product(DeviceType.CarbonMonoxideDetector, @"(?:CO|carbon[ -]monoxide)[ -](?:detector|sensor)"),
        Product(DeviceType.DoorWindowSensor, @"(?:door|window)[ -](?:contact[ -])?sensor")
    ];

    private static readonly (DeviceType Type, Regex Pattern)[] Labels =
        Enum.GetValues<DeviceType>().Where(type => type > DeviceType.SmartDevice)
            .Select(type => Product(type, string.Join(@"[\s_/.-]+",
                Regex.Split(type.Label(), @"[\s/-]+").Select(Regex.Escape)))).ToArray();

    internal static DeviceClassification Refine(DeviceClassification result, IEnumerable<string?> identities)
    {
        if (result.TypeEvidence.Contains("Conflicting", StringComparison.OrdinalIgnoreCase)) return result;
        var matches = new Dictionary<DeviceType, string>();
        foreach (var identity in identities.Where(value => !string.IsNullOrWhiteSpace(value)))
            foreach (var (type, pattern) in Products.Concat(Labels))
                // A media/print/web server advertises a service, not necessarily server hardware.
                if ((type != DeviceType.Server || string.Equals(identity!.Trim(), "Server", StringComparison.OrdinalIgnoreCase))
                    && pattern.IsMatch(identity!)) matches.TryAdd(type, identity!);

        // A smart speaker is also a speaker; keep the most precise compatible identity.
        if (matches.ContainsKey(DeviceType.SmartSpeaker)) matches.Remove(DeviceType.Speaker);
        if (matches.Count == 0) return result;
        if (matches.Count > 1)
            return result with { Type = result.Type.Parent() ?? result.Type,
                TypeEvidence = $"Conflicting specific device-type hints: {string.Join(", ", matches.Keys.Select(type => type.Label()))}. {result.TypeEvidence}" };
        var match = matches.Single();
        if (result.Type != DeviceType.Unknown && !result.Type.Includes(match.Key) && result.Type != match.Key)
            return result with { TypeEvidence = $"Conflicting specific device-type hint ({match.Key.Label()}); retained {result.Type.Label()}. {result.TypeEvidence}" };
        return result with
        {
            Type = match.Key,
            TypeEvidence = $"Likely {match.Key.Label()}: advertised/discovered product identity '{match.Value}'. This is a product-name heuristic, not device proof.",
            TypeIsInferred = true
        };
    }

    private static (DeviceType, Regex) Product(DeviceType type, string pattern) =>
        (type, new Regex(@"(?<![A-Za-z0-9])(?:" + pattern + @")(?![A-Za-z0-9])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)));
}
