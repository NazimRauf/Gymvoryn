using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gymvoryn.Application.Interfaces;
using Gymvoryn.Application.Security;
using Gymvoryn.Domain.Organizations;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gymvoryn.Sync;

internal sealed record Binding(Guid Tenant, Guid Installation, Guid Branch, long Generation) : ITenantContext
{
    Guid? ITenantContext.TenantId => Tenant;
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record Operation(Guid Id, Guid Origin, Guid Entity, string Kind, string Action, int Schema, long Base,
    long Version, DateTimeOffset At, Guid? Dependency, string Name, string Address);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record Transfer(string Action, string? Cursor = null, Operation? Operation = null,
    int Pending = 0, int Failed = 0, int Conflicts = 0, string? Error = null, Guid? CommandId = null, Review? Review = null, DeviceBatch? Devices = null);
internal sealed record Review(Guid Operation, Guid Last, long Version, Site Local, Site Cloud);
internal sealed record Change(long Revision, Guid Operation, Guid? Branch, long Version, string Payload, DateTimeOffset At);
internal sealed record Profile(string Name, string Email, string Currency, string Zone, int Status, GymPreferences? Preferences);
internal sealed record Site(string Name, string Address, int Status = 1);
internal sealed record Reply(Binding Scope, string Result, long Version = 0, string? Cursor = null, long Revision = 0,
    Change[]? Changes = null, bool More = false, string? Command = null, Guid? Target = null, Guid? CommandId = null, string? Prior = null, DevicePage? Devices = null);
internal sealed record Position(Binding Scope, long Revision, DateTimeOffset Expires);

internal static class Protocol
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 10 };
    internal static string Encode<T>(T item) => JsonSerializer.Serialize(item, Json);
    internal static T Decode<T>(string json) => JsonSerializer.Deserialize<T>(json, Json) ?? throw new InvalidDataException();
    internal static string Digest<T>(T item) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(item, Json)));
    internal static bool Text(string? value, int size) => !string.IsNullOrWhiteSpace(value) && value.Length <= size &&
        value == value.Trim() && !value.Any(char.IsControl);
    internal static bool Valid(Operation op, Binding scope) => op.Id != Guid.Empty && op.Origin == scope.Installation &&
        op.Entity == scope.Branch && op.Kind == "branch" && op.Action == "update" && op.Schema == 1 &&
        op.Base > 0 && op.Version > 0 && op.At.Offset == TimeSpan.Zero && op.At != default &&
        op.Dependency != op.Id && op.Dependency != Guid.Empty && Text(op.Name, 150) && Text(op.Address, 300);

    internal static GymContext Open(string connection, Binding scope, bool local)
    {
        var guard = new TenantGuard(scope);
        if (local)
        {
            var options = new DbContextOptionsBuilder<LocalDbContext>();
            StoreOptions.Configure(options, connection, true);
            return new LocalDbContext(options.Options, guard);
        }
        var cloud = new DbContextOptionsBuilder<CloudDbContext>();
        StoreOptions.Configure(cloud, connection, false);
        return new CloudDbContext(cloud.Options, guard);
    }

    internal static async Task<T> Run<T>(string connection, Binding scope, bool local,
        Func<GymContext, CancellationToken, Task<T>> action, CancellationToken ct)
    {
        await using var db = Open(connection, scope, local);
        T result = default!;
        await db.ExecuteAsync(async token => result = await action(db, token), ct);
        return result;
    }
}
