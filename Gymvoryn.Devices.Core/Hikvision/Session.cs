using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Xml;

namespace Gymvoryn.Devices.Core.Hikvision;

// Read-only contract harness. No registration path enables a physical session.
internal sealed class IsapiSession : IDisposable
{
    private readonly HttpClient http;
    private readonly Reservation target;
    private readonly SemaphoreSlim gate=new(1,1);
    private static readonly SemaphoreSlim slots=new(4,4);
    internal LinkState State {get;private set;}=LinkState.Disconnected;
    internal DateTimeOffset? LastContact {get;private set;}
    internal TimeSpan? Duration {get;private set;}
    internal int Retries {get;private set;}
    internal int? EventCount {get;private set;}
    internal bool CountSupported {get;}

    internal IsapiSession(Reservation target,DeviceScope scope,IPEndPoint endpoint,NetworkCredential credential,
        bool countSupported,HttpMessageHandler? fixture=null)
    {
        this.target=target;
        var origin=target.Validate(scope,endpoint);
        CountSupported=countSupported;
        http=new(fixture??Isapi.RestrictedHandler(origin,credential,TimeSpan.FromSeconds(target.ConnectSeconds)))
        {BaseAddress=origin,Timeout=Timeout.InfiniteTimeSpan,MaxResponseContentBufferSize=Isapi.Limit};
    }

    internal async Task<DeviceResult> Read(bool count,CancellationToken ct)
    {
        if(count && !CountSupported)return DeviceResult.Unsupported;
        if(!await gate.WaitAsync(0,ct))return DeviceResult.Failed;
        try
        {
            EventCount=null;
            Retries=0;
            for(;;)
            {
                await slots.WaitAsync(ct);
                var start=Stopwatch.GetTimestamp();
                var result=DeviceResult.Offline;
                try
                {
                    State=Retries==0?LinkState.Connecting:LinkState.Reconnecting;
                    using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
                    deadline.CancelAfter(TimeSpan.FromSeconds(target.RequestSeconds));
                    result=await Execute(false,deadline.Token);
                    if(result==DeviceResult.Ok && count)result=await Execute(true,deadline.Token);
                }
                catch(OperationCanceledException) when(!ct.IsCancellationRequested){result=DeviceResult.Timeout;}
                catch(HttpRequestException e) when(e.HttpRequestError==HttpRequestError.SecureConnectionError)
                {result=DeviceResult.Failed;}
                catch(Exception e) when(e is XmlException or JsonException or InvalidDataException or ArgumentException)
                {result=DeviceResult.Invalid;}
                catch(Exception e) when(e is HttpRequestException or IOException){result=DeviceResult.Offline;}
                finally {Duration=Stopwatch.GetElapsedTime(start);slots.Release();}
                State=result switch{
                    DeviceResult.Ok=>LinkState.Connected,DeviceResult.AuthenticationFailed=>LinkState.AuthenticationFailed,
                    DeviceResult.Unsupported=>LinkState.Unsupported,_=>LinkState.Faulted};
                if(result is not (DeviceResult.Offline or DeviceResult.Timeout) || Retries>=target.Retries)return result;
                await Task.Delay((200<<Retries++)+Random.Shared.Next(150),ct);
            }
        }
        catch(OperationCanceledException){State=LinkState.Disconnected;throw;}
        finally{gate.Release();}
    }

    private async Task<DeviceResult> Execute(bool count,CancellationToken token)
    {
        using var request=Isapi.Request(count);
        using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
        if(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)return DeviceResult.AuthenticationFailed;
        if(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed)return DeviceResult.Unsupported;
        if(response.StatusCode==HttpStatusCode.ServiceUnavailable)return DeviceResult.Offline;
        if(response.StatusCode!=HttpStatusCode.OK || response.Headers.Location!=null ||
            response.Content.Headers.ContentEncoding.Count!=0 || response.Content.Headers.ContentLength>Isapi.Limit)
            return DeviceResult.Invalid;
        var type=response.Content.Headers.ContentType?.MediaType;
        if(count ? type!="application/json" : type is not ("application/xml" or "text/xml"))return DeviceResult.Invalid;
        await using var stream=await response.Content.ReadAsStreamAsync(token);
        var bytes=new byte[Isapi.Limit+1];
        int length=0,read;
        while((read=await stream.ReadAsync(bytes.AsMemory(length),token))!=0)
        {
            length+=read;
            if(length>Isapi.Limit)return DeviceResult.Invalid;
        }
        if(count)EventCount=Isapi.Count(bytes[..length]);
        else if(Isapi.DeviceInfo(bytes[..length])!=new Identity(target.Model,target.Serial,target.Firmware))
            return DeviceResult.Invalid;
        LastContact=DateTimeOffset.UtcNow;
        return DeviceResult.Ok;
    }

    public void Dispose(){http.Dispose();State=LinkState.Disconnected;}
}
