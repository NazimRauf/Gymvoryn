using System.Security.Cryptography;
using System.Text.Json;
using Gymvoryn.Application.Security;

namespace Gymvoryn.Licensing;

public sealed record StaffGrant(string Purpose, Guid LeaseId, LicenseScope Scope, Guid User, Guid Stamp, string Role,
 string[] Permissions, DateTimeOffset Issued, DateTimeOffset Until);
public sealed record SignedStaffGrant(string Payload, string Signature)
{
    public static SignedStaffGrant Create(Lease license, Guid user, Guid stamp, string role, DateTimeOffset now, int minutes, ECDsa signer)
    {
        if (minutes is < 1 or > 480 || !license.Allows("members", now) || role is not ("Manager" or "Receptionist") ||
        CommercialSignature.Thumbprint(CommercialSignature.Public(signer)) != license.KeyId || user == Guid.Empty || stamp == Guid.Empty) throw new LicenseDenied();
        var end = now.AddMinutes(minutes);
        var grant = new StaffGrant("Gymvoryn.Staff.v1", license.Id, license.Scope, user, stamp, role, AccessRules.Grants(role), now,
        end < license.GraceUntil ? end : license.GraceUntil);
        var data = JsonSerializer.SerializeToUtf8Bytes(grant);
        return new(Convert.ToBase64String(data), Convert.ToBase64String(signer.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
    }
    public StaffGrant Verify(Lease license, IReadOnlyDictionary<string, string> pins, DateTimeOffset now)
    {
        try
        {
            if (!license.Allows("members", now) || !pins.TryGetValue(license.KeyId, out var pub) ||
            CommercialSignature.Thumbprint(pub) != license.KeyId || Payload.Length > 8192 || Signature.Length > 128) throw new LicenseDenied();
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(pub), out _);
            var data = Convert.FromBase64String(Payload);
            if (CommercialSignature.Public(key) != pub || !key.VerifyData(data, Convert.FromBase64String(Signature), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) throw new LicenseDenied();
            var g = JsonSerializer.Deserialize<StaffGrant>(data) ?? throw new LicenseDenied();
            if (g.Purpose != "Gymvoryn.Staff.v1" || g.LeaseId != license.Id || g.Scope != license.Scope || g.User == Guid.Empty || g.Stamp == Guid.Empty ||
            g.Role is not ("Manager" or "Receptionist") || !g.Permissions.SequenceEqual(AccessRules.Grants(g.Role)) ||
            g.Issued < license.Issued || g.Issued > now || now >= g.Until || g.Until > license.GraceUntil || g.Until - g.Issued > TimeSpan.FromHours(8)) throw new LicenseDenied();
            return g;
        }
        catch (Exception e) when (e is FormatException or ArgumentException or CryptographicException or JsonException) { throw new LicenseDenied(); }
    }
}
