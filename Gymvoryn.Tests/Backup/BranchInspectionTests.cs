using Gymvoryn.Backup;
using System.Text;
using System.Text.Json;

namespace Gymvoryn.Tests.Backup;

public sealed class BranchInspectionTests
{
    private sealed class Export(Owner scope,Guid tenant,string kind):IBackupSource
    {
        public Snapshot Description {get;}=new(scope,"1","1",17,"branch-jsonl-v1",["observations"],[]);
        public Task WriteTo(Stream destination,CancellationToken token)
        {
            var record=new {tenant,branch=scope.Branch,kind,operation=Guid.NewGuid(),installation=Guid.NewGuid()};
            var row=JsonSerializer.Serialize(new {category="observations",record});
            return destination.WriteAsync(Encoding.UTF8.GetBytes("{\"format\":\"branch-jsonl-v1\"}\n"+row+"\n"),token).AsTask();
        }
    }

    [Theory]
    [InlineData(true,"scan",true)]
    [InlineData(false,"scan",false)]
    [InlineData(true,"secret",false)]
    public async Task AuthenticatedPayloadStillRequiresOwnershipAndCategoryChecks(bool own,string kind,bool valid)
    {
        var scope=new Owner(Boundary.Branch,Guid.NewGuid(),Guid.NewGuid(),Guid.Empty);
        var export=new Export(scope,own?scope.Tenant:Guid.NewGuid(),kind);
        var keys=new Vault();
        var dir=Directory.CreateTempSubdirectory("gym-inspection-");
        try
        {
            var storage=new LocalStore(dir.FullName,scope);
            var request=new Request(Guid.NewGuid(),Purpose.RecoveryExport,export.Description,DateTimeOffset.UtcNow);
            var archive=await storage.Publish(request,export,keys,_=>{},default);
            long Inspect()=>storage.InspectBranch(archive,export.Description,keys,default);
            if(valid) Assert.Equal(1,Inspect());
            else Assert.Throws<InvalidDataException>(()=>Inspect());
        }
        finally
        {
            foreach(var f in dir.GetFiles("gym-*")) f.Delete();
            dir.Delete();
        }
    }

    [Theory]
    [InlineData("{\"format\":\"branch-jsonl-v2\"}\n",false)]
    [InlineData("{\"format\":\"branch-jsonl-v1\"}\n{\"category\":\"members\",\"record\":{}}\n",false)]
    public async Task RejectsUnsupportedOrIncompleteArchive(string body,bool valid)
    {
        var scope=new Owner(Boundary.Branch,Guid.NewGuid(),Guid.NewGuid(),Guid.Empty);
        var source=new RawExport(scope,body);
        var keys=new Vault();
        var dir=Directory.CreateTempSubdirectory("gym-inspection-");
        try
        {
            var storage=new LocalStore(dir.FullName,scope);
            var archive=await storage.Publish(new(Guid.NewGuid(),Purpose.RecoveryExport,source.Description,DateTimeOffset.UtcNow),source,keys,_=>{},default);
            if(valid) Assert.True(storage.InspectBranch(archive,source.Description,keys,default)>=0);
            else Assert.Throws<InvalidDataException>(()=>storage.InspectBranch(archive,source.Description,keys,default));
        }
        finally { foreach(var f in dir.GetFiles("gym-*")) f.Delete(); dir.Delete(); }
    }

    [Fact]
    public async Task RejectsDuplicateIdentitiesAndMissingMemberReferences()
    {
        var scope=new Owner(Boundary.Branch,Guid.NewGuid(),Guid.NewGuid(),Guid.Empty);
        var member=Guid.NewGuid();
        var duplicate=JsonSerializer.Serialize(new {category="members",record=new {tenant=scope.Tenant,branch=scope.Branch,id=member}});
        var orphan=JsonSerializer.Serialize(new {category="member_events",record=new {tenant=scope.Tenant,branch=scope.Branch,
            operation=Guid.NewGuid(),member=Guid.NewGuid()}});
        foreach(var body in new[]{duplicate+"\n"+duplicate+"\n",orphan+"\n"})
        {
            var source=new RawExport(scope,"{\"format\":\"branch-jsonl-v1\"}\n"+body);
            var keys=new Vault();
            var dir=Directory.CreateTempSubdirectory("gym-inspection-");
            try
            {
                var storage=new LocalStore(dir.FullName,scope);
                var archive=await storage.Publish(new(Guid.NewGuid(),Purpose.RecoveryExport,source.Description,DateTimeOffset.UtcNow),source,keys,_=>{},default);
                Assert.Throws<InvalidDataException>(()=>storage.InspectBranch(archive,source.Description,keys,default));
            }
            finally { foreach(var f in dir.GetFiles("gym-*")) f.Delete(); dir.Delete(); }
        }
    }

    private sealed class RawExport(Owner owner,string body):IBackupSource
    {
        public Snapshot Description {get;}=new(owner,"1","1",17,"branch-jsonl-v1",
            ["members","member_events","membership_events","member_finance","device_activity","access_journal","access_settings","observations"],[]);
        public Task WriteTo(Stream destination,CancellationToken token)=>destination.WriteAsync(Encoding.UTF8.GetBytes(body),token).AsTask();
    }
}
