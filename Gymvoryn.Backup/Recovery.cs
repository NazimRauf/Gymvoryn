using System.Diagnostics;

namespace Gymvoryn.Backup;

public sealed record RecoveryTarget(Guid Id,Snapshot Expected,long FreeBytes,bool Isolated,bool Empty,
    bool ExistingSystem,bool NewComputer);
public sealed record RecoveryPlan(Manifest Archive,RecoveryTarget Target,long RequiredBytes,string[] Blockers)
{
    public bool CanStage=>Blockers.Length==0;
    public bool CutoverAllowed=>false;
    public bool ActivationRequired=>Target.NewComputer;
    public static RecoveryPlan Evaluate(Manifest archive,RecoveryTarget target,bool safetyVerified=false)
    {
        var problems=new List<string>();
        var actual=archive.Request.Source;
        var expected=target.Expected;
        if(!expected.Owner.Valid || actual.Owner!=expected.Owner) throw new UnauthorizedAccessException();
        if(archive.Version!=1 || actual.Format!=expected.Format ||
            actual.Format==FullDatabaseContract.Format && !FullDatabaseContract.Covers(actual)) problems.Add("format");
        if(actual.App!=expected.App || actual.Schema!=expected.Schema) problems.Add("migration_required");
        if(actual.PgMajor!=17 || actual.PgMajor!=expected.PgMajor) problems.Add("postgres_version");
        if(!actual.Extensions.Order().SequenceEqual(expected.Extensions.Order())) problems.Add("extensions");
        if(!actual.Categories.Order().SequenceEqual(expected.Categories.Order())) problems.Add("coverage");
        if(!target.Isolated || !target.Empty || target.Id==Guid.Empty || target.Id==expected.Owner.Installation)
            problems.Add("fresh_isolation_required");
        if(target.ExistingSystem && !safetyVerified) problems.Add("safety_backup_required");
        if(archive.PlainBytes is <1 or >Envelope.MaxBytes) throw new InvalidDataException();
        long required=checked(archive.PlainBytes*3+64*1024*1024);
        if(target.FreeBytes<required) problems.Add("space");
        return new(archive,target,required,problems.ToArray());
    }
}

public interface IRestoreAuthority
{
    Task Demand(Guid actor,Owner owner,Guid backup,Guid target,CancellationToken ct);
}
public interface IIsolatedTarget
{
    RecoveryTarget Describe();
    /// <summary>Number of verified archive replay passes required by this target's restore format.</summary>
    int ArchiveCopyPasses => 1;
    Task Import(Action<Stream,CancellationToken> copy,CancellationToken ct);
    Task<bool> Verify(Manifest archive,CancellationToken ct);
}
public sealed record RecoveryResult(Guid Id,TimeSpan Elapsed,bool StagingChecksPassed)
{
    public bool Restricted=>true;
    public bool RecoveryQualified=>false;
}
public sealed record RestoreVerificationEvidence(Guid MigrationOperationId,Guid BackupId,Owner Owner,
    Guid IsolatedStageId,string ArchiveSha256,DateTimeOffset VerifiedAt,bool StagingChecksPassed);

public sealed class RestoreEngine(LocalStore store,IRecoveryKeys keys,IRestoreAuthority authority)
{
    public async Task<RecoveryResult> StageAsync(Guid actor,Guid id,IIsolatedTarget isolated,
        Func<CancellationToken,Task<Manifest>>? safety,CancellationToken ct)
    {
        var target=isolated.Describe();
        if(actor==Guid.Empty || id==Guid.Empty) throw new UnauthorizedAccessException();
        await authority.Demand(actor,target.Expected.Owner,id,target.Id,ct);
        var timer=Stopwatch.StartNew();
        var preliminary=await store.Verify(id,target.Expected.Owner,keys,ct);
        var checks=RecoveryPlan.Evaluate(preliminary,target);
        if(checks.Blockers.Any(x=>x!="safety_backup_required")) throw new InvalidDataException();
        Guid? point=null;
        if(target.ExistingSystem)
        {
            if(safety==null) throw new InvalidOperationException();
            var created=await safety(ct);
            point=created.Request.Id;
            if(point==id || created.Request.Purpose!=Purpose.Safety) throw new InvalidDataException();
        }
        using var lease=store.Acquire();
        var state=store.Read();
        var attempt=Guid.NewGuid();
        void Record(string code)
        {
            state.Notify(attempt,code,DateTimeOffset.UtcNow);
            store.Save(state);
        }
        Record("restore_requested");
        try
        {
            if(!state.Jobs.Any(j=>j.Id==id && j.Stage is Stage.Completed or Stage.RestoreTested))
                throw new InvalidDataException();
            if(point.HasValue)
            {
                var verified=await store.Verify(point.Value,target.Expected.Owner,keys,ct);
                if(verified.Request.Purpose!=Purpose.Safety || !state.Jobs.Any(j=>j.Id==point &&
                    j.Protected && j.Stage==Stage.Completed) || verified.Completed<preliminary.Completed)
                    throw new InvalidDataException();
            }
            using var handle=store.Open(id);
            var archive=Envelope.Verify(handle,id,target.Expected.Owner,keys,ct);
            if(!RecoveryPlan.Evaluate(archive,target,point.HasValue).CanStage) throw new InvalidDataException();
            await authority.Demand(actor,target.Expected.Owner,id,target.Id,ct);
            int copies=0;
            int expectedCopies=isolated.ArchiveCopyPasses;
            if(expectedCopies is <1 or >3 ||
                (archive.Request.Source.Format==FullDatabaseContract.Format && expectedCopies!=3) ||
                (archive.Request.Source.Format!=FullDatabaseContract.Format && expectedCopies!=1))
                throw new InvalidDataException("Isolated target archive replay count does not match the verified format.");
            await isolated.Import((destination,token)=>{
                if(Interlocked.Increment(ref copies)>expectedCopies) throw new InvalidOperationException();
                Envelope.CopyVerified(handle,archive,keys,destination,token);
            },ct);
            if(copies!=expectedCopies || !await isolated.Verify(archive,ct)) throw new InvalidDataException();
            Record("staging_checks_passed");
            return new(id,timer.Elapsed,true);
        }
        catch {Record("restore_rejected");throw;}
    }
}

public sealed class PostgresStage : IIsolatedTarget
{
    private readonly RecoveryTarget target;
    private readonly PgEndpoint endpoint;
    private readonly PostgresTools tools;
    private readonly Func<Manifest,CancellationToken,Task<bool>> verify;
    public PostgresStage(RecoveryTarget target,PgEndpoint endpoint,PostgresTools tools,
        Func<Manifest,CancellationToken,Task<bool>> verify)
    {
        if(!target.Isolated || !target.Empty || !endpoint.Isolated ||
            target.Expected.Format is not ("pg-custom-data-v1" or FullDatabaseContract.Format) ||
            target.Expected.Owner.Boundary==Boundary.Branch || endpoint.Database!="gym_stage_"+target.Id.ToString("N"))
            throw new UnauthorizedAccessException();
        this.target=target;
        this.endpoint=endpoint;
        this.tools=tools;
        this.verify=verify;
    }
    public RecoveryTarget Describe()=>target;
    public int ArchiveCopyPasses=>target.Expected.Format==FullDatabaseContract.Format?3:1;
    public async Task Import(Action<Stream,CancellationToken> copy,CancellationToken ct)
    {
        await tools.VerifyEmptyRecoveryStage(endpoint,ct).ConfigureAwait(false);
        if(target.Expected.Format==FullDatabaseContract.Format)
            await tools.RestoreFull(endpoint,copy,ct).ConfigureAwait(false);
        else
            await tools.Restore(endpoint,copy,ct).ConfigureAwait(false);
    }
    public Task<bool> Verify(Manifest archive,CancellationToken ct)=>verify(archive,ct);
}
