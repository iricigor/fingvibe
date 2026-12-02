using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FingVibe.Core.RouteMap;

public sealed record RouteDestinationEntry(
    string Hostname, string Name, string Category, string? City, string Source, string Verified,
    int? Rank = null, long? MarketValueUsd = null, string? MarketValueDate = null);

public sealed record RouteDestinationCountry(string Code, string Name, IReadOnlyList<RouteDestinationEntry> Destinations);

/// <summary>One autocomplete match; <see cref="CountryCode"/> is null for the company list.</summary>
public sealed record RouteDestinationMatch(string GroupName, string? CountryCode, RouteDestinationEntry Entry);

/// <summary>
/// The bundled, dated Route map suggestions: up to five destinations likely hosted in each country, plus one worldwide
/// list of the largest publicly traded companies by market value. Suggestions only fill the destination box.
/// </summary>
public sealed class RouteDestinationCatalog
{
    public const string Schema = "fingvibe-route-destinations-v1";
    public const string CompaniesGroupName = "World's largest companies";
    public const int MaximumPerCountry = 5;
    public const int MaximumCompanies = 100;
    public const int DefaultSearchLimit = 40;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private readonly IReadOnlyList<(RouteDestinationMatch Match, string Group, string Name, string Hostname)> _index;

    public RouteDestinationCatalog(string schema, IReadOnlyList<RouteDestinationCountry> countries,
        IReadOnlyList<RouteDestinationEntry> companies)
    {
        SchemaName = schema;
        Countries = countries;
        Companies = companies;
        _index = countries
            .SelectMany(country => country.Destinations.Select(entry => new RouteDestinationMatch(country.Name, country.Code, entry)))
            .Concat(companies.OrderBy(company => company.Rank).Select(entry => new RouteDestinationMatch(CompaniesGroupName, null, entry)))
            .Select(match => (match, Normalize(match.CountryCode is null ? string.Empty : match.GroupName),
                Normalize(match.Entry.Name), Normalize(match.Entry.Hostname)))
            .ToArray();
    }

    public string SchemaName { get; }

    public IReadOnlyList<RouteDestinationCountry> Countries { get; }

    public IReadOnlyList<RouteDestinationEntry> Companies { get; }

    public static RouteDestinationCatalog Empty { get; } = new(Schema, [], []);

    public static RouteDestinationCatalog LoadBundled()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("FingVibe.Core.RouteMap.RouteDestinations.json")
            ?? throw new InvalidOperationException("The bundled Route map destination catalog is missing.");
        return Parse(stream);
    }

    public static RouteDestinationCatalog Parse(Stream json)
    {
        var document = JsonSerializer.Deserialize<CatalogDocument>(json, JsonOptions)
            ?? throw new InvalidDataException("The destination catalog is empty.");
        return new(document.Schema ?? string.Empty,
            (document.Countries ?? []).Select(country => new RouteDestinationCountry(country.Code ?? string.Empty,
                country.Name ?? string.Empty, (country.Destinations ?? []).Select(ToEntry).ToArray())).ToArray(),
            (document.Companies ?? []).Select(ToEntry).ToArray());
    }

    public static RouteDestinationCatalog Parse(string json) => Parse(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    /// <summary>Offline checks: schema, ISO country codes, required fields, duplicates and list sizes.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (SchemaName != Schema) errors.Add($"Unsupported schema '{SchemaName}'; expected '{Schema}'.");
        var hostnames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var country in Countries)
        {
            var label = $"Country '{country.Code}'";
            if (!IsCountryCode(country.Code)) errors.Add($"{label} is not an ISO 3166-1 alpha-2 code.");
            if (!codes.Add(country.Code)) errors.Add($"{label} appears more than once.");
            if (string.IsNullOrWhiteSpace(country.Name)) errors.Add($"{label} has no name.");
            if (country.Destinations.Count is 0 or > MaximumPerCountry)
                errors.Add($"{label} has {country.Destinations.Count} destinations; expected 1 to {MaximumPerCountry}.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in country.Destinations)
            {
                ValidateEntry(entry, $"{label} destination '{entry.Hostname}'", hostnames, errors);
                if (string.IsNullOrWhiteSpace(entry.City)) errors.Add($"{label} destination '{entry.Hostname}' has no city.");
                if (!names.Add(entry.Name)) errors.Add($"{label} lists organization '{entry.Name}' more than once.");
            }
        }

        if (Companies.Count > MaximumCompanies) errors.Add($"The company list has {Companies.Count} entries; the maximum is {MaximumCompanies}.");
        var ranked = Companies.OrderBy(company => company.Rank).ToArray();
        for (var index = 0; index < ranked.Length; index++)
        {
            var company = ranked[index];
            var label = $"Company '{company.Hostname}'";
            ValidateEntry(company, label, hostnames, errors);
            if (company.Rank != index + 1) errors.Add($"{label} has rank {company.Rank?.ToString(CultureInfo.InvariantCulture) ?? "none"}; ranks must run 1 to {ranked.Length}.");
            if (company.MarketValueUsd is not > 0) errors.Add($"{label} has no market value.");
            if (!IsDate(company.MarketValueDate)) errors.Add($"{label} has no valid market-value date.");
            if (index > 0 && company.MarketValueUsd > ranked[index - 1].MarketValueUsd)
                errors.Add($"{label} is worth more than the company ranked above it.");
        }
        return errors;
    }

    /// <summary>
    /// Every query word must appear in the country, organization or hostname. Groups whose names start with the query
    /// come first, then groups with a word starting with it; ties keep catalog order. Results stay grouped.
    /// </summary>
    public IReadOnlyList<RouteDestinationMatch> Search(string? query, int limit = DefaultSearchLimit)
    {
        var normalized = Normalize(query ?? string.Empty);
        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || limit <= 0) return [];
        var scored = new List<(int Score, int Order, RouteDestinationMatch Match)>();
        for (var order = 0; order < _index.Count; order++)
        {
            var (match, group, name, hostname) = _index[order];
            var haystack = $"{group} {name} {hostname}";
            if (!words.All(word => haystack.Contains(word, StringComparison.Ordinal))) continue;
            var score = group.StartsWith(normalized, StringComparison.Ordinal) ? 0
                : StartsWord(name, words[0]) || StartsWord(hostname, words[0]) || StartsWord(group, words[0]) ? 1 : 2;
            scored.Add((score, order, match));
        }
        return scored
            .GroupBy(item => item.Match.GroupName)
            .OrderBy(group => group.Min(item => item.Score))
            .ThenBy(group => group.Min(item => item.Order))
            .SelectMany(group => group.OrderBy(item => item.Order).Select(item => item.Match))
            .Take(limit)
            .ToArray();
    }

    internal static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(char.IsWhiteSpace(character) ? ' ' : character);
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static bool StartsWord(string text, string word)
    {
        for (var index = text.IndexOf(word, StringComparison.Ordinal); index >= 0;
             index = text.IndexOf(word, index + 1, StringComparison.Ordinal))
            if (index == 0 || !char.IsLetterOrDigit(text[index - 1])) return true;
        return false;
    }

    private static void ValidateEntry(RouteDestinationEntry entry, string label, HashSet<string> hostnames, List<string> errors)
    {
        if (!RouteDestination.TryParse(entry.Hostname, out var parsed, out _) || parsed != entry.Hostname
            || IPAddress.TryParse(entry.Hostname, out _) || entry.Hostname != entry.Hostname.ToLowerInvariant())
            errors.Add($"{label} is not a lowercase hostname.");
        else if (!hostnames.Add(entry.Hostname))
            errors.Add($"{label} appears more than once.");
        foreach (var (field, value) in new[] { ("name", entry.Name), ("category", entry.Category), ("source", entry.Source) })
            if (string.IsNullOrWhiteSpace(value)) errors.Add($"{label} has no {field}.");
        if (!IsDate(entry.Verified)) errors.Add($"{label} has no valid verification date.");
    }

    private static bool IsDate(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static bool IsCountryCode(string code)
    {
        if (code.Length != 2 || !code.All(char.IsAsciiLetterUpper)) return false;
        try
        {
            return new RegionInfo(code).TwoLetterISORegionName == code;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static RouteDestinationEntry ToEntry(EntryDocument entry) => new(
        entry.Hostname ?? string.Empty, entry.Name ?? string.Empty, entry.Category ?? string.Empty, entry.City,
        entry.Source ?? string.Empty, entry.Verified ?? string.Empty, entry.Rank, entry.MarketValueUsd, entry.MarketValueDate);

    private sealed record CatalogDocument(string? Schema, List<CountryDocument>? Countries, List<EntryDocument>? Companies);

    private sealed record CountryDocument(string? Code, string? Name, List<EntryDocument>? Destinations);

    private sealed record EntryDocument(string? Hostname, string? Name, string? Category, string? City, string? Source,
        string? Verified, int? Rank, long? MarketValueUsd, string? MarketValueDate);
}
