using Gymvoryn.Application.Exceptions;
using Gymvoryn.Shared;

namespace Gymvoryn.Application.Validators;

public interface IValidator<in T>
{
    IEnumerable<ValidationError> Validate(T input);
}

public static class Validation
{
    public static void ValidateAndThrow<T>(this IValidator<T> validator, T input)
    {
        ArgumentNullException.ThrowIfNull(validator);
        var errors = validator.Validate(input).ToArray();
        if (errors.Length != 0)
            throw new ValidationFailureException(errors);
    }
}
