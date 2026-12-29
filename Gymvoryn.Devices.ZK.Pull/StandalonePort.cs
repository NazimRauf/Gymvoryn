namespace Gymvoryn.Devices.ZK.Pull;

using Gymvoryn.Devices.Core;
using System.Net;
using System.Runtime.InteropServices;

public enum SdkState { Available, Unavailable, ArchitectureMismatch, InitializationFailed,
    UnsupportedDevice, DocumentationPending, HardwareVerificationPending }

public sealed class StandalonePort : UnavailablePort, IDeviceUserManager, IDeviceEnrollmentProvider
{
    public SdkState Status => SdkState.Unavailable;

    public static SdkState Assess(string model, Architecture? package, bool? initialized)
    {
        var candidate = DeviceCatalog.Profiles.SingleOrDefault(p => p.Vendor == "ZKTeco" &&
            p.Model == model && p.Family is "F" or "K" or "uFace" or "SpeedFace" or "SenseFace" or "MB");
        if (candidate is null) return SdkState.UnsupportedDevice;
        if (candidate.Sdk is null) return SdkState.DocumentationPending;
        if (package is null) return SdkState.Unavailable;
        if (package != RuntimeInformation.ProcessArchitecture) return SdkState.ArchitectureMismatch;
        return initialized switch
        {
            false => SdkState.InitializationFailed,
            true => SdkState.HardwareVerificationPending,
            null => SdkState.Unavailable
        };
    }

    public Task<DeviceResult> SetEnabledAsync(string user, bool enabled, CancellationToken cancellation) =>
        Reject(cancellation);
    public Task<DeviceResult> RequestOnDeviceAsync(string user, Verification method, CancellationToken cancellation) =>
        Reject(cancellation);
    private static Task<DeviceResult> Reject(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(DeviceResult.Unsupported);
    }
}

public sealed record PullSettings(Guid Device, string Model, string Firmware, string Host, int Port,
    string Zone, int TimeoutSeconds, int IntervalSeconds, int Retries, int? MachineNumber = null)
{
    public void Validate(Guid authorizedDevice, IPEndPoint approved, string branchZone)
    {
        if (Device == Guid.Empty || Device != authorizedDevice || Port != approved.Port ||
            Port is < 1 or > 65535 || Host != approved.Address.ToString() || Zone != branchZone ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(Zone, out _) || string.IsNullOrWhiteSpace(Firmware) ||
            TimeoutSeconds is < 1 or > 60 || IntervalSeconds is < 5 or > 3600 || Retries is < 0 or > 5 ||
            MachineNumber is < 1 || StandalonePort.Assess(Model, null, null) != SdkState.Unavailable)
            throw new InvalidDataException();
        var bytes = approved.Address.GetAddressBytes();
        if (bytes is not ([10, _, _, _] or [172, >= 16 and <= 31, _, _] or [192, 168, _, _])
            || bytes[3] is 0 or 255) throw new InvalidDataException();
    }
}
