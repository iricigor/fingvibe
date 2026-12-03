using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace FingVibe.Core.Networking;

public sealed class OfficialServiceStatusSource : IServiceStatusSource
{
    public const int MaximumFeedBytes = 8 * 1024 * 1024;
    public static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(5);

    public static IReadOnlyDictionary<string, Uri> DefaultEndpoints { get; } =
        new Dictionary<string, Uri>(StringComparer.Ordinal)
        {
            [AzureFeed] = new("https://azure.status.microsoft/en-us/status/feed/"),
            [AwsFeed] = new("https://status.aws.amazon.com/rss/ec2-us-east-1.rss"),
            [GoogleWorkspaceFeed] = new("https://www.google.com/appsstatus/dashboard/incidents.json"),
            [GoogleCloudFeed] = new("https://status.cloud.google.com/incidents.json"),
            [CloudflareFeed] = new("https://www.cloudflarestatus.com/api/v2/summary.json"),
            [GitHubFeed] = new("https://www.githubstatus.com/api/v2/summary.json"),
            [MicrosoftConsumerFeed] = new("https://status.cloud.microsoft/api/posts/m365Consumer"),
            [RingFeed] = new("https://status.ring.com/api/v2/summary.json"),
            [AppleFeed] = new("https://www.apple.com/support/systemstatus/data/system_status_en_US.js"),
            [AppleDeveloperFeed] = new("https://developer.apple.com/system-status/data/system_status_en_US.js")
        };

    internal const string AzureFeed = "azure";
    internal const string AwsFeed = "aws";
    internal const string GoogleWorkspaceFeed = "google-workspace";
    internal const string GoogleCloudFeed = "google-cloud";
    internal const string CloudflareFeed = "cloudflare";
    internal const string GitHubFeed = "github";
    internal const string MicrosoftConsumerFeed = "microsoft-consumer";
    internal const string RingFeed = "ring";
    internal const string AppleFeed = "apple";
    internal const string AppleDeveloperFeed = "apple-developer";

    private static readonly FeedDefinition[] Feeds =
    [
        new(AzureFeed, ["microsoft-azure"], ParseAzure),
        new(AwsFeed, ["amazon-aws"], ParseAws),
        new(GoogleWorkspaceFeed, ["google-gmail"], ParseGoogleWorkspace),
        new(GoogleCloudFeed, ["google-cloud"], ParseGoogleCloud),
        new(CloudflareFeed, ["cloudflare-dns", "cloudflare-network"], ParseCloudflare),
        new(GitHubFeed, ["github-website", "github-actions"], ParseGitHub),
        new(MicrosoftConsumerFeed, ["microsoft-outlook"], ParseMicrosoftConsumer),
        new(RingFeed, ["amazon-ring"], ParseRing),
        new(AppleFeed, ["apple-icloud"], ParseAppleICloud),
        new(AppleDeveloperFeed, ["apple-developer"], ParseAppleDeveloper)
    ];

    private readonly HttpClient _http;
    private readonly TimeProvider _time;
    private readonly IReadOnlyDictionary<string, Uri> _endpoints;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ServiceStatusSnapshot? _snapshot;

    public OfficialServiceStatusSource(
        HttpClient http,
        TimeProvider? time = null,
        IReadOnlyDictionary<string, Uri>? endpoints = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _time = time ?? TimeProvider.System;
        _endpoints = endpoints ?? DefaultEndpoints;
        foreach (var feed in Feeds)
        {
            if (!_endpoints.TryGetValue(feed.Key, out var endpoint) || endpoint is null
                || endpoint.Scheme != Uri.UriSchemeHttps)
            {
                throw new ArgumentException(
                    $"Provider status endpoint '{feed.Key}' is missing or is not HTTPS.", nameof(endpoints));
            }
        }
    }

    public async Task<ServiceStatusSnapshot> GetReportsAsync(bool refresh, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = _time.GetUtcNow();
            if (!refresh && _snapshot is { RetrievedAt: { } retrieved }
                && now - retrieved < CacheLifetime)
            {
                return _snapshot;
            }

            var previous = _snapshot?.Reports.GroupBy(report => report.EntryId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Last(), StringComparer.Ordinal)
                ?? new Dictionary<string, ProviderReport>(StringComparer.Ordinal);
            var feeds = await Task.WhenAll(Feeds.Select(
                feed => ReadFeedAsync(feed, previous, cancellationToken))).ConfigureAwait(false);
            var completedAt = _time.GetUtcNow();
            _snapshot = new(
                [.. feeds.SelectMany(result => result)],
                completedAt);
            return _snapshot;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IReadOnlyList<ProviderReport>> ReadFeedAsync(
        FeedDefinition feed,
        IReadOnlyDictionary<string, ProviderReport> previous,
        CancellationToken cancellationToken)
    {
        try
        {
            var payload = await GetPayloadAsync(_endpoints[feed.Key], cancellationToken).ConfigureAwait(false);
            var parsed = feed.Parse(payload, _time.GetUtcNow());
            if (parsed.Count != feed.EntryIds.Count
                || parsed.Select(report => report.EntryId).Distinct(StringComparer.Ordinal).Count() != feed.EntryIds.Count
                || parsed.Any(report => !feed.EntryIds.Contains(report.EntryId, StringComparer.Ordinal)))
            {
                throw new InvalidDataException($"Feed '{feed.Key}' did not return each expected entry exactly once.");
            }
            return parsed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Failed(feed, previous, ProviderReportState.Unavailable, "Provider request timed out.");
        }
        catch (HttpRequestException)
        {
            return Failed(feed, previous, ProviderReportState.Unavailable, "Provider request failed.");
        }
        catch (Exception exception) when (exception is JsonException or XmlException or FormatException
            or InvalidDataException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            return Failed(feed, previous, ProviderReportState.Malformed, "Provider response could not be read.");
        }
    }

    private IReadOnlyList<ProviderReport> Failed(
        FeedDefinition feed,
        IReadOnlyDictionary<string, ProviderReport> previous,
        ProviderReportState state,
        string detail)
    {
        var failedAt = _time.GetUtcNow();
        return [.. feed.EntryIds.Select(id =>
        {
            if (state == ProviderReportState.Unavailable
                && previous.TryGetValue(id, out var retained)
                && retained.State is ProviderReportState.NoIncidents
                    or ProviderReportState.Incident
                    or ProviderReportState.Stale)
            {
                return retained with { State = ProviderReportState.Stale, FailedAt = failedAt };
            }

            return new ProviderReport(id, state, detail, FailedAt: failedAt);
        })];
    }

    private async Task<string> GetPayloadAsync(Uri endpoint, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("FingVibe-ProviderStatus", "1.0"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/xml"));
        using var response = await _http.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Provider status endpoint returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }
        if (response.Content.Headers.ContentLength > MaximumFeedBytes)
        {
            throw new InvalidDataException("Provider status response is too large.");
        }

        var buffer = new MemoryStream();
        await using (var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        {
            var chunk = new byte[81920];
            var copied = 0;
            while (true)
            {
                var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
                if (read == 0) break;
                copied += read;
                if (copied > MaximumFeedBytes)
                {
                    throw new InvalidDataException("Provider status response is too large.");
                }
                buffer.Write(chunk, 0, read);
            }
        }

        return System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
    }

    private static IReadOnlyList<ProviderReport> ParseAzure(string payload, DateTimeOffset now) =>
        ParseRss(payload, "microsoft-azure", "Azure public status feed",
            "Azure public status RSS");

    private static IReadOnlyList<ProviderReport> ParseAws(string payload, DateTimeOffset now) =>
        ParseRss(payload, "amazon-aws", "Amazon EC2 in us-east-1",
            "AWS public health RSS");

    private static IReadOnlyList<ProviderReport> ParseRss(
        string payload,
        string entryId,
        string scope,
        string titlePrefix)
    {
        var document = XDocument.Parse(payload);
        var channel = document.Root?.Element("channel")
            ?? throw new InvalidDataException("RSS channel is missing.");
        var items = channel.Elements("item").ToArray();
        var feedUpdated = RequiredDate(
            channel.Element("lastBuildDate")?.Value,
            "RSS lastBuildDate");
        if (items.Length == 0)
        {
            return [new(entryId, ProviderReportState.NoIncidents, scope, feedUpdated)];
        }

        var latest = items.Select(item => new
        {
            Title = item.Element("title")?.Value,
            Link = item.Element("link")?.Value,
            Updated = RequiredDate(
                item.Element("pubDate")?.Value ?? item.Element("pubdate")?.Value,
                "RSS item pubDate")
        }).OrderByDescending(item => item.Updated).First();
        if (string.IsNullOrWhiteSpace(latest.Title))
        {
            throw new InvalidDataException("RSS item title is missing.");
        }
        return [new(
            entryId,
            ProviderReportState.Incident,
            scope,
            latest.Updated,
            IncidentTitle: items.Length == 1 ? latest.Title : $"{items.Length} active reports; latest: {latest.Title}",
            IncidentLink: ReadUri(latest.Link))];
    }

    private static IReadOnlyList<ProviderReport> ParseGoogleWorkspace(string payload, DateTimeOffset now) =>
        ParseGoogleIncidents(
            payload,
            now,
            "google-gmail",
            "Gmail in the Google Workspace public incident feed",
            incident => ProductNames(incident).Any(name =>
                name.Equals("Gmail", StringComparison.OrdinalIgnoreCase)
                || name.Contains("Gmail", StringComparison.OrdinalIgnoreCase)),
            new("https://www.google.com/appsstatus/dashboard/"));

    private static IReadOnlyList<ProviderReport> ParseGoogleCloud(string payload, DateTimeOffset now) =>
        ParseGoogleIncidents(
            payload,
            now,
            "google-cloud",
            "Published Google Cloud product and region scope",
            _ => true,
            new("https://status.cloud.google.com/"));

    private static IReadOnlyList<ProviderReport> ParseGoogleIncidents(
        string payload,
        DateTimeOffset now,
        string entryId,
        string defaultScope,
        Func<JsonElement, bool> matches,
        Uri baseUri)
    {
        using var document = JsonDocument.Parse(payload);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Google incident feed is not an array.");
        }

        var active = document.RootElement.EnumerateArray()
            .Where(incident => matches(incident) && IsActiveGoogleIncident(incident, now))
            .ToArray();
        if (active.Length == 0)
        {
            return [new(entryId, ProviderReportState.NoIncidents, defaultScope)];
        }

        var latest = active.OrderByDescending(incident => OptionalDate(incident, "modified")).First();
        var products = active.SelectMany(ProductNames).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var locations = active.SelectMany(CurrentLocationNames).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var scopeParts = products.Concat(locations).ToArray();
        var incidentTitle = GoogleIncidentTitle(latest);
        var id = latest.TryGetProperty("id", out var idValue) ? idValue.GetString() : null;
        return [new(
            entryId,
            ProviderReportState.Incident,
            scopeParts.Length == 0 ? defaultScope : ScopeText(scopeParts),
            OptionalDate(latest, "modified"),
            IncidentTitle: active.Length == 1 ? incidentTitle : $"{active.Length} active incidents; latest: {incidentTitle}",
            IncidentLink: string.IsNullOrWhiteSpace(id)
                ? baseUri
                : new Uri(baseUri, $"incidents/{Uri.EscapeDataString(id)}"))];
    }

    private static IReadOnlyList<ProviderReport> ParseCloudflare(string payload, DateTimeOffset now) =>
        ParseStatusPage(
            payload,
            "cloudflare-dns",
            ["Recursive DNS"],
            "Cloudflare Recursive DNS components",
            new("https://www.cloudflarestatus.com/"))
            .Concat(ParseStatusPage(
                payload,
                "cloudflare-network",
                ["CDN/Cache", "Network"],
                "Cloudflare CDN/Cache and Network components",
                new("https://www.cloudflarestatus.com/")))
            .ToArray();

    private static IReadOnlyList<ProviderReport> ParseGitHub(string payload, DateTimeOffset now) =>
        ParseStatusPage(
            payload,
            "github-website",
            ["Git Operations", "Issues", "Pull Requests", "API Requests"],
            "GitHub website, repository and API components",
            new("https://www.githubstatus.com/"))
            .Concat(ParseStatusPage(
                payload,
                "github-actions",
                ["Actions"],
                "GitHub Actions",
                new("https://www.githubstatus.com/")))
            .ToArray();

    private static IReadOnlyList<ProviderReport> ParseRing(string payload, DateTimeOffset now) =>
        ParseStatusPage(payload, "amazon-ring", null, "Ring devices, apps and services", new("https://status.ring.com/"));

    /// <param name="componentNames">Exact components to report, or null for every non-group component.</param>
    private static IReadOnlyList<ProviderReport> ParseStatusPage(
        string payload,
        string entryId,
        string[]? componentNames,
        string scope,
        Uri pageUri)
    {
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        if (!root.TryGetProperty("components", out var components)
            || components.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Statuspage components are missing.");
        }

        var selected = components.EnumerateArray()
            .Where(component => componentNames is null
                ? !(component.TryGetProperty("group", out var group) && group.ValueKind == JsonValueKind.True)
                : component.TryGetProperty("name", out var name)
                    && componentNames.Contains(name.GetString(), StringComparer.Ordinal))
            .ToArray();
        if ((componentNames is null ? selected.Length == 0 : selected.Length != componentNames.Length)
            || selected.Any(component => !component.TryGetProperty("status", out var status)
                || status.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(status.GetString())))
        {
            throw new InvalidDataException("Expected Statuspage components are missing.");
        }

        var providerUpdated = ReadOptionalStatusDate(root, "page", "updated_at")
            ?? selected.Select(component => OptionalDate(component, "updated_at")).Max()
            ?? throw new InvalidDataException("Statuspage provider timestamp is missing.");
        var degraded = selected.Where(component =>
            !component.GetProperty("status").GetString()!.Equals("operational", StringComparison.Ordinal)).ToArray();
        if (degraded.Length == 0)
        {
            return [new(entryId, ProviderReportState.NoIncidents, scope, providerUpdated)];
        }

        var selectedIds = selected
            .Where(component => component.TryGetProperty("id", out _))
            .Select(component => component.GetProperty("id").GetString())
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        JsonElement? matchingIncident = null;
        if (root.TryGetProperty("incidents", out var incidents) && incidents.ValueKind == JsonValueKind.Array)
        {
            matchingIncident = incidents.EnumerateArray()
                .Where(incident => !incident.TryGetProperty("status", out var status)
                    || !status.GetString()!.Equals("resolved", StringComparison.Ordinal))
                .FirstOrDefault(incident => incident.TryGetProperty("components", out var incidentComponents)
                    && incidentComponents.EnumerateArray().Any(component =>
                        component.TryGetProperty("id", out var id)
                        && id.GetString() is { } componentId
                        && selectedIds.Contains(componentId)));
        }

        string title;
        Uri link = pageUri;
        if (matchingIncident is { ValueKind: not JsonValueKind.Undefined } incident)
        {
            title = incident.TryGetProperty("name", out var name)
                ? name.GetString() ?? "Provider incident"
                : "Provider incident";
            if (incident.TryGetProperty("shortlink", out var shortlink)
                && Uri.TryCreate(shortlink.GetString(), UriKind.Absolute, out var incidentUri)
                && incidentUri.Scheme == Uri.UriSchemeHttps)
            {
                link = incidentUri;
            }
        }
        else
        {
            var names = string.Join(", ", degraded.Select(component => component.GetProperty("name").GetString()));
            title = $"{names} reporting a non-operational status";
        }

        return [new(entryId, ProviderReportState.Incident, scope, providerUpdated,
            IncidentTitle: title, IncidentLink: link)];
    }

    private static IReadOnlyList<ProviderReport> ParseMicrosoftConsumer(string payload, DateTimeOffset now)
    {
        const string scope = "Outlook.com in Microsoft consumer service status";
        using var document = JsonDocument.Parse(payload);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Microsoft consumer status is not an array.");
        }

        var outlook = document.RootElement.EnumerateArray().FirstOrDefault(post =>
            post.ValueKind == JsonValueKind.Object
            && post.TryGetProperty("ServiceWorkloadName", out var name)
            && name.ValueKind == JsonValueKind.String
            && name.GetString() == "Outlook.com");
        if (outlook.ValueKind != JsonValueKind.Object
            || !outlook.TryGetProperty("Status", out var statusValue)
            || statusValue.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(statusValue.GetString()))
        {
            throw new InvalidDataException("Outlook.com status is missing.");
        }

        var status = statusValue.GetString()!.Trim();
        var updated = LenientDate(outlook, "LastUpdatedTime");
        if (status.Equals("Operational", StringComparison.OrdinalIgnoreCase))
        {
            return [new("microsoft-outlook", ProviderReportState.NoIncidents, scope, updated)];
        }

        var title = outlook.TryGetProperty("Title", out var titleValue)
            && titleValue.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(titleValue.GetString())
                ? titleValue.GetString()!.Trim()
                : $"Outlook.com reports {status}";
        return [new("microsoft-outlook", ProviderReportState.Incident, scope, updated, IncidentTitle: title)];
    }

    private static IReadOnlyList<ProviderReport> ParseAppleICloud(string payload, DateTimeOffset now) =>
        ParseAppleStatus(payload, now, "apple-icloud", "iCloud services in Apple System Status",
            name => name.Contains("iCloud", StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<ProviderReport> ParseAppleDeveloper(string payload, DateTimeOffset now) =>
        ParseAppleStatus(payload, now, "apple-developer", "Apple Developer system status services", _ => true);

    // Apple publishes the same service/event shape on both status pages; only these statuses are known to be inactive.
    private static readonly string[] InactiveAppleEventStatuses =
        ["resolved", "completed", "upcoming", "scheduled", "cancelled", "canceled"];

    private static IReadOnlyList<ProviderReport> ParseAppleStatus(
        string payload,
        DateTimeOffset now,
        string entryId,
        string scope,
        Func<string, bool> matches)
    {
        using var document = JsonDocument.Parse(UnwrapJsonp(payload));
        var root = document.RootElement;
        if (!root.TryGetProperty("services", out var services) || services.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Apple status services are missing.");
        }

        var selected = services.EnumerateArray()
            .Where(service => service.TryGetProperty("serviceName", out var name)
                && name.ValueKind == JsonValueKind.String
                && matches(name.GetString()!))
            .ToArray();
        if (selected.Length == 0)
        {
            throw new InvalidDataException("Expected Apple status services are missing.");
        }

        if (root.TryGetProperty("drpost", out var drpost) && drpost.ValueKind == JsonValueKind.True)
        {
            var message = root.TryGetProperty("drMessage", out var drMessage)
                && drMessage.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(drMessage.GetString())
                    ? drMessage.GetString()!.Trim()
                    : "Apple reports a widespread service issue";
            return [new(entryId, ProviderReportState.Incident, scope, IncidentTitle: message)];
        }

        var active = new List<(string Service, string Message, DateTimeOffset? Posted)>();
        foreach (var service in selected)
        {
            if (!service.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("Apple status events are missing.");
            }

            foreach (var item in events.EnumerateArray().Where(item => IsActiveAppleEvent(item, now)))
            {
                var message = item.TryGetProperty("message", out var text)
                    && text.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(text.GetString())
                        ? text.GetString()!.Trim()
                        : "Service issue";
                var posted = item.TryGetProperty("datePosted", out var datePosted) && datePosted.ValueKind == JsonValueKind.String
                    ? ReadDate(datePosted.GetString())
                    : null;
                active.Add((service.GetProperty("serviceName").GetString()!, message, posted ?? EpochDate(item, "epochStartDate")));
            }
        }

        if (active.Count == 0)
        {
            return [new(entryId, ProviderReportState.NoIncidents, scope)];
        }

        var latest = active.OrderByDescending(item => item.Posted).First();
        var title = $"{latest.Service}: {latest.Message}";
        return [new(
            entryId,
            ProviderReportState.Incident,
            ScopeText([.. active.Select(item => item.Service)]),
            latest.Posted,
            IncidentTitle: active.Count == 1 ? title : $"{active.Count} active reports; latest: {title}")];
    }

    private static bool IsActiveAppleEvent(JsonElement item, DateTimeOffset now)
    {
        if (item.TryGetProperty("eventStatus", out var status) && status.ValueKind == JsonValueKind.String
            && InactiveAppleEventStatuses.Contains(status.GetString(), StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }
        if (EpochDate(item, "epochEndDate") is { } end && end <= now) return false;
        return EpochDate(item, "epochStartDate") is not { } start || start <= now;
    }

    private static DateTimeOffset? EpochDate(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt64(out var milliseconds)
                ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)
                : null;

    // Apple's developer page wraps its JSON in jsonCallback(...); it is read as data, never executed.
    private static string UnwrapJsonp(string payload)
    {
        const string callback = "jsonCallback(";
        var text = payload.Trim();
        if (!text.StartsWith(callback, StringComparison.Ordinal)) return text;
        text = text.TrimEnd(';').TrimEnd();
        if (!text.EndsWith(')'))
        {
            throw new InvalidDataException("Apple status JSONP is incomplete.");
        }
        return text[callback.Length..^1];
    }

    // Microsoft uses year-one placeholder dates; treat them and unreadable values as no provider timestamp.
    private static DateTimeOffset? LenientDate(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            && value.TryGetDateTimeOffset(out var parsed) && parsed.Year >= 2000
                ? parsed
                : null;

    private static bool IsActiveGoogleIncident(JsonElement incident, DateTimeOffset now)
    {
        var begin = OptionalDate(incident, "begin");
        if (begin is null || begin > now) return false;
        if (!incident.TryGetProperty("end", out var end) || end.ValueKind == JsonValueKind.Null) return true;
        return end.GetDateTimeOffset() > now;
    }

    private static string[] ProductNames(JsonElement incident) =>
        StringArray(incident, "affected_products", "title").ToArray();

    private static string[] CurrentLocationNames(JsonElement incident) =>
        StringArray(incident, "currently_affected_locations", "title").ToArray();

    private static IEnumerable<string> StringArray(JsonElement incident, string property, string value)
    {
        if (!incident.TryGetProperty(property, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var item in array.EnumerateArray())
        {
            if (item.TryGetProperty(value, out var text)
                && text.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(text.GetString()))
            {
                yield return text.GetString()!;
            }
        }
    }

    private static string GoogleIncidentTitle(JsonElement incident)
    {
        if (incident.TryGetProperty("most_recent_update", out var update)
            && update.TryGetProperty("text", out var text))
        {
            var lines = text.GetString()?.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries) ?? [];
            var nextSummary = false;
            foreach (var line in lines)
            {
                var trimmed = line.Trim().Trim('*');
                if (trimmed.Equals("Summary", StringComparison.OrdinalIgnoreCase)
                    || trimmed.Equals("Summary:", StringComparison.OrdinalIgnoreCase)
                    || trimmed.Equals("Title", StringComparison.OrdinalIgnoreCase)
                    || trimmed.Equals("Title:", StringComparison.OrdinalIgnoreCase))
                {
                    nextSummary = true;
                    continue;
                }
                if (nextSummary && !string.IsNullOrWhiteSpace(trimmed))
                {
                    return trimmed;
                }
            }
        }

        return incident.TryGetProperty("service_name", out var service)
            ? service.GetString() ?? "Provider incident"
            : "Provider incident";
    }

    private static string ScopeText(IReadOnlyList<string> values)
    {
        var items = values.Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.Ordinal).Take(4).ToArray();
        var remaining = values.Distinct(StringComparer.Ordinal).Count() - items.Length;
        return items.Length == 0 ? "Published provider scope"
            : remaining > 0 ? $"{string.Join(", ", items)} +{remaining} more" : string.Join(", ", items);
    }

    private static DateTimeOffset? ReadOptionalStatusDate(JsonElement root, string child, string property)
    {
        if (!root.TryGetProperty(child, out var value) || value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        return OptionalDate(value, property);
    }

    private static DateTimeOffset? OptionalDate(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }
        return value.GetDateTimeOffset();
    }

    private static DateTimeOffset? ReadDate(string? value)
    {
        if (value is null) return null;
        var normalized = value;
        foreach (var (abbreviation, offset) in UsTimeZoneOffsets)
        {
            if (!normalized.EndsWith(" " + abbreviation, StringComparison.Ordinal)) continue;
            normalized = normalized[..^abbreviation.Length] + offset;
            break;
        }

        return DateTimeOffset.TryParse(
            normalized,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal,
            out var parsed)
            ? parsed
            : null;
    }

    private static DateTimeOffset RequiredDate(string? value, string field) =>
        ReadDate(value) ?? throw new InvalidDataException($"{field} is missing or invalid.");

    private static Uri? ReadUri(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;

    private static readonly (string Name, string Offset)[] UsTimeZoneOffsets =
    [
        ("PST", "-08:00"), ("PDT", "-07:00"),
        ("MST", "-07:00"), ("MDT", "-06:00"),
        ("CST", "-06:00"), ("CDT", "-05:00"),
        ("EST", "-05:00"), ("EDT", "-04:00")
    ];

    private sealed record FeedDefinition(
        string Key,
        IReadOnlyList<string> EntryIds,
        Func<string, DateTimeOffset, IReadOnlyList<ProviderReport>> Parse);
}
