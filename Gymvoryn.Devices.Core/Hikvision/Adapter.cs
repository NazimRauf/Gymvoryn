namespace Gymvoryn.Devices.Core.Hikvision;

public enum HikState { Available, SdkUnavailable, ArchitectureMismatch, InitializationFailed,
    DocumentationPending, Unsupported, HardwareVerificationPending }

public sealed class HikvisionPort : UnavailablePort, IDeviceUserManager, IDeviceEnrollmentProvider
{
    public HikState Status { get; }
    public DeviceProfile Profile { get; }
    public HikvisionPort(string model,string protocol)
    {
        Profile=DeviceCatalog.Profiles.SingleOrDefault(x=>x.Vendor=="Hikvision" && x.Model==model)
            ?? throw new ArgumentException("Unknown Hikvision candidate.");
        Status=protocol switch
        {
            "HCNetSDK"=>HikState.SdkUnavailable,
            "ISAPI" when Profile.IsapiListed==true=>HikState.HardwareVerificationPending,
            "ISAPI"=>HikState.DocumentationPending,
            _=>HikState.Unsupported
        };
    }
    public Task<DeviceResult> SetEnabledAsync(string user,bool enabled,CancellationToken cancellation) => Reject(cancellation);
    public Task<DeviceResult> RequestOnDeviceAsync(string user,Verification method,CancellationToken cancellation) => Reject(cancellation);
    private static Task<DeviceResult> Reject(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(DeviceResult.Unsupported);
    }
}
