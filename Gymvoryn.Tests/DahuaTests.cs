using Gymvoryn.Devices.Core;
using Gymvoryn.Devices.Core.Dahua;
using Gymvoryn.Devices.Core.Hikvision;

namespace Gymvoryn.Tests;

public class DahuaTests
{
    [Theory]
    [InlineData("HTTP", DahuaTransport.HttpCgi, DahuaState.DocumentationPending)]
    [InlineData("NetSDK", DahuaTransport.NetSdk, DahuaState.SdkUnavailable)]
    public async Task RegisteredCandidatesRemainUnavailable(string protocol, DahuaTransport transport, DahuaState state)
    {
        var candidates = DeviceCatalog.Profiles.Where(x => x.Vendor == "Dahua").ToArray();
        Assert.Equal(17, candidates.Length);
        foreach (var candidate in candidates)
        {
            var port = new DahuaPort(candidate.Model, protocol);
            Assert.Same(candidate, port.Profile);
            Assert.Equal(transport, port.Transport);
            Assert.Equal(state, port.Status);
            Assert.Empty(port.Capabilities);
            foreach (var action in Enum.GetValues<DeviceAction>())
                Assert.Equal(new DeviceReply(DeviceResult.Unsupported, false), await port.ExecuteAsync(new(action), default));
            Assert.Equal(DeviceResult.Unsupported, await port.SetEnabledAsync("fixture", true, default));
            Assert.Equal(DeviceResult.Unsupported, await port.RequestOnDeviceAsync("fixture", default, default));
        }
    }

    [Fact]
    public void VendorAndProtocolBoundaries()
    {
        foreach (var other in DeviceCatalog.Profiles.Where(x => x.Vendor != "Dahua"))
            Assert.Throws<ArgumentException>(() => new DahuaPort(other.Model, "NetSDK"));
        Assert.Throws<ArgumentException>(() => new DahuaPort("ASA1222EL", "HTTP/CGI"));
        Assert.Throws<ArgumentException>(() => new DahuaPort("ASA1222E", "ISAPI"));
        Assert.Throws<ArgumentException>(() => new HikvisionPort("ASA1222E", "ISAPI"));
        Assert.Equal(HikState.SdkUnavailable, new HikvisionPort("DS-K1A340", "HCNetSDK").Status);
    }

    [Fact]
    public async Task PersistedHttpRegistrationResolvesWithoutEnablingOperations()
    {
        // Registration stores HTTP. The adapter internally classifies the
        // candidate as HTTP/CGI while documented transport remains unavailable.
        var registrationProtocol = "HTTP";
        var adapter = new DahuaPort("ASA1222E", registrationProtocol);
        Assert.Equal(DahuaTransport.HttpCgi, adapter.Transport);
        Assert.Equal(DahuaState.DocumentationPending, adapter.Status);
        Assert.Empty(adapter.Capabilities);
        Assert.Equal(DeviceResult.Unsupported, (await adapter.ExecuteAsync(new(DeviceAction.Connect), default)).Result);
        Assert.Equal(DeviceResult.Unsupported, await adapter.SetEnabledAsync("fixture", true, default));
    }
}
