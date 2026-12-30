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
        const string check="SELECT current_setting('server_version_num')::int / 10000 FROM pg_roles WHERE rolname=current_user AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreaterole AND NOT rolcreatedb AND NOT EXISTS(SELECT FROM pg_auth_members WHERE member=pg_roles.oid)";
        await Run("psql",endpoint,[..connection,"-X","-A","-t","--set=ON_ERROR_STOP=1","--command="+check],null,version,ct);
        if(Encoding.ASCII.GetString(version.ToArray()).Trim()!="17") throw new InvalidDataException();
    }

    internal async Task Dump(PgEndpoint endpoint,Stream output,CancellationToken ct)
    {
        if(endpoint.Isolated) throw new InvalidDataException();
        await Probe(endpoint,"pg_dump",ct);
        await Run("pg_dump",endpoint,[..Connection(endpoint),"--format=custom","--compress=none","--data-only",
            "--no-owner","--no-acl","--no-blobs","--strict-names","--lock-wait-timeout=10s",
            ..LogicalDump.Tables.Select(t=>"--table=public."+t)],null,output,ct);
    }

    // Restricted to internally created, isolated, pre-migrated staging targets. No public cutover API.
    internal async Task Restore(PgEndpoint target,Action<Stream,CancellationToken> trusted,CancellationToken ct)
    {
        if(!target.Isolated) throw new InvalidDataException();
        await Probe(target,"pg_restore",ct);
        await Run("pg_restore",target,[..Connection(target),"--exit-on-error","--single-transaction","--no-owner",
            "--no-acl","--data-only","--no-comments","--no-security-labels"],trusted,null,ct);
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
