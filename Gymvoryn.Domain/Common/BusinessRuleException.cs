namespace Gymvoryn.Domain.Common;

public sealed class BusinessRuleException : Exception
{
    public string Code { get; }

    internal BusinessRuleException(string code) : base("The operation violates a business rule.")
    {
        Code = code;
    }
}
