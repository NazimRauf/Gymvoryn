using Gymvoryn.Devices.Core;
using Gymvoryn.Licensing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using static Gymvoryn.Sync.Protocol;

namespace Gymvoryn.Sync;

internal enum CommandState { Pending, Processing, Completed, Failed, Expired, Cancelled, Unsupported, UnknownOutcome }
internal sealed record Probe(Guid Device, Guid Id, DeviceAction Action, DateTimeOffset Created, DateTimeOffset Expires);
internal sealed record Outcome(CommandState State, DeviceResult Result, DateTimeOffset At, double DurationMs);
internal sealed record ProtectedVersion(long Generation, DateTimeOffset Changed, string Ciphertext,string? Actor=null)
{
    public override string ToString()=>"Protected local device credential";
}

internal sealed partial class DeviceExchange
{
    private async Task RequireDevice(Infrastructure.Persistence.GymContext db, Guid device, CancellationToken token)
    {
        var registry = (await Catalog(db, token)).Select(d => d.Event.Input).ToArray();
        if (!registry.Any(x => x.Kind == "register" && x.Operation == device && x.Installation == scope.Installation) ||
            registry.LastOrDefault(x => x.Kind == "edit" && x.Device == device)?.Enabled == false) throw new LicenseDenied();
    }

    private IDataProtector Protector(IDataProtectionProvider provider, Guid device) =>
        provider.CreateProtector("Gymvoryn.DeviceSecret.v1", Digest(scope), device.ToString("N"));

    internal Task Rotate(IDataProtectionProvider provider, Guid device, byte[] credential, CancellationToken ct) =>
        RotateCore(provider,device,credential,null,ct);

    internal Task ReplaceHikvision(IDataProtectionProvider provider, Guid device, byte[] credential,string actor,CancellationToken ct) =>
        !string.IsNullOrWhiteSpace(actor) ? RotateCore(provider,device,credential,actor,ct) : throw new LicenseDenied();

    private Task RotateCore(IDataProtectionProvider provider, Guid device, byte[] credential,string? actor,CancellationToken ct) =>
        Local(async (db, token) =>
        {
            await RequireDevice(db, device, token);
            if(actor!=null && (await Catalog(db,token)).Select(x=>x.Event.Input).Last(x=>
                x.Kind=="register" && x.Operation==device || x.Kind=="edit" && x.Device==device)
                .Configuration?.Vendor!="Hikvision") throw new LicenseDenied();
            if (credential.Length is < 1 or > 2048) throw new InvalidDataException();
            var version = new ProtectedVersion(scope.Generation, clock.GetUtcNow(),
                Convert.ToBase64String(Protector(provider, device).Protect(credential)),actor);
            await Append(db, scope, device, Guid.NewGuid(), "secret", Encode(version), token);
            return true;
        }, ct);

    internal Task<byte[]> ReadSecret(IDataProtectionProvider provider, Guid device, CancellationToken ct) =>
        Local(async (db, token) =>
        {
            await RequireDevice(db, device, token);
            var latest = await Rows(db, scope).Where(x => x.Device == device && x.Kind == "secret")
                .OrderByDescending(x => x.Revision).FirstAsync(token);
            return Protector(provider, device).Unprotect(Convert.FromBase64String(Decode<ProtectedVersion>(latest.Body).Ciphertext));
        }, ct);

    internal Task Schedule(Probe command, CancellationToken ct) => Local(async (db, token) =>
    {
        await RequireDevice(db, command.Device, token);
        if (command.Id == Guid.Empty || command.Created > clock.GetUtcNow() || command.Expires <= command.Created ||
            command.Expires > command.Created.AddHours(1) || command.Action is not (DeviceAction.Information or DeviceAction.Health))
            throw new LicenseDenied();
        await Append(db, scope, command.Device, command.Id, "command", Encode(command), token);
        return true;
    }, ct);

    internal Task<bool> CancelPending(Guid device, Guid command, CancellationToken ct) =>
        Local(async (db, token) =>
        {
            await RequireDevice(db, device, token);
            var history = await Rows(db, scope).Where(x => x.Device == device && x.Operation == command)
                .ToArrayAsync(token);
            var pending = history.SingleOrDefault(x => x.Kind == "command");
            if (pending == null || history.Any(x => x.Kind is "cancel" or "result")) return false;
            var probe = Decode<Probe>(pending.Body);
            if (probe.Device != device || probe.Id != command || probe.Expires <= clock.GetUtcNow()) return false;
            await Append(db, scope, device, command, "cancel",
                Encode(new { At = clock.GetUtcNow(), scope.Generation }), token);
            return true;
        }, ct);

    internal Task<Outcome?> Process(Guid device, DeviceSimulator port, CancellationToken ct) =>
        Local<Outcome?>(async (db, token) =>
        {
            await RequireDevice(db, device, token);
            var rows = Rows(db, scope);
            var next = await rows.Where(x => x.Kind == "command" && x.Device == device &&
                !rows.Any(y => y.Operation == x.Operation && (y.Kind == "result" || y.Kind == "cancel")))
                .OrderBy(x => x.Revision).FirstOrDefaultAsync(token);
            if (next == null) return null;
            var c = Decode<Probe>(next.Body);
            var started = Stopwatch.GetTimestamp();
            var result = DeviceResult.Unsupported;
            var state = CommandState.Unsupported;
            if (c.Expires <= clock.GetUtcNow()) state = CommandState.Expired;
            else if (c.Action is DeviceAction.Health or DeviceAction.Information && c.Device == device && c.Id == next.Operation)
            {
                result = (await port.ExecuteAsync(new(c.Action), token)).Result;
                state = result == DeviceResult.Ok ? CommandState.Completed : CommandState.Failed;
            }
            var outcome = new Outcome(state, result, clock.GetUtcNow(), Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            await Append(db, scope, device, next.Operation, "result", Encode(outcome), token);
            return outcome;
        }, ct);
}
