using System.Net;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace Gymvoryn.Devices.Core.Hikvision;

internal sealed record Identity(string Model,string Serial,string Firmware);
internal sealed record Reservation(DeviceScope Scope, string Address, int Port, string Model,
    string Serial, string Firmware, int ConnectSeconds=5, int RequestSeconds=10, int Retries=2)
{
    internal Uri Validate(DeviceScope authorized,IPEndPoint endpoint)
    {
        if(!Scope.Valid || Scope!=authorized || Address!=endpoint.Address.ToString() || Port!=endpoint.Port ||
            Port is <1 or >65535 || endpoint.Address.GetAddressBytes() is not
            ([10,_,_,>0 and <255] or [172,>=16 and <=31,_,>0 and <255] or [192,168,_,>0 and <255]) ||
            ConnectSeconds is <1 or >30 || RequestSeconds is <1 or >60 || Retries is <0 or >3 ||
            new[]{Model,Serial,Firmware}.Any(v=>string.IsNullOrWhiteSpace(v)||v.Length>128||v.Any(char.IsControl)))
            throw new InvalidDataException();
        return new UriBuilder("https",Address,Port).Uri;
    }
    public override string ToString()=>"Restricted device reservation";
}

internal static class Isapi
{
    internal const int Limit=65536;
    internal const string InfoPath="/ISAPI/System/deviceInfo";
    internal const string CountPath="/ISAPI/AccessControl/AcsEventTotalNum?format=json";
    internal static HttpRequestMessage Request(bool count)
    {
        if(!count)return new(HttpMethod.Get,InfoPath);
        return new(HttpMethod.Post,CountPath)
        {
            Content=new StringContent("""{"AcsEventTotalNumCond":{"major":0,"minor":0,"picEnable":false}}""",
                Encoding.UTF8,"application/json")
        };
    }

    internal static Identity DeviceInfo(byte[] bytes)
    {
        if(bytes.Length>Limit)throw new InvalidDataException();
        using var text=new StringReader(new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF'));
        using var reader=XmlReader.Create(text,new XmlReaderSettings{
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=Limit,
            IgnoreComments=true,IgnoreProcessingInstructions=true
        });
        var fields=new Dictionary<string,string>(StringComparer.Ordinal);
        string? field=null;
        string? ns=null;
        while(reader.Read())
        {
            if(reader.Depth>8 || reader.Value.Length>512 || reader.AttributeCount>16)throw new InvalidDataException();
            if(reader.NodeType==XmlNodeType.Element)
            {
                if(reader.Depth==0)
                {
                    ns=reader.NamespaceURI;
                    if(reader.LocalName!="DeviceInfo" || ns is not ("" or "http://www.isapi.org/ver20/XMLSchema"))
                        throw new InvalidDataException();
                }
                if(field!=null || reader.NamespaceURI!=ns)throw new InvalidDataException();
                if(reader.Depth==1 && reader.LocalName is "model" or "serialNumber" or "firmwareVersion")
                {
                    if(reader.IsEmptyElement || fields.ContainsKey(reader.LocalName))throw new InvalidDataException();
                    field=reader.LocalName;
                }
            }
            else if(reader.NodeType==XmlNodeType.EndElement)field=null;
            else if(field!=null && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
            {
                if(reader.Value.Length>128 || string.IsNullOrWhiteSpace(reader.Value) ||
                    reader.Value.Any(char.IsControl) || !fields.TryAdd(field,reader.Value))throw new InvalidDataException();
            }
        }
        if(fields.Count!=3)throw new InvalidDataException();
        return new(fields["model"],fields["serialNumber"],fields["firmwareVersion"]);
    }

    internal static int Count(byte[] bytes)
    {
        if(bytes.Length>Limit)throw new InvalidDataException();
        using var doc=JsonDocument.Parse(bytes,new(){MaxDepth=4});
        var root=doc.RootElement;
        if(root.ValueKind!=JsonValueKind.Object || root.EnumerateObject().Count()!=1 ||
            !root.TryGetProperty("AcsEventTotalNum",out var body) || body.ValueKind!=JsonValueKind.Object ||
            body.EnumerateObject().Count()!=1 || !body.TryGetProperty("totalNum",out var n) ||
            n.ValueKind!=JsonValueKind.Number || !n.TryGetInt32(out var value) || value<0)throw new InvalidDataException();
        return value;
    }

    internal static SocketsHttpHandler RestrictedHandler(Uri origin,NetworkCredential credential,TimeSpan timeout)
    {
        var cache=new CredentialCache { { origin,"Digest",credential } };
        return new SocketsHttpHandler{
            Credentials=cache,AllowAutoRedirect=false,UseProxy=false,UseCookies=false,PreAuthenticate=false,
            ConnectTimeout=timeout,MaxConnectionsPerServer=1,MaxResponseHeadersLength=16,
            PooledConnectionLifetime=TimeSpan.FromMinutes(2),AutomaticDecompression=DecompressionMethods.None,
            SslOptions=new(){EnabledSslProtocols=SslProtocols.Tls12|SslProtocols.Tls13,
                CertificateRevocationCheckMode=System.Security.Cryptography.X509Certificates.X509RevocationMode.Online}
        };
    }
}
