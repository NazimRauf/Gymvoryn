using Gymvoryn.Devices.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using System.Globalization;
using System.Text.Json;
using System.Text;
using System.Security.Cryptography;
using System.Threading.RateLimiting;

namespace Gymvoryn.Devices.ZK.Push;

// Gymvoryn fixture protocol only. No vendor route or response syntax.
public static class SyntheticReceiver
{
    public const string Path = "/fixtures/gym-push/v1";
    public const int Maximum = 65536;
    public static void MapSyntheticPush(this WebApplication app, IFixtureInbox inbox)
    {
        if (!app.Environment.IsDevelopment()) throw new InvalidOperationException();
        var limiter = new FixedWindowRateLimiter(new()
        {
            PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        });
        var slots = new SemaphoreSlim(4);
        app.Lifetime.ApplicationStopped.Register(limiter.Dispose);
        app.MapPost(Path, async (HttpContext context) =>
        {
            var request = context.Request;
            if (!request.IsHttps || context.Connection.RemoteIpAddress is not { } ip ||
                !System.Net.IPAddress.IsLoopback(ip) || request.QueryString.HasValue) return Results.StatusCode(403);
            using var permit = limiter.AttemptAcquire();
            if (!permit.IsAcquired || !slots.Wait(0)) return Results.StatusCode(429);
            var secret = new byte[32];
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                if (request.ContentLength is not (> 0 and <= Maximum)) return Results.StatusCode(413);
                if (request.ContentType is not ("application/json" or "application/json; charset=utf-8") ||
                    request.Headers.ContainsKey("Content-Encoding")) return Results.StatusCode(415);
                var auth = request.Headers.Authorization.ToString();
                if (!auth.StartsWith("Bearer ", StringComparison.Ordinal) || auth.Length != 51 ||
                    !Convert.TryFromBase64Chars(auth.AsSpan(7), secret, out var n) || n != 32)
                    return Results.StatusCode(401);
                var bytes = new byte[(int)request.ContentLength.Value];
                await request.Body.ReadExactlyAsync(bytes, deadline.Token);
                var packet = Parse(bytes);
                var receipt = await inbox.Receive(packet, secret, deadline.Token);
                return Results.Json(receipt);
            }
            catch (Exception ex) when (ex is JsonException or FormatException or EndOfStreamException or DecoderFallbackException)
            { return Results.BadRequest(); }
            catch (UnauthorizedAccessException) { return Results.StatusCode(403); }
            catch (InvalidDataException) { return Results.Conflict(); }
            catch (Exception) { return Results.StatusCode(503); }
            finally { CryptographicOperations.ZeroMemory(secret); slots.Release(); }
        });
    }

    public static FixturePush Parse(byte[] bytes)
    {
        if (bytes.Length > Maximum) throw new FormatException();
        _ = new UTF8Encoding(false, true).GetCharCount(bytes);
        using var doc = JsonDocument.Parse(bytes, new() { MaxDepth = 5 });
        var root = doc.RootElement;
        Fields(root, "device", "serial", "firmware", "kind", "records", "command");
        var id = Guid.ParseExact(Field(root,"device",36), "D");
        var kind = Field(root,"kind",16);
        var records = root.GetProperty("records");
        var command = root.GetProperty("command");
        if (id == Guid.Empty || kind is not ("hello" or "attendance" or "poll" or "ack") ||
            records.ValueKind != JsonValueKind.Array || records.GetArrayLength() > 100 ||
            (kind == "attendance") != (records.GetArrayLength() > 0) ||
            (kind != "ack" && command.ValueKind != JsonValueKind.Null)) throw new FormatException();
        Guid? ack = kind == "ack" ? Guid.ParseExact(Field(root,"command",36), "D") : null;
        if (ack == Guid.Empty) throw new FormatException();
        var scans = new List<Scan>();
        foreach (var row in records.EnumerateArray())
        {
            Fields(row, "id", "user", "time", "direction", "method");
            var time = DateTime.ParseExact(Field(row,"time",19), "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
            if (time.Year is < 2000 or > 2100) throw new FormatException();
            scans.Add(new("push-" + Field(row,"id",64), Field(row,"user",32), time,
                Field(row,"direction",3) switch { "in" => Direction.In, "out" => Direction.Out, _ => throw new FormatException() },
                Method: Field(row,"method",16) switch
                {
                    "card" => Verification.Card, "pin" => Verification.Pin, "face" => Verification.Face,
                    "finger" => Verification.Fingerprint, "unknown" => Verification.Unknown, _ => throw new FormatException()
                }));
        }
        return new(id, Field(root,"serial",48), Field(root,"firmware",48), kind, scans.ToArray(), ack);
    }

    private static void Fields(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new FormatException();
        var allowed = names.ToHashSet(StringComparer.Ordinal);
        foreach (var field in element.EnumerateObject())
            if (!allowed.Remove(field.Name)) throw new FormatException();
        if (allowed.Count != 0) throw new FormatException();
    }

    private static string Field(JsonElement element, string key, int max)
    {
        var value = element.GetProperty(key);
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } s ||
            s.Length > max || s.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or ':')))
            throw new FormatException();
        return s;
    }
}
