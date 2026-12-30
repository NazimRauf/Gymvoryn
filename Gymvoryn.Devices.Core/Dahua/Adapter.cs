namespace Gymvoryn.Devices.Core.Dahua;

public enum DahuaState
{
    SdkUnavailable,
    DocumentationPending,
    Unsupported,
    HardwareVerificationPending
}

public enum DahuaTransport
{
    HttpCgi,
    NetSdk
}

/// <summary>
/// Fail-closed capability boundary. Manufacturer listings alone do not enable
/// network operations or establish a Dahua protocol contract.
/// </summary>
public sealed class DahuaPort : UnavailablePort, IDeviceUserManager, IDeviceEnrollmentProvider
{
    public DeviceProfile Profile { get; }
    public DahuaState Status { get; }
    public DahuaTransport Transport { get; }

    public DahuaPort(string model, string protocol)
    {
        Profile = DeviceCatalog.Profiles.SingleOrDefault(x =>
            x.Vendor == "Dahua" && x.Model == model)
            ?? throw new ArgumentException("Unknown Dahua candidate.", nameof(model));

        Transport = protocol switch
        {
            // Registration persists HTTP. Keep the unresolved vendor protocol
            // classified as CGI internally without enabling network operations.
            "HTTP" => DahuaTransport.HttpCgi,
            "NetSDK" => DahuaTransport.NetSdk,
            _ => throw new ArgumentException("Unsupported Dahua transport.", nameof(protocol))
        };

        Status = Transport == DahuaTransport.NetSdk
            ? DahuaState.SdkUnavailable
            : DahuaState.DocumentationPending;
    }

    public SyntheticPanel CreateSyntheticPanel(Guid controller, int capacity = 10_000) =>
        Profile.DahuaPanel ? new(Profile.PlanningDoors, controller, capacity) : throw new NotSupportedException();

    public Task<DeviceResult> SetEnabledAsync(string user, bool enabled, CancellationToken cancellation) =>
        Reject(cancellation);

    public Task<DeviceResult> RequestOnDeviceAsync(string user, Verification method, CancellationToken cancellation) =>
        Reject(cancellation);

    private static Task<DeviceResult> Reject(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        return Task.FromResult(DeviceResult.Unsupported);
    }
}
