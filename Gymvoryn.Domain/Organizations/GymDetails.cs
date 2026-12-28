using System.Net.Mail;
using Gymvoryn.Domain.Common;

namespace Gymvoryn.Domain.Organizations;

public sealed class GymDetails
{
    private GymDetails() => (Name, ContactEmail, Currency, TimeZoneId) = (null!, null!, null!, null!);

    public string Name { get; }
    public string ContactEmail { get; }
    public string Currency { get; }
    public string TimeZoneId { get; }

    public GymDetails(string name, string contactEmail, string currency = "PKR",
        string timeZoneId = "Asia/Karachi")
    {
        Name = Required(name, 150);
        ContactEmail = Required(contactEmail, 254);
        if (!MailAddress.TryCreate(ContactEmail, out var address) || address.Address != ContactEmail)
            throw new BusinessRuleException("contact.invalid_email");

        Currency = Required(currency, 3).ToUpperInvariant();
        if (Currency.Length != 3 || !Currency.All(char.IsAsciiLetter))
            throw new BusinessRuleException("region.invalid_currency");

        TimeZoneId = Required(timeZoneId, 128);
        if (TimeZoneId != "UTC" && (!TimeZoneInfo.TryConvertIanaIdToWindowsId(TimeZoneId, out _) ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(TimeZoneId, out _)))
            throw new BusinessRuleException("region.invalid_time_zone");
    }

    internal static string Required(string value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(char.IsControl))
            throw new BusinessRuleException("input.invalid_text");
        return value.Trim();
    }
}
