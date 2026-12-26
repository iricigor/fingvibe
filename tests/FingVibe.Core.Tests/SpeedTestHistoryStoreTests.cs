using FingVibe.Core.Storage;
using Xunit;

namespace FingVibe.Core.Tests;

public sealed class SpeedTestHistoryStoreTests
{
    [Fact]
    public async Task KeepsOnlyLastFiveActualResultsInChronologicalOrderAfterRestart()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"speed-history-{Guid.NewGuid():N}.json");
        try
        {
            var store = new SpeedTestHistoryStore(path);
            Assert.Empty(await store.LoadAsync());
            foreach (var minute in new[] { 2, 1, 4, 3, 7, 6, 5 })
                await store.AppendAsync(new(DateTimeOffset.UnixEpoch.AddMinutes(minute), minute * 1_000_000, "PC", "Windows-selected route"));
            var restored = await new SpeedTestHistoryStore(path).LoadAsync();
            Assert.Equal(new[] { 3d, 4d, 5d, 6d, 7d }, restored.Select(item => item.DownloadBps / 1_000_000));
            Assert.All(restored, item => Assert.Equal("PC", item.Computer));
        }
        finally { File.Delete(path); File.Delete(path + ".lock"); }
    }

    [Fact]
    public async Task CorruptHistoryIsNotOverwrittenAndNonfiniteMeasurementsAreRejected()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"speed-history-{Guid.NewGuid():N}.json");
        try
        {
            await File.WriteAllTextAsync(path, "{broken");
            var store = new SpeedTestHistoryStore(path);
            await Assert.ThrowsAsync<InvalidDataException>(() => store.AppendAsync(new(DateTimeOffset.UtcNow, 1, "PC", "route")));
            Assert.Equal("{broken", await File.ReadAllTextAsync(path));
            await Assert.ThrowsAsync<ArgumentException>(() => store.AppendAsync(new(DateTimeOffset.UtcNow, double.NaN, "PC", "route")));
        }
        finally { File.Delete(path); File.Delete(path + ".lock"); }
    }

    [Fact]
    public async Task IndependentStoreInstancesSerializeSimultaneousAppendsWithoutLostMeasurements()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"speed-history-{Guid.NewGuid():N}.json");
        try
        {
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var writers = Enumerable.Range(1, 3).Select(index => Task.Run(async () =>
            {
                await start.Task;
                return await new SpeedTestHistoryStore(path).AppendAsync(
                    new(DateTimeOffset.UnixEpoch.AddMinutes(index), index * 1_000_000, $"PC {index}", "Windows-selected route"));
            })).ToArray();
            start.SetResult();
            await Task.WhenAll(writers);
            var restored = await new SpeedTestHistoryStore(path).LoadAsync();
            Assert.Equal(new[] { 1d, 2d, 3d }, restored.Select(item => item.DownloadBps / 1_000_000));
            Assert.Equal(3, restored.Select(item => item.Computer).Distinct().Count());
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path) + ".*.writing"));
        }
        finally { File.Delete(path); File.Delete(path + ".lock"); }
    }

    [Fact]
    public async Task NullJsonRecordsAreRejectedWithoutReplacingTheSavedFile()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"speed-history-{Guid.NewGuid():N}.json");
        try
        {
            await File.WriteAllTextAsync(path, "[null]");
            var store = new SpeedTestHistoryStore(path);
            await Assert.ThrowsAsync<InvalidDataException>(() => store.LoadAsync());
            await Assert.ThrowsAsync<InvalidDataException>(() => store.AppendAsync(new(DateTimeOffset.UtcNow, 1, "PC", "route")));
            Assert.Equal("[null]", await File.ReadAllTextAsync(path));
        }
        finally { File.Delete(path); File.Delete(path + ".lock"); }
    }
}
