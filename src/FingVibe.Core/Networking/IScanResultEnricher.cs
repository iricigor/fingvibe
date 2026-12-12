using System.Net;
using System.Net.NetworkInformation;
using FingVibe.Core.Models;

namespace FingVibe.Core.Networking;

public interface IScanResultEnricher
{
    Task<ScanEnrichment> EnrichAsync(
        IPAddress address, Task<ScanDiscovery> discoveryTask, CancellationToken cancellationToken,
        int? responseTtl, PhysicalAddress? confirmedMac) =>
        EnrichAsync(address, discoveryTask, cancellationToken, responseTtl);

    Task<ScanEnrichment> EnrichAsync(
        IPAddress address,
        Task<ScanDiscovery> discoveryTask,
        CancellationToken cancellationToken,
        int? responseTtl = null);

    // Quick-phase identity only: MAC and an already-loaded vendor, without network probes beyond the neighbor table.
    Task<ScanEnrichment> IdentifyAsync(IPAddress address, PhysicalAddress? confirmedMac, CancellationToken cancellationToken) =>
        Task.FromResult(new ScanEnrichment(null, confirmedMac, "Unknown", []));
}

public sealed record ScanDiscovery(
    IReadOnlyDictionary<IPAddress, IReadOnlyList<SsdpDeviceInfo>> SsdpDevices,
    IReadOnlyDictionary<IPAddress, MdnsDeviceInfo> MdnsDevices);

public sealed record ScanEnrichment(
    string? DeviceName,
    PhysicalAddress? MacAddress,
    string VendorName,
    IReadOnlyList<OpenPort> OpenPorts,
    DeviceClassification? Classification = null)
{
    public IReadOnlyList<ReportedDeviceValue> ReportedValues { get; init; } = [];
    public IReadOnlyList<ServiceAdvertisement> ServiceAdvertisements { get; init; } = [];
}
