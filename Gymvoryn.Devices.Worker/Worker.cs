using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Gymvoryn.Devices.Worker;

public class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;

    public Worker(ILogger<Worker> logger)
    {
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation(
                "Gymvoryn Device Service running at: {Time}",
                DateTimeOffset.Now);

            await Task.Delay(5000, stoppingToken);
        }
    }
}