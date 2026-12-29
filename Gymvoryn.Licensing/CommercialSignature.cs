using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Buffers.Text;

namespace Gymvoryn.Licensing;

public sealed record LicenseScope(Guid Tenant, Guid Installation, Guid Branch, long Generation, string Fingerprint);
public sealed record Quotas(int Branches, int Installations, int Staff, int Devices, int Members)
{
    public bool Allows(string kind, int used) => used >= 0 && used < (kind switch
    {
        "branches" => Branches,
        "installations" => Installations,
        "staff" => Staff,
        "devices" => Devices,
        "members" => Members,
        _ => 0
    });
}
public sealed record LeasePolicy(int Hours, int RefreshMinutes, int GraceHours, bool AllowTrials, bool ReadExpired,
 int InstallationLimit, string[] Features)
{
    public bool Valid() => Hours is >= 1 and <= 168 && RefreshMinutes >= 5 && RefreshMinutes < Hours * 60 &&
    GraceHours is >= 0 and <= 24 && InstallationLimit > 0 && ValidFeatures(Features);
    internal static bool ValidFeatures(string[] features) => features is { Length: <= 50 } && features.All(f => !string.IsNullOrWhiteSpace(f) &&
    f.Length <= 60 && f == f.Trim() && !f.Any(char.IsControl)) && features.Distinct().Count() == features.Length;
}
public sealed record Lease(Guid Id, int Format, string Issuer, string Audience, string KeyId, LicenseScope Scope,
 long Serial, Guid Subscription, int Revision, string Plan, int PlanVersion, DateTimeOffset Start, DateTimeOffset End,
 DateTimeOffset Issued, DateTimeOffset Refresh, DateTimeOffset Expires, DateTimeOffset GraceUntil,
 Quotas Limits, string[] Features, bool ReadExpired)
{
    public bool Allows(string feature, DateTimeOffset now) => now >= Issued && now < GraceUntil && Features.Contains(feature);
    public bool CanRead(DateTimeOffset now) => now >= Issued && (now < GraceUntil || ReadExpired);
}
public sealed class LicenseDenied : Exception;
public static class CommercialSignature
{
    public const string Issuer = "Gymvoryn.Cloud", Audience = "Gymvoryn.Local";
    private sealed record Header(string Alg, string Typ, string Kid);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        MaxDepth = 8
    };
    private static string Encode<T>(T value) => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(value, Json));
    public static string Thumbprint(string spki) => Convert.ToHexString(SHA256.HashData(Convert.FromBase64String(spki)));
    public static string Public(ECDsa key)
    {
        if (key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value) throw new LicenseDenied();
        return Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    }
    private static void Validate(Lease x, LicenseScope scope, DateTimeOffset now, long floor, DateTimeOffset trusted)
    {
        if (x.Scope != scope || scope.Installation == Guid.Empty || scope.Tenant == Guid.Empty || scope.Branch == Guid.Empty ||
        scope.Generation < 1 || scope.Fingerprint is not { Length: 64 } || !scope.Fingerprint.All(Uri.IsHexDigit) ||
        x.Id == Guid.Empty || x.Subscription == Guid.Empty || x.Format != 1 || x.Serial < 1 || x.Serial < floor ||
        x.Revision < 1 || x.PlanVersion < 1 || string.IsNullOrWhiteSpace(x.Plan) || x.Plan.Length > 32 ||
        x.Issuer != Issuer || x.Audience != Audience || x.KeyId == scope.Fingerprint ||
        x.Limits is not { Branches: > 0, Installations: > 0, Staff: >= 0, Devices: >= 0, Members: >= 0 } ||
        !LeasePolicy.ValidFeatures(x.Features) || now < trusted || now < x.Issued || x.Start > x.Issued || x.Issued >= x.Refresh ||
        x.Refresh >= x.Expires || x.Expires > x.End || x.GraceUntil < x.Expires || x.GraceUntil > x.End ||
        x.GraceUntil - x.Expires > TimeSpan.FromHours(24) || x.Expires - x.Issued > TimeSpan.FromDays(7) ||
        new[] { x.Start, x.End, x.Issued, x.Refresh, x.Expires, x.GraceUntil }.Any(t => t.Offset != TimeSpan.Zero))
            throw new LicenseDenied();
    }
    public static string Sign(Lease license, ECDsa key)
    {
        var kid = Thumbprint(Public(key));
        if (kid != license.KeyId) throw new LicenseDenied();
        Validate(license, license.Scope, license.Issued, 1, license.Issued);
        var input = Encode(new Header("ES256", "gymvoryn-lease+jws", kid)) + "." + Encode(license);
        return input + "." + Base64Url.EncodeToString(key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }
    public static Lease Verify(string token, IReadOnlyDictionary<string, string> pins, LicenseScope scope,
    DateTimeOffset now, long floor, DateTimeOffset trusted, bool inspectExpired = false)
    {
        try
        {
            if (token is not { Length: > 0 and <= 65536 }) throw new LicenseDenied();
            var parts = token.Split('.');
            if (parts.Length != 3) throw new LicenseDenied();
            var header = JsonSerializer.Deserialize<Header>(Base64Url.DecodeFromChars(parts[0]), Json);
            if (header is not { Alg: "ES256", Typ: "gymvoryn-lease+jws", Kid: { Length: 64 } } || !pins.TryGetValue(header.Kid, out var pub) ||
            Thumbprint(pub) != header.Kid) throw new LicenseDenied();
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(pub), out _);
            var signature = Base64Url.DecodeFromChars(parts[2]);
            if (Public(key) != pub || Base64Url.EncodeToString(signature) != parts[2] ||
            !key.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) throw new LicenseDenied();
            var lease = JsonSerializer.Deserialize<Lease>(Base64Url.DecodeFromChars(parts[1]), Json) ?? throw new LicenseDenied();
            Validate(lease, scope, now, floor, trusted);
            if (lease.KeyId != header.Kid || !inspectExpired && now >= lease.GraceUntil) throw new LicenseDenied();
            return lease;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException or ArgumentException) { throw new LicenseDenied(); }
    }
}
