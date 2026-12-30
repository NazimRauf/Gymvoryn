using Gymvoryn.Devices.Core;

namespace Gymvoryn.Tests;

public class ControllerTests
{
    [Fact]
    public void ControllerEvidenceHasNoPhysicalClaims()
    {
        var panels = DeviceCatalog.Profiles.Where(x=>x.Controller).ToArray();
        Assert.Equal(16,panels.Length);
        Assert.Equal(4,panels.Single(x=>x.Model=="C3-400").Readers);
        Assert.Null(panels.Single(x=>x.Model=="C2").Doors);
        Assert.All(panels,p=>Assert.Null(p.Sdk));
    }
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    public void SyntheticInventory(int count)
    {
        var panel = new SyntheticPanel(count);
        Assert.Equal(count*2,panel.Readers.Count);
        Assert.True(panel.Status.Synthetic);
        var e = new PanelEvent(Guid.NewGuid(),count,count*2,"event",new(2026,1,1),AccessSignal.ControllerFailure);
        panel.Emit(e,DateTimeOffset.UtcNow);
        Assert.Throws<IOException>(()=>panel.Read(0,1));
        panel.Emit(e with { Signal=AccessSignal.Exit },DateTimeOffset.UtcNow);
        Assert.Equal(AccessSignal.Exit,Assert.Single(panel.Read(1,1)).Signal);
        Assert.Throws<InvalidDataException>(()=>panel.Emit(e with { Reader=99 },DateTimeOffset.UtcNow));
    }
}
