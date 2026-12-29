using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Gymvoryn.Devices.Worker;

public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.Services.AddHostedService<Worker>();
        Gymvoryn.Sync.DeviceHost.Register(builder.Services, builder.Configuration, builder.Environment);

        using var host = builder.Build();

        await host.RunAsync();
    }
}