using System.Net;
using System.Text;
using Gymvoryn.Devices.Core;
using Gymvoryn.Devices.Core.Hikvision;

namespace Gymvoryn.Tests;

public partial class HikvisionTests
{
    private static readonly DeviceScope Scope=new(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
    private static readonly Reservation Target=new(Scope,"192.168.10.11",8443,"fixture","ABC","1.0",1,1,0);
    private static readonly IPEndPoint Endpoint=new(IPAddress.Parse(Target.Address),Target.Port);
    private const string Info="""<DeviceInfo xmlns="http://www.isapi.org/ver20/XMLSchema"><model>fixture</model><serialNumber>ABC</serialNumber><firmwareVersion>1.0</firmwareVersion></DeviceInfo>""";
    private sealed class Mock(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> run):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) =>
            run(request,token);
    }
    private static IsapiSession Session(Mock handler,bool count=true,int retries=0) =>
        new(Target with {Retries=retries},Scope,Endpoint,new NetworkCredential(),count,handler);
    private static HttpResponseMessage Xml(string text=Info)=>new(HttpStatusCode.OK)
        {Content=new StringContent(text,Encoding.UTF8,"application/xml")};

    [Fact]
    public async Task DocumentedReadOnlyMessagesWithSyntheticValues()
    {
        using var session=Session(new(async (req,ct)=>{
            Assert.Equal("192.168.10.11",req.RequestUri!.Host);
            Assert.Equal("https",req.RequestUri.Scheme);
            if(req.Method==HttpMethod.Get)
            {
                Assert.Equal("/ISAPI/System/deviceInfo",req.RequestUri.AbsolutePath);
                return Xml();
            }
            Assert.Equal(HttpMethod.Post,req.Method);
            Assert.Equal("/ISAPI/AccessControl/AcsEventTotalNum?format=json",req.RequestUri.PathAndQuery);
            Assert.Equal("""{"AcsEventTotalNumCond":{"major":0,"minor":0,"picEnable":false}}""",
                await req.Content!.ReadAsStringAsync(ct));
            return new(HttpStatusCode.OK){Content=new StringContent("""{"AcsEventTotalNum":{"totalNum":12}}""",Encoding.UTF8,"application/json")};
        }));
        Assert.Equal(DeviceResult.Ok,await session.Read(true,default));
        Assert.Equal(12,session.EventCount);
        Assert.NotNull(session.LastContact);
    }

    [Fact]
    public void DefaultCertificateChecksAndDigestScope()
    {
        var uri=Target.Validate(Scope,Endpoint);
        using var handler=Isapi.RestrictedHandler(uri,new NetworkCredential(),TimeSpan.FromSeconds(2));
        Assert.Null(handler.SslOptions.RemoteCertificateValidationCallback);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
        Assert.Null(handler.Credentials!.GetCredential(uri,"Basic"));
        Assert.Null(handler.Credentials.GetCredential(new Uri("https://other.invalid"),"Digest"));
        Assert.NotNull(handler.Credentials.GetCredential(uri,"Digest"));
        Assert.DoesNotContain(Target.Serial,Target.ToString());
        Assert.Throws<InvalidDataException>(()=>Target.Validate(Scope with {Tenant=Guid.NewGuid()},Endpoint));
        Assert.Throws<InvalidDataException>(()=>Target.Validate(Scope with {Branch=Guid.NewGuid()},Endpoint));
        Assert.Throws<InvalidDataException>(()=>Target.Validate(Scope,new(Endpoint.Address,443)));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("8.8.8.8")]
    [InlineData("::1")]
    [InlineData("100.64.0.1")]
    public void RejectNonPrivateTargets(string address) =>
        Assert.Throws<InvalidDataException>(()=>(Target with {Address=address}).Validate(Scope,new(IPAddress.Parse(address),8443)));

    [Theory]
    [InlineData("<DeviceInfo>")]
    [InlineData("<!DOCTYPE x [<!ENTITY e SYSTEM 'file:///unavailable'>]><DeviceInfo>&e;</DeviceInfo>")]
    [InlineData("<DeviceInfo><model>a</model><model>b</model></DeviceInfo>")]
    [InlineData("<DeviceInfo xmlns='urn:wrong'/>")]
    [InlineData("<DeviceInfo><a><b><c><d><e><f><g><h><i/></h></g></f></e></d></c></b></a></DeviceInfo>")]
    public async Task RejectUntrustedXml(string xml)
    {
        using var s=Session(new((_,_)=>Task.FromResult(Xml(xml))));
        Assert.Equal(DeviceResult.Invalid,await s.Read(false,default));
        Assert.Null(s.LastContact);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("{\"AcsEventTotalNum\":{\"totalNum\":-1}}")]
    [InlineData("{\"AcsEventTotalNum\":{\"totalNum\":2,\"totalNum\":4}}")]
    public async Task RejectUntrustedJson(string json)
    {
        using var s=Session(new((req,_)=>Task.FromResult(req.Method==HttpMethod.Get?Xml():
            new(HttpStatusCode.OK){Content=new StringContent(json,Encoding.UTF8,"application/json")})));
        Assert.Equal(DeviceResult.Invalid,await s.Read(true,default));
    }

    [Theory]
    [InlineData(302,DeviceResult.Invalid)]
    [InlineData(401,DeviceResult.AuthenticationFailed)]
    [InlineData(404,DeviceResult.Unsupported)]
    public async Task NeverRetryRejection(int code,DeviceResult result)
    {
        int calls=0;
        using var s=Session(new((_,_)=>{
            calls++;
            var response=new HttpResponseMessage((HttpStatusCode)code);
            if(code==302)response.Headers.Location=new Uri("https://other.invalid");
            return Task.FromResult(response);
        }),retries:2);
        Assert.Equal(result,await s.Read(false,default));
        Assert.Equal(1,calls);
    }

    [Fact]
    public async Task RejectOversizeAndIdentityMismatch()
    {
        foreach(var xml in new[]{new string('x',65537),Info.Replace("ABC","other")})
        {
            using var s=Session(new((_,_)=>Task.FromResult(Xml(xml))),false);
            Assert.Equal(DeviceResult.Unsupported,await s.Read(true,default));
            Assert.Equal(DeviceResult.Invalid,await s.Read(false,default));
        }
    }

    [Fact]
    public async Task TimeoutDoesNotBlockReconnectingPeer()
    {
        using var slow=Session(new(async (_,ct)=>{await Task.Delay(5000,ct);return Xml();}));
        var pending=slow.Read(false,default);
        int calls=0;
        using var peer=Session(new((_,_)=>Task.FromResult(++calls==1?new(HttpStatusCode.ServiceUnavailable):Xml())),retries:1);
        Assert.Equal(DeviceResult.Ok,await peer.Read(false,default));
        Assert.Equal(1,peer.Retries);
        Assert.Equal(DeviceResult.Timeout,await pending);
        using var stop=new CancellationTokenSource(10);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>slow.Read(false,stop.Token));
        Assert.Equal(LinkState.Disconnected,slow.State);
    }
}
