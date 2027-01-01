using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Gymvoryn.Backup;

// Trusted operator configuration only. Neither connection parameters nor tool paths come from HTTP.
public sealed record PgEndpoint(string Database,int Port,string PassFile,bool Isolated);
public sealed class PostgresTools(string directory,IReadOnlyDictionary<string,string> approved,TimeSpan timeout)
{
    private static string Role(PgEndpoint endpoint)=>endpoint.Isolated?"gym_recovery_stage":"gym_backup_reader";
    private static string[] Connection(PgEndpoint e)
    {
        if(e.Port is <1 or >65535 || !Regex.IsMatch(e.Database, e.Isolated?
            @"\Agym_stage_[a-f0-9]{32}\z":@"\Agym_[a-z0-9_]{1,50}\z") ||
            !Path.IsPathFullyQualified(e.PassFile) || !File.Exists(e.PassFile) ||
            File.GetAttributes(e.PassFile).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
        return ["--host=127.0.0.1","--port="+e.Port,"--username="+Role(e),"--no-password","--dbname="+e.Database];
    }

    private async Task Run(string tool,PgEndpoint endpoint,string[] args,Action<Stream,CancellationToken>? input,Stream? output,CancellationToken ct)
    {
        if(timeout<=TimeSpan.Zero || timeout>TimeSpan.FromHours(4) || !Path.IsPathFullyQualified(directory) ||
            !approved.TryGetValue(tool,out var digest)) throw new InvalidDataException();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        var token=deadline.Token;
        var file=Path.Combine(directory,tool+(OperatingSystem.IsWindows()?".exe":""));
        await using var pinned=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(!string.Equals(digest,Convert.ToHexString(await SHA256.HashDataAsync(pinned,token)),StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        var start=new ProcessStartInfo(file){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=directory,
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true};
        start.Environment.Clear();
        if(OperatingSystem.IsWindows()) start.Environment["SystemRoot"]=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        start.Environment["PGPASSFILE"]=endpoint.PassFile;
        start.Environment["PGCONNECT_TIMEOUT"]="10";
        start.Environment["PGSSLMODE"]="verify-full";
        foreach(var arg in args) start.ArgumentList.Add(arg);
        using var child=Process.Start(start)??throw new IOException();
        void Stop()
        {
            try { if(!child.HasExited) child.Kill(true); }
            catch(InvalidOperationException) {}
            catch(System.ComponentModel.Win32Exception) {}
        }
        using var cancel=token.Register(Stop);
        async Task Feed()
        {
            try
            {
                if(input!=null) await Task.Run(()=>input(child.StandardInput.BaseStream,token),token);
                child.StandardInput.Close();
            }
            catch { Stop(); throw; }
        }
        async Task Drain()
        {
            try
            {
                var stream=child.StandardOutput.BaseStream;
                if(output is MemoryStream small)
                {
                    var bytes=new byte[4097];
                    var n=await stream.ReadAtLeastAsync(bytes,bytes.Length,false,token);
                    if(n==bytes.Length) throw new InvalidDataException();
                    small.Write(bytes,0,n);
                }
                else await stream.CopyToAsync(output??Stream.Null,token);
            }
            catch { Stop(); throw; }
        }
        try
        {
            await Task.WhenAll(child.StandardError.BaseStream.CopyToAsync(Stream.Null,token),Drain(),Feed(),child.WaitForExitAsync(token));
            if(child.ExitCode!=0) throw new IOException("PostgreSQL utility failed.");
        }
        finally { Stop(); }
    }

    private async Task Probe(PgEndpoint endpoint,string utility,CancellationToken ct)
    {
        var connection=Connection(endpoint);
        foreach(var name in new[]{utility,"psql"})
        {
            using var result=new MemoryStream();
            await Run(name,endpoint,["--version"],null,result,ct);
            if(!Encoding.ASCII.GetString(result.ToArray()).Contains("(PostgreSQL) 17.",StringComparison.Ordinal))
                throw new InvalidDataException();
        }
        using var version=new MemoryStream();
        const string check="SELECT current_setting('server_version_num')::int / 10000 FROM pg_roles WHERE rolname=current_user AND rolcanlogin AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreaterole AND NOT rolcreatedb AND NOT rolreplication AND NOT EXISTS(SELECT FROM pg_auth_members WHERE member=pg_roles.oid OR roleid=pg_roles.oid)";
        await Run("psql",endpoint,[..connection,"-X","-A","-t","--set=ON_ERROR_STOP=1","--command="+check],null,version,ct);
        if(Encoding.ASCII.GetString(version.ToArray()).Trim()!="17") throw new InvalidDataException();
    }

    /// <summary>Confirms an isolated recovery database is genuinely empty before any archive
    /// content is imported. The caller-provided RecoveryTarget.Empty flag is not trusted.</summary>
    internal async Task VerifyEmptyRecoveryStage(PgEndpoint endpoint,CancellationToken ct)
    {
        if(!endpoint.Isolated || !Regex.IsMatch(endpoint.Database, @"\Agym_stage_[a-f0-9]{32}\z"))
            throw new InvalidDataException();
        await Probe(endpoint,"psql",ct);
        const string sql="""
            SELECT current_database() || E'\n' ||
              NOT EXISTS (SELECT FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
                WHERE c.relkind IN ('r','p','v','m','S','f') AND n.nspname <> 'information_schema'
                  AND n.nspname !~ '^pg_(catalog|toast(_temp_[0-9]+)?|temp_[0-9]+)$') || E'\n' ||
              NOT EXISTS (SELECT FROM pg_catalog.pg_namespace WHERE nspname <> 'public' AND nspname <> 'information_schema'
                  AND nspname !~ '^pg_') || E'\n' ||
              NOT EXISTS (SELECT FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid=p.pronamespace
                  WHERE n.nspname='public') || E'\n' ||
              NOT EXISTS (SELECT FROM pg_catalog.pg_largeobject_metadata) || E'\n' ||
              NOT EXISTS (SELECT FROM pg_catalog.pg_extension WHERE extname <> 'plpgsql')
            """;
        using var result=new MemoryStream();
        await Run("psql",endpoint,[..Connection(endpoint),"-X","-A","-t","--set=ON_ERROR_STOP=1","--command="+sql],null,result,ct);
        var lines=Encoding.ASCII.GetString(result.ToArray()).Trim().Split('\n');
        if(lines.Length!=6 || !StringComparer.Ordinal.Equals(lines[0],endpoint.Database) ||
            lines.Skip(1).Any(value=>!StringComparer.Ordinal.Equals(value.Trim(),"t")))
            throw new InvalidDataException("Recovery stage is not an empty PostgreSQL 17 database.");
    }

    internal async Task Dump(PgEndpoint endpoint,Stream output,CancellationToken ct)
    {
        if(endpoint.Isolated) throw new InvalidDataException();
        await Probe(endpoint,"pg_dump",ct);
        await Run("pg_dump",endpoint,[..Connection(endpoint),"--format=custom","--compress=none","--data-only",
            "--no-owner","--no-acl","--no-blobs","--strict-names","--lock-wait-timeout=10s",
            ..LogicalDump.Tables.Select(t=>"--table=public."+t)],null,output,ct);
    }

    // Installation safety backups are complete PostgreSQL custom archives, not a selected
    // data-only export. pg_dump's non-zero exit (including RLS/permission failures) fails the
    // whole source write; callers must not publish a partial archive.
    internal async Task DumpFull(PgEndpoint endpoint,Stream output,CancellationToken ct)
    {
        if(endpoint.Isolated) throw new InvalidDataException();
        await Probe(endpoint,"pg_dump",ct);
        await Run("pg_dump",endpoint,[..Connection(endpoint),"--format=custom","--compress=none",
            "--no-owner","--no-acl","--lock-wait-timeout=10s"],null,output,ct);
    }

    public async Task<string[]> ReadExtensions(PgEndpoint endpoint,CancellationToken ct)
    {
        if(endpoint.Isolated) throw new InvalidDataException();
        await Probe(endpoint,"pg_dump",ct);
        using var result=new MemoryStream();
        const string sql="SELECT coalesce(string_agg(extname,E'\\n' ORDER BY extname),'') FROM pg_catalog.pg_extension WHERE extname <> 'plpgsql'";
        await Run("psql",endpoint,[..Connection(endpoint),"-X","-A","-t","--set=ON_ERROR_STOP=1","--command="+sql],null,result,ct);
        var text=Encoding.UTF8.GetString(result.ToArray());
        if(text.Length>8192 || text.Contains('\r') || text.Contains('\0')) throw new InvalidDataException();
        return FullDatabaseContract.NormalizeExtensions(text.Split('\n',StringSplitOptions.RemoveEmptyEntries));
    }

    // Restricted to internally created, isolated, pre-migrated staging targets. No public cutover API.
    internal async Task Restore(PgEndpoint target,Action<Stream,CancellationToken> trusted,CancellationToken ct)
    {
        if(!target.Isolated) throw new InvalidDataException();
        await Probe(target,"pg_restore",ct);
        await Run("pg_restore",target,[..Connection(target),"--exit-on-error","--single-transaction","--no-owner",
            "--no-acl","--data-only","--no-comments","--no-security-labels"],trusted,null,ct);
    }

    // Full-archive restore is restricted to the pre-created, isolated empty staging database.
    // There is deliberately no production cutover API here.
    internal async Task RestoreFull(PgEndpoint target,Action<Stream,CancellationToken> trusted,CancellationToken ct)
    {
        if(!target.Isolated) throw new InvalidDataException();
        await Probe(target,"pg_restore",ct);
        await Run("pg_restore",target,[..Connection(target),"--exit-on-error","--single-transaction","--section=pre-data",
            "--no-owner","--no-acl","--no-comments","--no-security-labels"],trusted,null,ct);
        await InstallTemporaryRestorePolicies(target,ct).ConfigureAwait(false);
        await Run("pg_restore",target,[..Connection(target),"--exit-on-error","--single-transaction","--section=data",
            "--no-owner","--no-acl","--no-comments","--no-security-labels"],trusted,null,ct);
        await Run("pg_restore",target,[..Connection(target),"--exit-on-error","--single-transaction","--section=post-data",
            "--no-owner","--no-acl","--no-comments","--no-security-labels"],trusted,null,ct);
    }

    private async Task InstallTemporaryRestorePolicies(PgEndpoint target,CancellationToken ct)
    {
        if(!target.Isolated || target.Database.Length!=43) throw new InvalidDataException();
        var suffix=target.Database["gym_stage_".Length..];
        if(!Regex.IsMatch(suffix,@"\A[a-f0-9]{32}\z")) throw new InvalidDataException();
        var policy="gymv_restore_"+suffix;
        var sql=$"""
            DO $gymvoryn_restore_access$
            DECLARE item record; policy_name text := '{policy}';
            BEGIN
                IF current_user <> 'gym_recovery_stage' OR current_database() <> '{target.Database}' THEN
                    RAISE EXCEPTION 'isolated recovery identity required';
                END IF;
                FOR item IN
                    SELECT c.oid,c.relname,c.relrowsecurity,c.relforcerowsecurity
                      FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
                     WHERE n.nspname='public' AND c.relkind IN ('r','p') AND c.relrowsecurity
                LOOP
                    IF NOT item.relforcerowsecurity OR EXISTS (
                        SELECT FROM pg_catalog.pg_policy p WHERE p.polrelid=item.oid AND p.polname=policy_name
                    ) THEN
                        RAISE EXCEPTION 'unsafe or conflicting staging RLS policy';
                    END IF;
                    EXECUTE format('CREATE POLICY %I ON public.%I FOR ALL TO gym_recovery_stage USING (true) WITH CHECK (true)',
                        policy_name,item.relname);
                END LOOP;
            END
            $gymvoryn_restore_access$;
            """;
        await Run("psql",target,[..Connection(target),"-X","--set=ON_ERROR_STOP=1","--command="+sql],null,null,ct);
    }
}

public sealed class LogicalDump : IBackupSource
{
    internal static readonly string[] Tables=["members","member_events","membership_events","member_finance",
        "device_activity","access_journal"];
    private readonly PostgresTools tools;
    private readonly PgEndpoint endpoint;
    public Snapshot Description {get;}
    public LogicalDump(PostgresTools tools,PgEndpoint endpoint,Owner owner,string app,string schema)
    {
        if(!owner.Valid || owner.Boundary==Boundary.Branch || endpoint.Isolated) throw new InvalidDataException();
        this.tools=tools;
        this.endpoint=endpoint;
        Description=new(owner,app,schema,17,"pg-custom-data-v1",[..Tables],[]);
    }
    public Task WriteTo(Stream destination,CancellationToken token)=>tools.Dump(endpoint,destination,token);
}

/// <summary>
/// Full installation database archive used as the migration/upgrade recovery point. This
/// intentionally includes schema, data, sequences, large objects, and database extension
/// declarations. pg_dump cannot dump cluster roles, external media files, operating-system
/// secrets, or non-exportable installation keys; those are explicitly outside this format.
/// </summary>
public sealed class FullInstallationDump : IBackupSource
{
    private readonly PostgresTools tools;
    private readonly PgEndpoint endpoint;
    public Snapshot Description { get; }

    public FullInstallationDump(PostgresTools tools,PgEndpoint endpoint,Owner owner,string app,string schema,
        IEnumerable<string>? extensions=null)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(endpoint);
        if(!FullDatabaseContract.IsValidOwner(owner) || endpoint.Isolated ||
            string.IsNullOrWhiteSpace(app) || app.Length>64 || string.IsNullOrWhiteSpace(schema) || schema.Length>128)
            throw new InvalidDataException("A full installation archive requires a valid installation scope and database identity.");
        var declared=FullDatabaseContract.NormalizeExtensions(extensions);
        this.tools=tools;
        this.endpoint=endpoint;
        Description=new(owner,app,schema,17,FullDatabaseContract.Format,FullDatabaseContract.Categories,declared);
    }

    public Task WriteTo(Stream destination,CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return WriteVerified(destination,token);
    }

    private async Task WriteVerified(Stream destination,CancellationToken token)
    {
        var actual=await tools.ReadExtensions(endpoint,token).ConfigureAwait(false);
        if(!actual.SequenceEqual(Description.Extensions,StringComparer.Ordinal))
            throw new InvalidDataException("Installed PostgreSQL extensions differ from the authenticated backup manifest metadata.");
        await tools.DumpFull(endpoint,destination,token).ConfigureAwait(false);
    }
}

/// <summary>Canonical completeness contract shared by full installation backup and restore.</summary>
public static class FullDatabaseContract
{
    public const string Format="postgres-custom-full-v1";
    private static readonly string[] Required=
    [
        "tenant_configuration","branches","members","membership_packages","membership_history",
        "financial_accounts","invoices_payments_refunds_ledger","cash_registers","attendance",
        "device_registrations_mappings","access_policies_schedules_permissions",
        "sync_outbox_inbox_checkpoints","application_settings","audit_history","supported_media"
    ];
    public static string[] Categories => (string[])Required.Clone();

    public static bool IsValidOwner(Owner owner)=>owner is {Valid:true,Boundary:Boundary.Installation};

    public static bool Covers(Snapshot? snapshot)
    {
        if(snapshot is null || !IsValidOwner(snapshot.Owner) || snapshot.PgMajor!=17 ||
            snapshot.Format!=Format || string.IsNullOrWhiteSpace(snapshot.App) ||
            string.IsNullOrWhiteSpace(snapshot.Schema) || snapshot.Categories is not {Length:>0 and <=128} ||
            snapshot.Extensions is null) return false;
        var categories=new HashSet<string>(snapshot.Categories,StringComparer.Ordinal);
        if(categories.Count!=snapshot.Categories.Length || !Required.All(categories.Contains)) return false;
        try { _=NormalizeExtensions(snapshot.Extensions); }
        catch(InvalidDataException) { return false; }
        return true;
    }

    public static string[] NormalizeExtensions(IEnumerable<string>? extensions)
    {
        if(extensions is null) return [];
        var items=extensions.ToArray();
        if(items.Length>64 || items.Any(x=>string.IsNullOrWhiteSpace(x) || x.Length>128 ||
            x.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c is '_' or '-' or '.')))) throw new InvalidDataException();
        var normalized=items.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if(normalized.Length!=items.Length) throw new InvalidDataException();
        return normalized;
    }
}
