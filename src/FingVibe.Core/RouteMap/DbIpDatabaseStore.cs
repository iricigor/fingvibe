using System.IO.Compression;
using System.Net;
using MaxMind.Db;

namespace FingVibe.Core.RouteMap;

public sealed record RouteLocation(string? City, string? Region, string? CountryCode, string? Country,
    double Latitude, double Longitude)
{
    public string Label => City ?? Region ?? Country ?? "Unknown location";
}

public sealed record RouteOperator(long Number, string? Organization);

public interface IRouteGeoLookup
{
    RouteLocation? Locate(IPAddress address);
    RouteOperator? FindOperator(IPAddress address);
}

public enum DbIpDatabaseKind { City, Asn }

public sealed record DbIpDatabaseInfo(DbIpDatabaseKind Kind, bool Installed, DateTimeOffset? BuildDate,
    DateTimeOffset? InstalledAt, string? LastError)
{
    public TimeSpan? Age(DateTimeOffset now) => InstalledAt is { } installed ? now - installed : null;

    public bool IsDue(DateTimeOffset now) => !Installed || Age(now) >= TimeSpan.FromDays(DbIpDatabaseStore.RefreshDays);
}

public sealed record DbIpDownloadProgress(DbIpDatabaseKind Kind, long BytesReceived, long? TotalBytes);

public sealed record DbIpUpdateResult(IReadOnlyList<DbIpDatabaseKind> Updated, IReadOnlyDictionary<DbIpDatabaseKind, string> Failures)
{
    public bool Succeeded => Failures.Count == 0;
}

/// <summary>
/// Local DB-IP Lite databases (CC BY 4.0). Lookups never leave this PC. Downloads are explicit, validated and
/// atomically replace the previous copy, so a failed or invalid download keeps the last valid database.
/// </summary>
public sealed class DbIpDatabaseStore : IRouteGeoLookup, IDisposable
{
    public const int RefreshDays = 30;
    public static readonly Uri AttributionUri = new("https://db-ip.com");

    private readonly string _directory;
    private readonly HttpClient _httpClient;
    private readonly TimeProvider _time;
    private readonly object _sync = new();
    private readonly SemaphoreSlim _updateLock = new(1, 1);
    private readonly Dictionary<DbIpDatabaseKind, Reader?> _readers = new();
    private readonly Dictionary<DbIpDatabaseKind, string> _errors = new();
    private bool _disposed;

    public DbIpDatabaseStore(string? directory = null, HttpClient? httpClient = null, TimeProvider? time = null)
    {
        _directory = directory ?? DefaultDirectory;
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _time = time ?? TimeProvider.System;
    }

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FingVibe", "RouteMap");

    public static IReadOnlyList<DbIpDatabaseKind> AllKinds { get; } = [DbIpDatabaseKind.City, DbIpDatabaseKind.Asn];

    public static string FileName(DbIpDatabaseKind kind) =>
        kind == DbIpDatabaseKind.City ? "dbip-city-lite.mmdb" : "dbip-asn-lite.mmdb";

    /// <summary>The month's file, then the previous month's in case this month's is not yet published.</summary>
    public static IReadOnlyList<Uri> DownloadUris(DbIpDatabaseKind kind, DateTimeOffset now)
    {
        var name = kind == DbIpDatabaseKind.City ? "city" : "asn";
        var month = new DateTime(now.UtcDateTime.Year, now.UtcDateTime.Month, 1);
        return new[] { month, month.AddMonths(-1) }
            .Select(value => new Uri($"https://download.db-ip.com/free/dbip-{name}-lite-{value:yyyy-MM}.mmdb.gz"))
            .ToArray();
    }

    public DbIpDatabaseInfo GetInfo(DbIpDatabaseKind kind)
    {
        lock (_sync)
        {
            _errors.TryGetValue(kind, out var error);
            var reader = OpenReader(kind);
            if (reader is null) return new(kind, false, null, null, error);
            var installedAt = new DateTimeOffset(File.GetLastWriteTimeUtc(PathFor(kind)), TimeSpan.Zero);
            return new(kind, true, new DateTimeOffset(reader.Metadata.BuildDate, TimeSpan.Zero), installedAt, error);
        }
    }

    public bool IsInstalled => AllKinds.All(kind => GetInfo(kind).Installed);

    public IReadOnlyList<DbIpDatabaseKind> DueKinds() =>
        AllKinds.Where(kind => GetInfo(kind).IsDue(_time.GetUtcNow())).ToArray();

    public RouteLocation? Locate(IPAddress address)
    {
        lock (_sync)
        {
            var record = Find(DbIpDatabaseKind.City, address);
            if (record is null || Child(record, "location") is not { } location
                || Number(location, "latitude") is not { } latitude || Number(location, "longitude") is not { } longitude)
                return null;
            var country = Child(record, "country");
            var region = record.TryGetValue("subdivisions", out var subdivisions) && subdivisions is IList<object> { Count: > 0 } list
                ? Name(list[0] as IDictionary<string, object>) : null;
            return new(Name(Child(record, "city")), region, country?.TryGetValue("iso_code", out var iso) == true ? iso as string : null,
                Name(country), latitude, longitude);
        }
    }

    public RouteOperator? FindOperator(IPAddress address)
    {
        lock (_sync)
        {
            var record = Find(DbIpDatabaseKind.Asn, address);
            if (record is null || Number(record, "autonomous_system_number") is not { } number) return null;
            return new((long)number, record.TryGetValue("autonomous_system_organization", out var name) ? name as string : null);
        }
    }

    public async Task<DbIpUpdateResult> UpdateAsync(IReadOnlyCollection<DbIpDatabaseKind> kinds,
        IProgress<DbIpDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        await _updateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(_directory);
            var updated = new List<DbIpDatabaseKind>();
            var failures = new Dictionary<DbIpDatabaseKind, string>();
            foreach (var kind in kinds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var temporary = Path.Combine(_directory, FileName(kind) + ".download");
                try
                {
                    await DownloadAsync(kind, temporary, progress, cancellationToken).ConfigureAwait(false);
                    Validate(kind, temporary);
                    lock (_sync)
                    {
                        CloseReader(kind);
                        File.Move(temporary, PathFor(kind), overwrite: true);
                        File.SetLastWriteTimeUtc(PathFor(kind), _time.GetUtcNow().UtcDateTime);
                        _errors.Remove(kind);
                    }
                    updated.Add(kind);
                }
                catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException
                    or InvalidDatabaseException or UnauthorizedAccessException
                    || exception is TaskCanceledException && !cancellationToken.IsCancellationRequested)
                {
                    var message = exception is TaskCanceledException ? "The download timed out." : exception.Message;
                    lock (_sync) _errors[kind] = message;
                    failures[kind] = message;
                }
                finally
                {
                    TryDelete(temporary);
                }
            }
            return new(updated, failures);
        }
        finally
        {
            _updateLock.Release();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _disposed = true;
            foreach (var kind in _readers.Keys.ToArray()) CloseReader(kind);
        }
    }

    private string PathFor(DbIpDatabaseKind kind) => Path.Combine(_directory, FileName(kind));

    private async Task DownloadAsync(DbIpDatabaseKind kind, string destination,
        IProgress<DbIpDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        HttpResponseMessage? response = null;
        foreach (var uri in DownloadUris(kind, _time.GetUtcNow()))
        {
            response?.Dispose();
            response = await _httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.NotFound) break;
        }
        using (response)
        {
            response!.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            await using var network = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var counting = new ProgressStream(network, read => progress?.Report(new(kind, read, total)));
            await using var gzip = new GZipStream(counting, CompressionMode.Decompress);
            await using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
                await gzip.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            if (total is { } expected && counting.BytesRead != expected)
                throw new InvalidDataException($"The download was truncated ({counting.BytesRead:N0} of {expected:N0} bytes).");
        }
    }

    private static void Validate(DbIpDatabaseKind kind, string path)
    {
        using var reader = new Reader(path, FileAccessMode.MemoryMapped);
        var expected = kind == DbIpDatabaseKind.City ? "DBIP-City" : "DBIP-ASN";
        if (!reader.Metadata.DatabaseType.StartsWith(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"The downloaded file is a {reader.Metadata.DatabaseType} database, not {expected}.");
        var sample = reader.Find<Dictionary<string, object>>(IPAddress.Parse("1.1.1.1"));
        var key = kind == DbIpDatabaseKind.City ? "location" : "autonomous_system_number";
        if (sample is null || !sample.ContainsKey(key))
            throw new InvalidDataException("The downloaded database did not return a sample record.");
    }

    private Dictionary<string, object>? Find(DbIpDatabaseKind kind, IPAddress address)
    {
        try
        {
            return OpenReader(kind)?.Find<Dictionary<string, object>>(address);
        }
        catch (InvalidDatabaseException exception)
        {
            _errors[kind] = exception.Message;
            CloseReader(kind);
            return null;
        }
    }

    private Reader? OpenReader(DbIpDatabaseKind kind)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_readers.TryGetValue(kind, out var reader) && reader is not null) return reader;
        if (!File.Exists(PathFor(kind))) return null;
        try
        {
            reader = new Reader(PathFor(kind), FileAccessMode.MemoryMapped);
            _readers[kind] = reader;
            return reader;
        }
        catch (Exception exception) when (exception is InvalidDatabaseException or IOException or UnauthorizedAccessException)
        {
            _errors[kind] = $"The saved database could not be opened: {exception.Message}";
            return null;
        }
    }

    private void CloseReader(DbIpDatabaseKind kind)
    {
        if (_readers.Remove(kind, out var reader)) reader?.Dispose();
    }

    private static IDictionary<string, object>? Child(IDictionary<string, object> record, string key) =>
        record.TryGetValue(key, out var value) ? value as IDictionary<string, object> : null;

    private static double? Number(IDictionary<string, object> record, string key) =>
        record.TryGetValue(key, out var value) && value is IConvertible convertible
            ? convertible.ToDouble(System.Globalization.CultureInfo.InvariantCulture) : null;

    private static string? Name(IDictionary<string, object>? record) =>
        record is not null && Child(record, "names") is { } names && names.TryGetValue("en", out var name) ? name as string : null;

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed class ProgressStream(Stream inner, Action<long> report) : Stream
    {
        public long BytesRead { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => BytesRead; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Count(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int Count(int read)
        {
            BytesRead += read;
            report(BytesRead);
            return read;
        }
    }
}
