using System.Collections.Concurrent;
using System.Net;
using FingVibe.Core.Models;

namespace FingVibe.App;

// Keeps the latest responding result per address; slow-phase enrichment replaces quick-phase presence.
internal sealed class ScanResultBuffer : IProgress<ScanResult>
{
    private readonly ConcurrentDictionary<IPAddress, ScanResult> _results = new();

    public void Report(ScanResult result)
    {
        if (result.Status == HostStatus.Alive)
        {
            _results[result.Address] = result;
        }
    }

    public IReadOnlyList<ScanResult> Results => _results.Values.ToArray();
}
