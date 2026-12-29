using Gymvoryn.Devices.Core;
using System.Diagnostics;

namespace Gymvoryn.Devices.Worker;

public class Worker(ILogger<Worker> logger, IHostEnvironment environment, IConfiguration config) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!environment.IsDevelopment() || !config.GetValue<bool>("Devices:Simulator")) return;
        var count = Math.Clamp(config.GetValue("Devices:Count", 1), 1, 32);
        using var slots = new SemaphoreSlim(Math.Clamp(config.GetValue("Devices:Concurrency", 4), 1, 8));
        var interval = Math.Clamp(config.GetValue("Devices:IntervalSeconds", 30), 2, 300);
        await Task.WhenAll(Enumerable.Range(1, count).Select(async id =>
        {
            var profiles = Enum.GetValues<SyntheticProfile>();
            var port = new SimulatorFactory().Create(profiles[(id - 1) % profiles.Length]);
            var failures = 0;
            while (!stoppingToken.IsCancellationRequested)
            {
                await slots.WaitAsync(stoppingToken);
                try
                {
                    var start = Stopwatch.GetTimestamp();
                    var result = await port.ExecuteAsync(new(port.State == LinkState.Connected ?
                        DeviceAction.Health : DeviceAction.Connect), stoppingToken);
                    failures = result.Result == DeviceResult.Ok ? 0 : Math.Min(failures + 1, 8);
                    logger.LogInformation("Simulator {Device} {State} request {DurationMs} ms consecutive failures {Failures}",
                        id, port.State, Stopwatch.GetElapsedTime(start).TotalMilliseconds, failures);
                }
                finally { slots.Release(); }
                var seconds = failures == 0 ? interval : Math.Min(300, (1 << failures) + Random.Shared.NextDouble());
                await Task.Delay(TimeSpan.FromSeconds(seconds), stoppingToken);
            }
        }));
    }
}
