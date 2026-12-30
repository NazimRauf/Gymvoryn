using Gymvoryn.Backup;
using System.Security.Cryptography;

namespace Gymvoryn.Tests.Backup;

internal sealed class Vault : IRecoveryKeys
{
    private readonly Dictionary<Guid,byte[]> material=[];
    public Guid Active {get;private set;}
    public Vault()=>Rotate();
    public void Rotate()=>material[Active=Guid.NewGuid()]=RandomNumberGenerator.GetBytes(32);
    public byte[] Open(Guid id)=>material.TryGetValue(id,out var key)?key.ToArray():throw new CryptographicException();
}
internal sealed class Fixture : IBackupSource
{
    public Snapshot Description {get;}=new(new(Boundary.Branch,Guid.NewGuid(),Guid.NewGuid(),Guid.Empty),
        "1","demo",17,"fixture",["synthetic"],[]);
    public Request Request()=>new(Guid.NewGuid(),Purpose.Manual,Description,DateTimeOffset.UtcNow);
    public byte[] Data {get;}=RandomNumberGenerator.GetBytes(600000);
    public bool Fail;
    public async Task WriteTo(Stream destination,CancellationToken token)
    {
        await destination.WriteAsync(Data,token);
        if(Fail) throw new IOException("fixture interruption");
    }
}

public class EnvelopeTests
{
    [Fact]
    public async Task InterruptedOutputCannotVerifyAndBranchCannotRequestDatabaseDump()
    {
        var source=new Fixture {Fail=true};
        var request=source.Request();
        var keys=new Vault();
        using var file=new MemoryStream();
        await Assert.ThrowsAsync<IOException>(()=>Envelope.Seal(file,request,source,keys,default));
        Assert.Throws<EndOfStreamException>(()=>Envelope.Verify(file,request.Id,source.Description.Owner,keys,default));
        var tools=new PostgresTools("unconfigured",new Dictionary<string,string>(),TimeSpan.FromMinutes(1));
        Assert.Throws<InvalidDataException>(()=>new LogicalDump(tools,new("gym_demo",5432,"none",false),source.Description.Owner,"1","1"));
    }
    [Fact]
    public async Task RotationRetainsOldKeyAndRejectsWrongScope()
    {
        var source=new Fixture();
        var keys=new Vault();
        var request=source.Request();
        using var file=new MemoryStream();
        await Envelope.Seal(file,request,source,keys,default);
        keys.Rotate();
        var m=Envelope.Verify(file,request.Id,source.Description.Owner,keys,default);
        Assert.NotEqual(keys.Active,m.KeyId);
        Assert.Equal(source.Data.Length,m.PlainBytes);
        Assert.Equal(file.Length,m.FileBytes);
        Assert.Throws<CryptographicException>(()=>Envelope.Verify(file,request.Id,source.Description.Owner,new Vault(),default));
        Assert.Throws<InvalidDataException>(()=>Envelope.Verify(file,request.Id,source.Description.Owner with {Tenant=Guid.NewGuid()},keys,default));
    }
    [Fact]
    public async Task CorruptionTruncationVersionAndTrailingDataFailClosed()
    {
        var source=new Fixture();
        var keys=new Vault();
        var request=source.Request();
        using var file=new MemoryStream();
        await Envelope.Seal(file,request,source,keys,default);
        void Check(byte[] bytes)=>Envelope.Verify(new MemoryStream(bytes),request.Id,source.Description.Owner,keys,default);
        foreach(int index in new[]{26,100,(int)file.Length-30,(int)file.Length-1})
        {
            var bytes=file.ToArray();
            bytes[index]^=1;
            Assert.ThrowsAny<CryptographicException>(()=>Check(bytes));
        }
        var version=file.ToArray();
        version[3]++;
        Assert.Throws<InvalidDataException>(()=>Check(version));
        Assert.Throws<EndOfStreamException>(()=>Check(file.ToArray()[..^1]));
        Assert.Throws<InvalidDataException>(()=>Check([..file.ToArray(),0]));
    }
}
