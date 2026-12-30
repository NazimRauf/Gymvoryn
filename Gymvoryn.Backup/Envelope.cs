using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace Gymvoryn.Backup;

// Header = magic/version, vault key ID, random HKDF salt. Signed lengths distinguish
// data from the mandatory final encrypted manifest. No paths or member metadata outside.
public static class Envelope
{
    private const int Chunk=256*1024, Header=52, Tag=16;
    public const long MaxBytes=64L*1024*1024*1024;
    private const string Cipher="AES-256-GCM/HKDF-SHA256";
    private static AesGcm Open(IRecoveryKeys keys,byte[] header)
    {
        var master=keys.Open(new Guid(header.AsSpan(4,16)));
        Span<byte> key=stackalloc byte[32];
        try
        {
            if(master.Length!=32) throw new CryptographicException();
            HKDF.DeriveKey(HashAlgorithmName.SHA256,master,key,header.AsSpan(20,32),"Gymvoryn backup v1"u8);
            return new AesGcm(key,Tag);
        }
        finally { CryptographicOperations.ZeroMemory(master); CryptographicOperations.ZeroMemory(key); }
    }

    public static async Task Seal(Stream output,Request request,IBackupSource source,IRecoveryKeys keys,CancellationToken ct)
    {
        var keyId=keys.Active;
        if(keyId==Guid.Empty || request.Id==Guid.Empty || !request.Source.Owner.Valid ||
            !Enum.IsDefined(request.Purpose) || request.Source!=source.Description || output.Position!=0 || output.Length!=0)
            throw new InvalidDataException();
        byte[] header=new byte[Header+4];
        "GYB1"u8.CopyTo(header);
        keyId.TryWriteBytes(header.AsSpan(4));
        RandomNumberGenerator.Fill(header.AsSpan(20,32));
        using var aes=Open(keys,header);
        output.Write(header,0,Header);
        using var sink=new Sink(output,aes,header,ct);
        await source.WriteTo(sink,ct);
        sink.Finish(request,keyId);
    }

    private sealed class Sink(Stream output,AesGcm aes,byte[] header,CancellationToken token):Stream
    {
        private readonly byte[] buffer=new byte[Chunk],encrypted=new byte[Chunk];
        private readonly IncrementalHash hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private long total,sequence;
        private int used;
        public override void Write(byte[] data,int offset,int count)=>Write(data.AsSpan(offset,count));
        public override void Write(ReadOnlySpan<byte> data)
        {
            if(data.Length>MaxBytes-total) throw new InvalidDataException();
            hash.AppendData(data);
            total+=data.Length;
            while(!data.IsEmpty)
            {
                token.ThrowIfCancellationRequested();
                int n=Math.Min(Chunk-used,data.Length);
                data[..n].CopyTo(buffer.AsSpan(used));
                used+=n;
                data=data[n..];
                if(used==Chunk){ Frame(buffer,false); used=0; }
            }
        }
        private void Frame(ReadOnlySpan<byte> data,bool last)
        {
            token.ThrowIfCancellationRequested();
            Span<byte> nonce=stackalloc byte[12],tag=stackalloc byte[Tag];
            nonce.Clear();
            BinaryPrimitives.WriteInt64BigEndian(nonce[4..],sequence++);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(Header),last?-data.Length:data.Length);
            aes.Encrypt(nonce,data,encrypted.AsSpan(0,data.Length),tag,header);
            output.Write(header,Header,4);
            output.Write(encrypted,0,data.Length);
            output.Write(tag);
        }
        public void Finish(Request request,Guid keyId)
        {
            if(total==0) throw new InvalidDataException();
            if(used>0) Frame(buffer.AsSpan(0,used),false);
            var manifest=new Manifest(1,request,DateTimeOffset.UtcNow,keyId,Cipher,total,0,
                Convert.ToHexString(hash.GetHashAndReset()),"Encrypted");
            for(int i=0;i<5;i++)
            {
                var bytes=JsonSerializer.SerializeToUtf8Bytes(manifest);
                if(bytes.Length>16384) throw new InvalidDataException();
                long size=output.Position+4+bytes.Length+Tag;
                if(size==manifest.FileBytes){Frame(bytes,true);return;}
                manifest=manifest with {FileBytes=size};
            }
            throw new InvalidDataException();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){hash.Dispose();CryptographicOperations.ZeroMemory(buffer);}
            base.Dispose(disposing);
        }
        public override bool CanRead=>false;
        public override bool CanWrite=>true;
        public override bool CanSeek=>false;
        public override long Position {get=>total;set=>throw new NotSupportedException();}
        public override long Length=>total;
        public override void Flush(){}
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
    }

    public static Manifest Verify(Stream file,Guid id,Owner owner,IRecoveryKeys keys,CancellationToken ct)=>
        Read(file,id,owner,keys,null,ct);

    // The caller must hold an exclusive, immutable handle for both passes.
    internal static Manifest CopyVerified(Stream file,Manifest expected,IRecoveryKeys keys,Stream isolated,CancellationToken ct)
    {
        var request=expected.Request;
        var actual=Verify(file,request.Id,request.Source.Owner,keys,ct);
        if(!JsonSerializer.SerializeToUtf8Bytes(actual).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(expected)))
            throw new InvalidDataException();
        return Read(file,request.Id,request.Source.Owner,keys,isolated,ct);
    }

    private static Manifest Read(Stream file,Guid id,Owner owner,IRecoveryKeys keys,Stream? isolated,CancellationToken ct)
    {
        if(id==Guid.Empty || !owner.Valid || file.Length>MaxBytes+32L*1024*1024) throw new InvalidDataException();
        file.Position=0;
        var header=new byte[Header+4];
        file.ReadExactly(header,0,Header);
        if(!header.AsSpan(0,4).SequenceEqual("GYB1"u8)) throw new InvalidDataException();
        using var aes=Open(keys,header);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] data=new byte[Chunk],plain=new byte[Chunk],tag=new byte[Tag],nonce=new byte[12];
        long total=0;
        bool partial=false;
        try
        {
            for(long seq=0;seq<=MaxBytes/Chunk;seq++)
            {
                ct.ThrowIfCancellationRequested();
                file.ReadExactly(header,Header,4);
                int length=BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(Header));
                if(length is 0 or >Chunk or < -16384 || length>0 && partial) throw new InvalidDataException();
                int n=Math.Abs(length);
                file.ReadExactly(data,0,n);
                file.ReadExactly(tag);
                BinaryPrimitives.WriteInt64BigEndian(nonce.AsSpan(4),seq);
                aes.Decrypt(nonce,data.AsSpan(0,n),tag,plain.AsSpan(0,n),header);
                if(length<0)
                {
                    var m=JsonSerializer.Deserialize<Manifest>(plain.AsSpan(0,n));
                    if(m is not {Version:1,Cipher:Cipher,Status:"Encrypted"} || m.Request?.Source?.Owner!=owner ||
                        m.Request.Id!=id || !Enum.IsDefined(m.Request.Purpose) || m.KeyId!=new Guid(header.AsSpan(4,16)) ||
                        m.Request.Source.Categories is not {Length:>0 and <=128} || m.Request.Source.Extensions==null ||
                        m.Completed<m.Request.Created || total==0 || m.PlainBytes!=total || m.FileBytes!=file.Length ||
                        file.Position!=file.Length || m.Sha256!=Convert.ToHexString(hash.GetHashAndReset()))
                        throw new InvalidDataException();
                    return m;
                }
                total+=n;
                if(total>MaxBytes) throw new InvalidDataException();
                partial=n<Chunk;
                hash.AppendData(plain,0,n);
                isolated?.Write(plain,0,n);
            }
            throw new InvalidDataException();
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}
