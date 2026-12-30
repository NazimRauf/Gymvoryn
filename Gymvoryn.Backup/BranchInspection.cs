using System.Text.Json;
using System.Security.Cryptography;

namespace Gymvoryn.Backup;

// Bounded, read-only inspection. No extraction, database writes or execution of archive contents.
internal sealed class BranchInspection(Snapshot expected):Stream
{
    private readonly byte[] line=new byte[4*1024*1024];
    private int used;
    private bool header;
    private long records;
    private readonly Dictionary<string,HashSet<string>> identities=new(StringComparer.Ordinal);
    private readonly List<(string Category,string Key)> references=[];
    public long Finish()
    {
        if(!header || used!=0 || records>200_000) throw new InvalidDataException();
        foreach(var reference in references)
            if(!identities.TryGetValue(reference.Category,out var known) || !known.Contains(reference.Key))
                throw new InvalidDataException();
        return records;
    }
    private void Accept()
    {
        if(used==0) throw new InvalidDataException();
        using var doc=JsonDocument.Parse(line.AsMemory(0,used),new(){MaxDepth=32,AllowDuplicateProperties=false});
        var row=doc.RootElement;
        if(row.ValueKind!=JsonValueKind.Object) throw new InvalidDataException();
        if(!header)
        {
            if(!row.TryGetProperty("format",out var f) || f.ValueKind!=JsonValueKind.String ||
                f.GetString()!="branch-jsonl-v1" || row.EnumerateObject().Count()!=1) throw new InvalidDataException();
            header=true;
            return;
        }
        if(row.EnumerateObject().Count()!=2 || !row.TryGetProperty("category",out var category) ||
            category.ValueKind!=JsonValueKind.String || !expected.Categories.Contains(category.GetString()) ||
            !row.TryGetProperty("record",out var data) || data.ValueKind!=JsonValueKind.Object ||
            !Matches(data,"tenant",expected.Owner.Tenant) || !Matches(data,"branch",expected.Owner.Branch))
            throw new InvalidDataException();
        if(records>=200_000) throw new InvalidDataException();
        var name=category.GetString()!;
        var id=Required(data,name switch
        {
            "members"=>"id",
            "member_events" or "membership_events" or "member_finance" or "device_activity" or "access_settings"=>"operation",
            "access_journal" or "observations"=>"operation",
            _=>throw new InvalidDataException()
        });
        var identity=name switch
        {
            "access_journal"=>Required(data,"installation")+":"+Text(data,"kind")+":"+id,
            "observations"=>Required(data,"installation")+":"+Text(data,"kind")+":"+id,
            _=>id
        };
        if(!identities.TryGetValue(name,out var set)) identities[name]=set=[];
        if(!set.Add(identity)) throw new InvalidDataException();

        // Resolve relationships after streaming so row order cannot change validation.
        void Ref(string? target,string? key) { if(target is not null && key is not null) references.Add((target,key)); }
        switch(name)
        {
            case "member_events": Ref("members",Required(data,"member")); break;
            case "membership_events":
                Ref("members",Optional(data,"member"));
                Ref("membership_events",Optional(data,"plan_id"));
                break;
            case "member_finance":
                Ref("members",Required(data,"member"));
                Ref("membership_events",Optional(data,"period"));
                Ref("member_finance",Optional(data,"source"));
                break;
            case "device_activity":
                Ref("members",Optional(data,"member"));
                Ref("device_activity",Optional(data,"device"));
                Ref("device_activity",Optional(data,"target"));
                break;
            case "access_settings":
                Ref("members",Required(data,"member"));
                Ref("device_activity",Optional(data,"mapping"));
                break;
        }
        if(category.GetString()=="observations" && (!data.TryGetProperty("kind",out var kind) ||
            kind.ValueKind!=JsonValueKind.String || kind.GetString() is not ("scan" or "result"))) throw new InvalidDataException();
        records++;
    }
    private static string Required(JsonElement data,string key)
    {
        var result=Optional(data,key);
        if(result is null) throw new InvalidDataException();
        return result;
    }
    private static string Text(JsonElement data,string key)=>data.TryGetProperty(key,out var value) &&
        value.ValueKind==JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()) && value.GetString()!.Length<=64
        ? value.GetString()! : throw new InvalidDataException();
    private static string? Optional(JsonElement data,string key)
    {
        if(!data.TryGetProperty(key,out var value) || value.ValueKind==JsonValueKind.Null) return null;
        return value.ValueKind==JsonValueKind.String && value.TryGetGuid(out var id) && id!=Guid.Empty
            ? id.ToString("N") : throw new InvalidDataException();
    }
    private static bool Matches(JsonElement data,string key,Guid id)=>data.TryGetProperty(key,out var field) &&
        field.ValueKind==JsonValueKind.String && field.TryGetGuid(out var actual) && actual==id;
    public override void Write(byte[] bytes,int offset,int count)
    {
        var data=bytes.AsSpan(offset,count);
        while(!data.IsEmpty)
        {
            var stop=data.IndexOf((byte)'\n');
            int length=stop<0?data.Length:stop;
            if(length>line.Length-used) throw new InvalidDataException();
            data[..length].CopyTo(line.AsSpan(used));
            used+=length;
            if(stop<0) return;
            Accept();
            used=0;
            data=data[(stop+1)..];
        }
    }
    protected override void Dispose(bool disposing)
    {
        CryptographicOperations.ZeroMemory(line);
        base.Dispose(disposing);
    }
    public override void Flush(){}
    public override bool CanWrite=>true;
    public override bool CanRead=>false;
    public override bool CanSeek=>false;
    public override long Length=>throw new NotSupportedException();
    public override long Position {get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
    public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
    public override void SetLength(long value)=>throw new NotSupportedException();
    public override int Read(byte[] data,int offset,int count)=>throw new NotSupportedException();
}
