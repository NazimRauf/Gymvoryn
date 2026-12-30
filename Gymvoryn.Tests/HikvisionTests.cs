using Gymvoryn.Devices.Core;
using Gymvoryn.Devices.Core.Hikvision;

namespace Gymvoryn.Tests;

public partial class HikvisionTests
{
    [Fact]
    public void CandidateEvidence()
    {
        var profiles=DeviceCatalog.Profiles.Where(x=>x.Vendor=="Hikvision").ToArray();
        Assert.Equal(21,profiles.Length);
        Assert.Equal(10,profiles.Count(x=>x.HikvisionPanel));
        Assert.Equal(14,profiles.Count(x=>x.IsapiListed==true));
        Assert.All(profiles,x=>Assert.True(new Uri(x.EvidenceUrl!).Host.EndsWith(".hikvision.com",StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("DS-K1T804","ISAPI",HikState.HardwareVerificationPending)]
    [InlineData("DS-K2700","ISAPI",HikState.DocumentationPending)]
    [InlineData("DS-K1A340","HCNetSDK",HikState.SdkUnavailable)]
    [InlineData("DS-K1A340","other",HikState.Unsupported)]
    public async Task SelectionCannotEnablePhysicalWrites(string model,string protocol,HikState expected)
    {
        var p=new HikvisionPort(model,protocol);
        Assert.Equal(expected,p.Status);
        Assert.Empty(p.Capabilities);
        Assert.Equal(DeviceResult.Unsupported,await p.SetEnabledAsync("test",true,default));
        Assert.Equal(DeviceResult.Unsupported,(await p.ExecuteAsync(new(DeviceAction.Connect),default)).Result);
    }
}
