using Gymvoryn.Devices.Core;
using Gymvoryn.Infrastructure.Persistence;
using Gymvoryn.Licensing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using static Gymvoryn.Sync.Protocol;

namespace Gymvoryn.Sync;

internal sealed record PushContact(Guid Registration, Guid SecretVersion, string Status, string Firmware,
    DateTimeOffset First, DateTimeOffset Last, DateTimeOffset? Batch = null, DateTimeOffset? Ack = null,
    Guid? Delivery = null, string Protocol = "gym-push/v1")
{
    internal string Health(DateTimeOffset now, TimeSpan threshold) =>
        Status != "approved" ? Status : now - Last > threshold ? "stale" : "recent";
}

internal sealed partial class DeviceExchange
{
    private async Task<PushContact?> Contact(GymContext db, Guid device, CancellationToken ct)
    {
        var body = await db.Database.SqlQuery<string>($"""
            SELECT body::text AS "Value" FROM public.simulation_log
            WHERE tenant={scope.Tenant} AND branch={scope.Branch} AND installation={scope.Installation}
            AND device={device} AND kind='health' AND body->>'protocol'='gym-push/v1'
            ORDER BY revision DESC LIMIT 1
            """).FirstOrDefaultAsync(ct);
        return body == null ? null : Decode<PushContact>(body);
    }

    internal Task<PushContact?> ReviewFixture(Guid device, CancellationToken ct) =>
        Local(async (db, token) =>
        {
            await RequireDevice(db, device, token);
            return await Contact(db, device, token);
        }, ct);

    internal Task DecideFixture(Guid device, PushContact expected, bool approve, CancellationToken ct) =>
        Local(async (db, token) =>
        {
            await RequireDevice(db, device, token);
            if (expected.Status != "pending" || expected != await Contact(db, device, token))
                throw new InvalidDataException();
            await Append(db, scope, device, Guid.NewGuid(), "health",
                Encode(expected with { Status = approve ? "approved" : "rejected" }), token);
            return true;
        }, ct);

    internal IFixtureInbox Fixtures(IDataProtectionProvider vault) => new Inbox(this, vault);

    private sealed class Inbox(DeviceExchange owner, IDataProtectionProvider vault) : IFixtureInbox
    {
        public async Task<FixtureReceipt> Receive(FixturePush packet, ReadOnlyMemory<byte> credential, CancellationToken token)
        {
            try
            {
                return await owner.Local((db, ct) => owner.Accept(db, packet, vault, credential, ct), token);
            }
            catch (LicenseDenied) { throw new UnauthorizedAccessException(); }
        }
    }

    private async Task<FixtureReceipt> Accept(GymContext db, FixturePush packet, IDataProtectionProvider vault,
        ReadOnlyMemory<byte> credential, CancellationToken ct)
    {
        var device = packet.Device;
        await RequireDevice(db, device, ct);
        var entries = (await Catalog(db, ct)).Select(x => x.Event.Input);
        var current = entries.Last(x => (x.Kind == "register" && x.Operation == device) ||
            (x.Kind == "edit" && x.Device == device));
        if (current.Configuration is not { Vendor: "ZKTeco", Protocol: "TA Push" } config ||
            config.Serial != packet.Serial || config.Firmware != packet.Firmware)
            throw new UnauthorizedAccessException();
        var rows = Rows(db, scope).Where(x => x.Device == device);
        var secret = await rows.Where(x => x.Kind == "secret").OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct)
            ?? throw new UnauthorizedAccessException();
        var version = Decode<ProtectedVersion>(secret.Body);
        if (version.Generation != scope.Generation) throw new UnauthorizedAccessException();
        var raw = Protector(vault, device).Unprotect(Convert.FromBase64String(version.Ciphertext));
        try
        {
            if (raw.Length != 32 || !CryptographicOperations.FixedTimeEquals(raw, credential.Span))
                throw new UnauthorizedAccessException();
        }
        finally { CryptographicOperations.ZeroMemory(raw); }

        var now = clock.GetUtcNow();
        var prior = await Contact(db, device, ct);
        if (prior?.Registration != current.Operation || prior.SecretVersion != secret.Operation)
            prior = new(current.Operation, secret.Operation, "pending", packet.Firmware, now, now);
        if (prior.Status == "rejected" || prior.Status != "approved" && packet.Kind != "hello")
            throw new UnauthorizedAccessException();

        var next = prior with { Last = now };
        FixtureReceipt receipt = new(prior.Status);
        switch (packet.Kind)
        {
            case "hello": break;
            case "attendance":
                if (packet.Records.Length is < 1 or > 100) throw new InvalidDataException();
                foreach (var scan in packet.Records) await Capture(db, device, scan, ct);
                next = next with { Batch = now };
                receipt = new("persisted");
                break;
            case "poll":
                var command = await rows.Where(x => x.Kind == "command" &&
                    !rows.Any(y => y.Operation == x.Operation && (y.Kind == "cancel" || y.Kind == "result")))
                    .OrderBy(x => x.Revision).FirstOrDefaultAsync(ct);
                receipt = new("empty");
                if (command == null) break;
                var probe = Decode<Probe>(command.Body);
                if (probe.Device != device || probe.Id != command.Operation ||
                    probe.Action is not (DeviceAction.Health or DeviceAction.Information)) throw new InvalidDataException();
                if (probe.Expires <= now)
                {
                    await Append(db, scope, device, probe.Id, "result",
                        Encode(new Outcome(CommandState.Expired, DeviceResult.Timeout, now, 0)), ct);
                    break;
                }
                next = next with { Delivery = probe.Id };
                receipt = new("delivered", probe.Id, probe.Action.ToString());
                break;
            case "ack":
                if (packet.Command is not Guid id || prior.Delivery != id) throw new InvalidDataException();
                var history = await rows.Where(x => x.Operation == id).ToArrayAsync(ct);
                var request = history.SingleOrDefault(x => x.Kind == "command") ?? throw new InvalidDataException();
                var outcome = history.SingleOrDefault(x => x.Kind == "result");
                if (history.Any(x => x.Kind == "cancel") ||
                    (outcome != null && Decode<Outcome>(outcome.Body).State != CommandState.Completed))
                    throw new InvalidDataException();
                if (outcome == null)
                {
                    if (Decode<Probe>(request.Body).Expires <= now) throw new InvalidDataException();
                    await Append(db, scope, device, id, "result",
                        Encode(new Outcome(CommandState.Completed, DeviceResult.Ok, now, 0)), ct);
                    next = next with { Ack = now };
                }
                receipt = new("acknowledged", id);
                break;
            default: throw new InvalidDataException();
        }
        await Append(db, scope, device, Guid.NewGuid(), "health", Encode(next), ct);
        return receipt;
    }
}
