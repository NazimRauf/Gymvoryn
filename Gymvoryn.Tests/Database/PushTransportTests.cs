using Gymvoryn.Devices.Core;
using Gymvoryn.Devices.ZK.Push;
using Microsoft.AspNetCore.TestHost;
using System.Net;
using System.Security.Cryptography;

namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    private sealed class SlowInbox : IFixtureInbox
    {
        public int Count;
        public TaskCompletionSource Full = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<FixtureReceipt> Receive(FixturePush packet, ReadOnlyMemory<byte> credential, CancellationToken token)
        {
            if (Interlocked.Increment(ref Count) == 4) Full.TrySetResult();
            await Release.Task.WaitAsync(token);
            throw new IOException();
        }
    }

    [Fact]
    public async Task FixtureBackpressureAndStorageFailureNeverAcknowledge()
    {
        var slow = new SlowInbox();
        await using var app = await Emulator(slow);
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri("https://localhost");
        client.DefaultRequestHeaders.Authorization = new("Bearer",Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        async Task<HttpStatusCode> Request()
        {
            using var content = new ByteArrayContent(PushTests.Packet(Guid.NewGuid(),"hello",[]));
            content.Headers.ContentType = new("application/json");
            content.Headers.ContentLength = content.Headers.ContentLength;
            using var response = await client.PostAsync(SyntheticReceiver.Path,content);
            return response.StatusCode;
        }
        var requests = Enumerable.Range(0,4).Select(_ => Request()).ToArray();
        await slow.Full.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try { Assert.Equal(HttpStatusCode.TooManyRequests,await Request()); }
        finally { slow.Release.TrySetResult(); }
        Assert.All(await Task.WhenAll(requests),code => Assert.Equal(HttpStatusCode.ServiceUnavailable,code));
        foreach (var url in new[]{"/iclock/cdata","/iclock/getrequest","/iclock/devicecmd"})
            Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync(url)).StatusCode);
    }
}
