using Gymvoryn.Application.Security;
using Gymvoryn.Infrastructure.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Http.Json;

namespace Gymvoryn.Tests.Backup;

public class BackupAuthorizationTests
{
    [Fact]
    public async Task AnonymousRequestsCannotReadQueueOrMonitor()
    {
        var builder=WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseTestServer();
        builder.Services.AddGymIdentity(false,null,null);
        await using var app=builder.Build();
        app.UseGymIdentity(false);
        await app.StartAsync();
        using var client=app.GetTestClient();
        client.BaseAddress=new Uri("https://localhost");
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/v1/gym/backup?branch="+Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.PostAsJsonAsync("/api/v1/gym/backup",new {action="create"})).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/v1/platform/tenants/"+Guid.NewGuid()+"/backup")).StatusCode);
        Assert.DoesNotContain("tenants.configure",AccessRules.Grants("SupportOperator"));
        Assert.DoesNotContain("restore.approve",AccessRules.Grants("Manager"));
        await app.StopAsync();
    }
}
