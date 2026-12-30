using System.Text.Json;

namespace Gymvoryn.Devices.Core;

public enum Compatibility { Unknown, Documented, AdapterImplemented, SimulatorVerified, HardwareVerified, Unsupported }
public record DeviceProfile(string Vendor, string Family, string Model, string? Variant = null,
    string? Source = null, IReadOnlyList<string>? Features = null, string? Firmware = null,
    int? Doors = null, string? Sdk = null, int? Readers = null, string? EvidenceModel = null,
    string? EvidenceUrl = null, bool? IsapiListed = null, string? EvidenceLimitations = null,
    bool? EthernetDocumented = null, bool? UsbAttendanceImportExport = null,
    string? RelatedVariantEvidence = null, string? HardwareEvidence = null)
{
    public bool HikvisionPanel => Vendor=="Hikvision" && Family is "Controller" or "Distributed";
    public bool DahuaPanel => Vendor=="Dahua" && Family is "ASC1" or "ASC2" or "ASC3" or "ASC4";
    public bool LogicalPanel => Controller || HikvisionPanel || DahuaPanel;
    // Fixture limits only. Catalog capacity stays unknown.
    public int PlanningDoors => DahuaPanel ? 4 : Doors ?? 32;
    public int PlanningReaders => DahuaPanel ? 8 : Readers ?? 64;
    public bool SupportsPlanning(string protocol) => Controller && protocol=="Controller SDK" ||
        HikvisionPanel && protocol is "ISAPI" or "HCNetSDK" ||
        DahuaPanel && protocol is "HTTP" or "NetSDK";
    public bool Controller => Vendor == "ZKTeco" && (Family is "C3" or "C3 Plus" or "inBio" or "inBio Pro" ||
        Model is "inBio Pro Plus" or "Atlas Bio" or "C2" or "InBioPC");
    public Compatibility Evidence => Source == null ? Compatibility.Unknown : Compatibility.Documented;
}

public static class DeviceCatalog
{
    public static IReadOnlyList<DeviceProfile> Profiles { get; } = Read();

    private static IReadOnlyList<DeviceProfile> Read()
    {
        using var source = typeof(DeviceCatalog).Assembly.GetManifestResourceStream("Gymvoryn.Devices.Core.Catalog.json")!;
        return Array.AsReadOnly(JsonSerializer.Deserialize<DeviceProfile[]>(source, JsonSerializerOptions.Web)!);
    }
}

public enum SyntheticProfile { ZkStandalone, ZkPush, ZkController, HikvisionTerminal, HikvisionController, DahuaTerminal, DahuaFaceTerminal, DahuaController }
public enum Verification { Unknown, Card, Fingerprint, Face, Pin }

// Implementations must atomically persist the page and next offset or neither.
public interface IPullJournal
{
    // Fixture-only journals may have no registration directory.
    IPullJournal ForVendor(string vendor) => this;
    Task<long> Position(Guid device, CancellationToken token);
    Task Commit(Guid device, long expected, IReadOnlyList<Scan> page, bool simulated, CancellationToken token);
}
public interface IDeviceAdapterFactory
{
    IDevicePort Create(SyntheticProfile profile);
}

public sealed class SimulatorFactory : IDeviceAdapterFactory
{
    public IDevicePort Create(SyntheticProfile profile) => Enum.IsDefined(profile)
        ? new DeviceSimulator { Profile = profile }
        : throw new ArgumentOutOfRangeException(nameof(profile));
}

public interface IDeviceEventSubscriber
{
    IAsyncEnumerable<Scan> SubscribeAsync(CancellationToken cancellation);
}

public interface IDeviceUserManager
{
    Task<DeviceResult> SetEnabledAsync(string user, bool enabled, CancellationToken cancellation);
}

public interface IDeviceEnrollmentProvider
{
    Task<DeviceResult> RequestOnDeviceAsync(string user, Verification method, CancellationToken cancellation);
}

public interface IAccessController
{
    IReadOnlyList<Reader> Readers { get; }
}
public sealed record Reader(int Door, int ReaderId, Direction Direction);
