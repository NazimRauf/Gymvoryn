using Gymvoryn.Devices.ZK.Push;
using Gymvoryn.Devices.Core;
using Gymvoryn.Sync;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using System.Net;
using System.Net.Http.Json;
using System.Diagnostics;

namespace Gymvoryn.Tests.Database;

public sealed partial class PostgresTests
{
    private static async Task<WebApplication> Emulator(IFixtureInbox inbox)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        app.Use(async (ctx, next) =>
        {
            ctx.Connection.RemoteIpAddress = IPAddress.Loopback;
            await next();
        });
        app.MapSyntheticPush(inbox);
        await app.StartAsync();
        return app;
    }

    private static async Task ExercisePush(DeviceExchange exchange, Func<DeviceExchange> restart, Guid device,
        IDataProtectionProvider vault, byte[] secret, DateTimeOffset now)
    {
        await using var server = await Emulator(exchange.Fixtures(vault));
        using var client = server.GetTestClient();
        client.BaseAddress = new Uri("https://localhost");
        async Task<FixtureReceipt?> Send(string kind, object[]? records = null, Guid? command = null,
            HttpStatusCode expected = HttpStatusCode.OK, string serial = "FIX01", Guid? other = null,
            string path = SyntheticReceiver.Path, HttpClient? transport = null)
        {
            using var content = new ByteArrayContent(PushTests.Packet(other ?? device,kind,records ?? [],command,serial));
            content.Headers.ContentType = new("application/json");
            content.Headers.ContentLength = content.Headers.ContentLength;
            using var reply = await (transport ?? client).PostAsync(path,content);
            Assert.Equal(expected,reply.StatusCode);
            return reply.IsSuccessStatusCode ? await reply.Content.ReadFromJsonAsync<FixtureReceipt>() : null;
        }
        await Send("hello", expected: HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = new("Bearer",Convert.ToBase64String(secret));
        await Send("hello", expected: HttpStatusCode.NotFound, path:"/fixtures/gym-push/v2");
        await Send("hello", expected: HttpStatusCode.Forbidden, serial:"OTHER");
        await Send("hello", expected: HttpStatusCode.Forbidden, other:Guid.NewGuid());
        Assert.Equal("pending",(await Send("hello"))!.State);
        await Send("attendance",[PushTests.Row("1")],expected:HttpStatusCode.Forbidden);
        var pending = await exchange.ReviewFixture(device,default);
        await exchange.DecideFixture(device,pending!,true,default);
        await Assert.ThrowsAsync<InvalidDataException>(() => exchange.DecideFixture(device,pending!,false,default));
        await Send("attendance",[new { template="forbidden" }],expected:HttpStatusCode.BadRequest);
        var batch = Enumerable.Range(1,10).Select(i => PushTests.Row(i.ToString())).ToArray();
        var timer = Stopwatch.StartNew();
        await Send("attendance",batch);
        timer.Stop();
        await Send("attendance",[PushTests.Row("rollback"), new { id="1", user="different",
            time="2026-01-01T10:00:00", direction="in", method="card" }],expected:HttpStatusCode.Conflict);
        Assert.Equal(10,(await exchange.Pending(default)).Upload.Length);
        await server.StopAsync();
        var recovered = restart();
        await using var second = await Emulator(recovered.Fixtures(vault));
        using var retry = second.GetTestClient();
        retry.BaseAddress = client.BaseAddress;
        retry.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
        await Task.WhenAll(Enumerable.Range(0,2).Select(_ => Send("attendance",batch.Reverse().ToArray(),transport:retry)));
        await Send("attendance",[PushTests.Row("10"),PushTests.Row("11")],transport:retry);
        Assert.Equal(11,(await recovered.Pending(default)).Upload.Length);
        var probe = new Probe(device,Guid.NewGuid(),DeviceAction.Health,now,now.AddMinutes(1));
        await recovered.Schedule(probe,default);
        await Send("ack",command:probe.Id,expected:HttpStatusCode.Conflict,transport:retry);
        Assert.Equal(probe.Id,(await Send("poll",transport:retry))!.Command);
        await Send("ack",command:probe.Id,transport:retry);
        await Send("ack",command:probe.Id,transport:retry);
        Assert.Equal("empty",(await Send("poll",transport:retry))!.State);
        var contact = await recovered.ReviewFixture(device,default);
        Assert.NotNull(contact!.Ack);
        Assert.Equal("stale",contact.Health(now.AddHours(1),TimeSpan.FromMinutes(5)));
        Assert.Equal(1,await recovered.Position(device,default));
        var replacement = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        await recovered.Rotate(vault,device,replacement,default);
        await Send("hello",expected:HttpStatusCode.Forbidden,transport:retry);
        retry.DefaultRequestHeaders.Authorization = new("Bearer",Convert.ToBase64String(replacement));
        Assert.Equal("pending",(await Send("hello",transport:retry))!.State);
        await recovered.DecideFixture(device,(await recovered.ReviewFixture(device,default))!,false,default);
        await Send("hello",expected:HttpStatusCode.Forbidden,transport:retry);
        for (var i = 0; i < 60; i++)
        {
            using var bad = await retry.PostAsync(SyntheticReceiver.Path, new ByteArrayContent([]));
            Assert.True(bad.StatusCode is HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.TooManyRequests);
        }
        await Send("hello",expected:HttpStatusCode.TooManyRequests,transport:retry);
        Console.WriteLine($"Synthetic Push 10-row first batch {timer.ElapsedMilliseconds} ms");
    }
}
