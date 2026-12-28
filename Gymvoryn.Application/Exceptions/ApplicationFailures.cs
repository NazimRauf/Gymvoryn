using Gymvoryn.Shared;

namespace Gymvoryn.Application.Exceptions;

public abstract class ApplicationFailure : Exception
{
    public Error Error { get; }
    private protected ApplicationFailure(Error error) : base(error.Message) => Error = error;
}

public sealed class ResourceNotFoundException() : ApplicationFailure(Error.NotFound);
public sealed class ForbiddenException() : ApplicationFailure(Error.Forbidden);
public sealed class MissingTenantException() : ApplicationFailure(Error.TenantMissing);
public sealed class ConcurrencyConflictException() : ApplicationFailure(Error.Conflict);
public sealed class BusinessRuleViolationException() : ApplicationFailure(Error.BusinessRule);

public sealed class ValidationFailureException : ApplicationFailure
{
    public IReadOnlyList<ValidationError> Errors { get; }

    public ValidationFailureException(IEnumerable<ValidationError> errors) : base(Error.Validation)
    {
        ArgumentNullException.ThrowIfNull(errors);
        Errors = Array.AsReadOnly(errors.ToArray());
        if (Errors.Count == 0 || Errors.Any(e => e is null))
            throw new ArgumentException("Expected field errors.", nameof(errors));
    }
}
