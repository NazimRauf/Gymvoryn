using Gymvoryn.Devices.ZK.Push;
using System.Text;
using System.Text.Json;

namespace Gymvoryn.Tests;

public class PushTests
{
    internal static object Row(string id) => new { id, user="99", time="2026-01-01T10:00:00", direction="in", method="card" };
    internal static byte[] Packet(Guid device, string kind, object[] records, Guid? command = null, string serial = "FIX01") =>
        JsonSerializer.SerializeToUtf8Bytes(new {device, serial, firmware="test.1", kind, records, command});

    [Theory]
    [InlineData("hello")]
    [InlineData("poll")]
    [InlineData("ack")]
    public void NonAttendance(string kind)
    {
        var data = Packet(Guid.NewGuid(), kind, [], kind == "ack" ? Guid.NewGuid() : null);
        Assert.Empty(SyntheticReceiver.Parse(data).Records);
    }

    [Theory]
    [InlineData("2026-01-01", "2026-02-29")]
    [InlineData("card", "template")]
    [InlineData("attendance", "unlock")]
    [InlineData("direction", "extra")]
    [InlineData("FIX01", "bad serial")]
    [InlineData("user", "id")]
    public void RejectsMalformed(string from, string to)
    {
        var original = Encoding.UTF8.GetString(Packet(Guid.NewGuid(),"attendance",[Row("a")]));
        Assert.Throws<FormatException>(() => SyntheticReceiver.Parse(Encoding.UTF8.GetBytes(original.Replace(from,to))));
    }

    [Fact]
    public void PreservesDistinctRecordsAtSameWallTime()
    {
        var rows = Enumerable.Range(1,100).Select(i => Row(i.ToString())).ToArray();
        var result = SyntheticReceiver.Parse(Packet(Guid.NewGuid(),"attendance",rows));
        Assert.Equal(100,result.Records.Select(x=>x.EventId).Distinct().Count());
        Assert.All(result.Records, r => Assert.Equal(DateTimeKind.Unspecified,r.WallTime.Kind));
        Assert.Throws<FormatException>(()=>SyntheticReceiver.Parse(Packet(Guid.NewGuid(),"attendance",[..rows,Row("101")])));
        Assert.Throws<FormatException>(()=>SyntheticReceiver.Parse(new byte[65537]));
    }
}
