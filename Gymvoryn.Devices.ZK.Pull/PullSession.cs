using Gymvoryn.Devices.Core;
using System.Diagnostics;
using System.Net;

namespace Gymvoryn.Devices.ZK.Pull;

public sealed class PullSession : IAsyncDisposable
{
    private static readonly SemaphoreSlim Slots = new(4, 4);
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly PullSettings settings;
    private readonly IDevicePort port;
    private readonly bool synthetic;
    private bool disposed;
    public DateTimeOffset? LastContact { get; private set; }
    public DateTimeOffset? LastRead { get; private set; }
    public TimeSpan? ConnectDuration { get; private set; }
    public TimeSpan? ResponseDuration { get; private set; }
    public TimeSpan? RetrievalDuration { get; private set; }

    public PullSession(PullSettings settings, Guid authorizedDevice, IPEndPoint endpoint,
        string branchZone, IDevicePort port, bool synthetic = false)
    {
        settings.Validate(authorizedDevice, endpoint, branchZone);
        this.settings = settings;
        this.port = port;
        this.synthetic = synthetic;
    }

    private async Task<DeviceReply> Call(DeviceRequest request, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        var start = Stopwatch.GetTimestamp();
        try
        {
            var reply = await port.ExecuteAsync(request, deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            if (reply.Simulated != synthetic) return new(DeviceResult.Invalid, synthetic);
            if (reply.Result == DeviceResult.Ok) LastContact = DateTimeOffset.UtcNow;
            return reply;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            return new(DeviceResult.Timeout, synthetic);
        }
        finally
        {
            ResponseDuration = Stopwatch.GetElapsedTime(start);
            if (request.Action == DeviceAction.Connect) ConnectDuration = ResponseDuration;
            if (request.Action == DeviceAction.History) RetrievalDuration = ResponseDuration;
        }
    }

    public async Task<DeviceResult> Poll(IPullJournal journal, CancellationToken ct)
    {
        if (!await gate.WaitAsync(0, ct)) return DeviceResult.Failed;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!port.Capabilities.Contains(DeviceAction.History)) return DeviceResult.Unsupported;
            for (var attempt = 0; ; attempt++)
            {
                await Slots.WaitAsync(ct);
                DeviceReply reply;
                try
                {
                    reply = await Call(new(port.State == LinkState.Connected ?
                        DeviceAction.Health : DeviceAction.Connect), ct);
                    if (reply.Result == DeviceResult.Ok)
                    {
                        var offset = await journal.Position(settings.Device, ct);
                        reply = await Call(new(DeviceAction.History, offset, 100), ct);
                        if (reply.Result == DeviceResult.Ok)
                        {
                            if (reply.Events is not { Count: <= 100 } page ||
                                page.Any(e => string.IsNullOrWhiteSpace(e.EventId))) return DeviceResult.Invalid;
                            if (page.Count > 0) await journal.Commit(settings.Device, offset, page, synthetic, ct);
                            LastRead = DateTimeOffset.UtcNow;
                            return DeviceResult.Ok;
                        }
                    }
                    if (reply.Result is not (DeviceResult.Timeout or DeviceResult.Offline) ||
                        attempt >= settings.Retries) return reply.Result;
                    await Call(new(DeviceAction.Disconnect), ct);
                }
                finally { Slots.Release(); }
                await Task.Delay((250 << attempt) + Random.Shared.Next(250), ct);
            }
        }
        finally { gate.Release(); }
    }

    public async Task Run(IPullJournal journal, CancellationToken ct)
    {
        while (await Poll(journal, ct) == DeviceResult.Ok)
            await Task.Delay(TimeSpan.FromSeconds(settings.IntervalSeconds), ct);
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try
        {
            if (disposed) return;
            disposed = true;
            try
            {
                if (port.State == LinkState.Connected) await Call(new(DeviceAction.Disconnect), default);
            }
            finally
            {
                if (port is IAsyncDisposable resource) await resource.DisposeAsync();
                else if (port is IDisposable disposable) disposable.Dispose();
            }
        }
        finally { gate.Release(); }
    }
}
