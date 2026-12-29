using Gymvoryn.Devices.Core;

namespace Gymvoryn.Tests;

public class UniversalTests
{
    [Fact]
    public void CatalogIsCandidateEvidenceOnly()
    {
        var profiles = DeviceCatalog.Profiles;
        Assert.Equal(74, profiles.Select(x => (x.Vendor, x.Model)).Distinct().Count());
        Assert.Equal(3, profiles.Select(x => x.Vendor).Distinct().Count());
        Assert.All(profiles, x => Assert.True(x.Evidence is Compatibility.Unknown or Compatibility.Documented));
        Assert.Contains(profiles, x => x.Model == "ASA1222E" && x.Features!.Contains("Fingerprint"));
    }

    [Fact]
    public async Task AllSimulatorProfilesRejectFailedAuthentication()
    {
        foreach (var profile in Enum.GetValues<SyntheticProfile>())
        {
            var port = Assert.IsType<DeviceSimulator>(new SimulatorFactory().Create(profile));
            port.AuthenticationAccepted = false;
            Assert.Equal(DeviceResult.AuthenticationFailed, (await port.ExecuteAsync(new(DeviceAction.Connect), default)).Result);
            port.AuthenticationAccepted = true;
            await port.ExecuteAsync(new(DeviceAction.Connect), default);
            var info = await port.ExecuteAsync(new(DeviceAction.Information), default);
            Assert.True(info.Simulated);
            Assert.Contains(profile.ToString(), info.Model);
            Assert.DoesNotContain(DeviceAction.Enroll, port.Capabilities);
        }
    }

    [Theory]
    [InlineData(SyntheticProfile.ZkController, 1)]
    [InlineData(SyntheticProfile.HikvisionController, 2)]
    [InlineData(SyntheticProfile.DahuaController, 4)]
    public async Task SyntheticDoorScope(SyntheticProfile profile, int doors)
    {
        var port = new DeviceSimulator { Profile = profile };
        var scan = new Scan("E", "42", new(2026, 12, 29), Direction.Out, doors, Verification.Card);
        port.Emit(scan);
        Assert.Throws<ArgumentOutOfRangeException>(() => port.Emit(scan with { Door = doors + 1 }));
        await port.ExecuteAsync(new(DeviceAction.Connect), default);
        var row = Assert.Single((await port.ExecuteAsync(new(DeviceAction.History), default)).Events!);
        Assert.Equal(scan, row);
    }
}
