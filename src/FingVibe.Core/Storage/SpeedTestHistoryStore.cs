using System.Text.Json;
using System.Diagnostics;

namespace FingVibe.Core.Storage;

public sealed record CompletedSpeedTest(DateTimeOffset CompletedAt, double DownloadBps, string Computer, string RouteContext);

public sealed class SpeedTestHistoryStore(string path)
{
    private readonly string _path = Path.GetFullPath(path);
    private const int MaximumBytes = 64 * 1024;
    public const int MaximumResults = 3;

    public async Task<IReadOnlyList<CompletedSpeedTest>> LoadAsync()
    {
        if (!File.Exists(_path)) return [];
        await using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length > MaximumBytes) throw new InvalidDataException("Speed history exceeds the size limit.");
        try
        {
            var results = await JsonSerializer.DeserializeAsync<CompletedSpeedTest[]>(stream)
                ?? throw new InvalidDataException("Speed history is empty.");
            if (results.Length > MaximumResults || results.Any(result => !Valid(result)))
                throw new InvalidDataException("Speed history contains invalid completed measurements.");
            return results.OrderBy(result => result.CompletedAt).ToArray();
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Speed history is unreadable.", exception);
        }
    }

    public async Task<IReadOnlyList<CompletedSpeedTest>> AppendAsync(CompletedSpeedTest result)
    {
        if (!Valid(result)) throw new ArgumentException("A completed actual measurement and context are required.", nameof(result));
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // Re-read under the same exclusive path lock used by every app instance.
        // Keep the sidecar after release so another writer cannot lock a different file.
        await using var writerLock = await AcquireWriterLockAsync();
        var results = (await LoadAsync()).Append(result).OrderBy(item => item.CompletedAt).TakeLast(MaximumResults).ToArray();
        var staging = _path + $".{Guid.NewGuid():N}.writing";
        try
        {
            await using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, results);
                await stream.FlushAsync();
                stream.Flush(flushToDisk: true);
            }
            File.Move(staging, _path, overwrite: true);
        }
        finally
        {
            if (File.Exists(staging)) File.Delete(staging);
        }
        return results;
    }

    private async Task<FileStream> AcquireWriterLockAsync()
    {
        var waiting = Stopwatch.StartNew();
        while (true)
        {
            try { return new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException exception) when ((exception.HResult & 0xffff) is 32 or 33)
            {
                if (waiting.Elapsed >= TimeSpan.FromSeconds(5))
                    throw new IOException("Another FingVibe instance is still saving speed history. Retry after that instance finishes.", exception);
                await Task.Delay(20);
            }
        }
    }

    private static bool Valid(CompletedSpeedTest result) => result is not null
        && result.CompletedAt != default && double.IsFinite(result.DownloadBps) && result.DownloadBps >= 0
        && !string.IsNullOrWhiteSpace(result.Computer) && result.Computer.Length <= 256
        && !string.IsNullOrWhiteSpace(result.RouteContext) && result.RouteContext.Length <= 1024;
}
