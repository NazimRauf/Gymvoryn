using System.Security.Cryptography;
using Gymvoryn.Backup;

namespace Gymvoryn.Tests.Backup;

public class RecoveryTests
{
    private sealed class Guard(Guid allowed):IRestoreAuthority
    {
        public Task Demand(Guid actor,Owner owner,Guid backup,Guid target,CancellationToken ct)=>
            actor==allowed?Task.CompletedTask:throw new UnauthorizedAccessException();
    }
    private sealed class Target(RecoveryTarget target):IIsolatedTarget
    {
        public byte[]? Received;
        public RecoveryTarget Describe()=>target;
        public int ArchiveCopyPasses=>target.Expected.Format==FullDatabaseContract.Format?3:1;
        public Task Import(Action<Stream,CancellationToken> copy,CancellationToken ct)
        {
            for(var pass=0;pass<ArchiveCopyPasses;pass++)
            {
                using var output=new MemoryStream();
                copy(output,ct);
                Received=output.ToArray();
            }
            return Task.CompletedTask;
        }
        public Task<bool> Verify(Manifest archive,CancellationToken ct)=>
            Task.FromResult(Received!=null && Convert.ToHexString(SHA256.HashData(Received))==archive.Sha256);
    }
    [Fact]
    public async Task NewComputerRequiresCustodyAndStaysRestricted()
    {
        using var worker=RSA.Create(3072);
        using var recovery=RSA.Create(3072);
        var key=WrappedKey.Create(worker,recovery);
        var oldKeys=new WrappedKeyRing(key.Id,new Dictionary<Guid,byte[]>{{key.Id,key.Worker}},()=>worker);
        var newKeys=new WrappedKeyRing(key.Id,new Dictionary<Guid,byte[]>{{key.Id,key.Recovery}},()=>recovery);
        var fixture=new Fixture();
        using var output=new MemoryStream();
        var request=fixture.Request();
        await Envelope.Seal(output,request,fixture,oldKeys,default);
        var m=Envelope.Verify(output,request.Id,fixture.Description.Owner,newKeys,default);
        var target=new RecoveryTarget(Guid.NewGuid(),fixture.Description,long.MaxValue,true,true,false,true);
        var plan=RecoveryPlan.Evaluate(m,target);
        Assert.True(plan.ActivationRequired);
        Assert.False(plan.CutoverAllowed);
        Assert.False(RecoveryPlan.Evaluate(m with {Version=2},target).CanStage);
        Assert.False(RecoveryPlan.Evaluate(m,target with {ExistingSystem=true}).CanStage);
        Assert.False(RecoveryPlan.Evaluate(m,target with {Expected=fixture.Description with {PgMajor=16}}).CanStage);
        Assert.False(RecoveryPlan.Evaluate(m,target with {FreeBytes=1}).CanStage);
    }
    [Fact]
    public async Task IsolatedSyntheticRestoreCannotOverwriteOrCrossTenants()
    {
        var fixture=new Fixture();
        var vault=new Vault();
        var dir=Directory.CreateTempSubdirectory("gym-restore-");
        try
        {
            var store=new LocalStore(dir.FullName,fixture.Description.Owner);
            var runner=new BackupRunner(store,vault,TimeProvider.System);
            var job=runner.Queue(Guid.NewGuid(),Purpose.Manual);
            await runner.Tick(fixture,default);
            var actor=Guid.NewGuid();
            var engine=new RestoreEngine(store,vault,new Guard(actor));
            var spec=new RecoveryTarget(Guid.NewGuid(),fixture.Description,long.MaxValue,true,true,false,false);
            var target=new Target(spec);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>engine.StageAsync(Guid.NewGuid(),job.Id,target,null,default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>engine.StageAsync(actor,job.Id,new Target(spec with {Expected=new Fixture().Description}),null,default));
            await Assert.ThrowsAsync<InvalidDataException>(()=>engine.StageAsync(actor,job.Id,new Target(spec with {Empty=false}),null,default));
            await Assert.ThrowsAsync<InvalidOperationException>(()=>engine.StageAsync(actor,job.Id,new Target(spec with {ExistingSystem=true}),null,default));
            Assert.Null(target.Received);
            var result=await engine.StageAsync(actor,job.Id,target,null,default);
            Assert.Equal(fixture.Data,target.Received);
            Assert.True(result.Restricted);
            Assert.False(result.RecoveryQualified);
            Assert.Single(dir.GetFiles("*.gyb"));
        }
        finally
        {
            foreach(var file in dir.GetFiles("gym-*")) file.Delete();
            dir.Delete();
        }
    }
}
