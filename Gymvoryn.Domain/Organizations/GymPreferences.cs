using Gymvoryn.Domain.Common;

namespace Gymvoryn.Domain.Organizations;

public sealed class GymPreferences
{
    public string Logo { get; }
    public string ContactPerson { get; }
    public string Phone { get; }
    public string Address { get; }
    public string City { get; }
    public string Country { get; }
    public string? LegalName { get; }
    public string Language { get; }
    public string DateFormat { get; }
    public string? ReceiptFooter { get; }

    public GymPreferences(string contactPerson, string phone, string address, string city,
        string country = "Pakistan", string? legalName = null, string language = "en",
        string dateFormat = "dd/MM/yyyy", string? receiptFooter = null, string logo = "monogram")
    {
        Logo = logo is "monogram" or "mountain" or "strength" ? logo :
            throw new BusinessRuleException("brand.invalid_logo");
        ContactPerson = GymDetails.Required(contactPerson, 100);
        Phone = ValidatePhone(phone);
        Address = GymDetails.Required(address, 300);
        City = GymDetails.Required(city, 100);
        Country = GymDetails.Required(country, 100);
        LegalName = legalName is null ? null : GymDetails.Required(legalName, 150);
        ReceiptFooter = receiptFooter is null ? null : GymDetails.Required(receiptFooter, 200);
        Language = language is "en" or "ur" ? language : throw new BusinessRuleException("region.invalid_language");
        DateFormat = dateFormat is "dd/MM/yyyy" or "MM/dd/yyyy" or "yyyy-MM-dd"
            ? dateFormat : throw new BusinessRuleException("region.invalid_date_format");
    }

    public static string ValidatePhone(string value)
    {
        var phone = GymDetails.Required(value, 32);
        if (phone.Count(char.IsAsciiDigit) is < 7 or > 15 ||
            phone.TrimStart('+').Any(c => !char.IsAsciiDigit(c) && c is not (' ' or '-' or '(' or ')')) ||
            phone.StartsWith("++", StringComparison.Ordinal))
            throw new BusinessRuleException("contact.invalid_phone");
        return phone;
    }
}
