using System.Net.Mail;
using System.Text.Json.Serialization;
using Gymvoryn.Domain.Common;

namespace Gymvoryn.Domain.Members;

public enum MemberStatus { Pending = 1, Active, Inactive, Suspended, Archived }
public sealed record MemberContact(string Phone, string? Email, string? EmergencyName, string? EmergencyPhone);
public sealed record MemberAddress(string? Street, string? City, string? Country);
public sealed record GuardianConsent(string Name, string Phone, DateOnly Signed, string Reference);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MemberProfile(string Name, MemberContact Contact, MemberAddress? Address = null,
 string? Preferred = null, DateOnly? Birth = null, string? Gender = null, string? Occupation = null, string? Referral = null,
 string? Notes = null, GuardianConsent? Guardian = null, bool AdultConfirmed = false)
{
    internal static void Field(string? value, int max, bool required = false)
    {
        if (value == null && !required) return;
        if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Length > max || value.Any(char.IsControl))
            throw new BusinessRuleException("member.invalid");
    }
    public static string Digits(string phone) => new(phone.Where(char.IsAsciiDigit).ToArray());
    private static void Phone(string phone)
    {
        Field(phone, 30, true);
        if (Digits(phone).Length is < 7 or > 15 || phone.Any(c => !char.IsAsciiDigit(c) && !" +()-".Contains(c))) throw new BusinessRuleException("member.phone");
    }
    public void Validate(DateOnly registered, DateOnly today)
    {
        Field(Name, 120, true); Field(Preferred, 60); Field(Gender, 40); Field(Occupation, 80); Field(Referral, 100); Field(Notes, 600);
        Field(Address?.Street, 200); Field(Address?.City, 80); Field(Address?.Country, 80);
        if (Contact == null || registered > today || registered.Year < 1900 || Birth > registered || Birth < registered.AddYears(-125))
            throw new BusinessRuleException("member.date");
        Phone(Contact.Phone); Field(Contact.Email, 200);
        if (Contact.Email is { } email && (!MailAddress.TryCreate(email, out var mail) || mail.Address != email)) throw new BusinessRuleException("member.email");
        Field(Contact.EmergencyName, 100, Contact.EmergencyPhone != null);
        if (Contact.EmergencyName != null) Phone(Contact.EmergencyPhone!);
        if (Birth == null && !AdultConfirmed) throw new BusinessRuleException("member.confirm_age");
        if (Birth > registered.AddYears(-18) && Guardian == null) throw new BusinessRuleException("member.guardian_required");
        if (Guardian != null)
        {
            Field(Guardian.Name, 120, true); Phone(Guardian.Phone); Field(Guardian.Reference, 100, true);
            if (Birth == null || Guardian.Signed > registered || Guardian.Signed < Birth) throw new BusinessRuleException("member.consent_date");
        }
    }
}
public sealed record MemberStatusHistory(Guid Tenant, Guid Member, Guid Actor, DateTimeOffset At, MemberStatus? Previous, MemberStatus Current, string Reason);
public sealed record MemberDocument(Guid Tenant, Guid Member, Guid Id, string Classification, string Digest, int Size);
public sealed record MemberPhoto(Guid Tenant, Guid Member, Guid Id, string Digest, int Size);
public sealed record Member(Guid Tenant, Guid Id, Guid Branch, DateOnly Registered, MemberStatus Status, long Version, MemberProfile Profile)
{
    public string Number => "M-" + Id.ToString("N").ToUpperInvariant();
    public void Validate(DateOnly today)
    {
        if (Tenant == Guid.Empty || Id == Guid.Empty || Branch == Guid.Empty || Version < 1 || !Enum.IsDefined(Status) || Profile == null)
            throw new BusinessRuleException("member.invalid");
        Profile.Validate(Registered, today);
    }
    public Member Change(MemberStatus next, string reason)
    {
        MemberProfile.Field(reason, 180, true);
        if (!Enum.IsDefined(next) || Status == MemberStatus.Archived || next == Status || next == MemberStatus.Pending ||
        Status == MemberStatus.Suspended && next == MemberStatus.Inactive) throw new BusinessRuleException("member.transition");
        return this with { Status = next, Version = Version + 1 };
    }
}
