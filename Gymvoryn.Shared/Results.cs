namespace Gymvoryn.Shared;

public sealed class Error
{
    public string Code { get; }
    public string Message { get; }

    private Error(string code, string message) => (Code, Message) = (code, message);

    public static Error Validation { get; } = new("validation.failed", "Check the supplied fields.");
    public static Error NotFound { get; } = new("resource.not_found", "Resource not found.");
    public static Error Forbidden { get; } = new("access.forbidden", "Access denied.");
    public static Error TenantMissing { get; } = new("tenant.required", "Tenant context required.");
    public static Error Conflict { get; } = new("concurrency.conflict", "The resource has changed.");
    public static Error BusinessRule { get; } = new("business.rule", "Operation not permitted in the current state.");
    public static Error Unexpected { get; } = new("system.unexpected", "Unable to complete the request.");
}

public sealed class Result
{
    public Error? Error { get; }
    public bool IsSuccess => Error is null;
    private Result(Error? error) => Error = error;
    public static Result Success() => new(null);
    public static Result Failure(Error error) => new(error ?? throw new ArgumentNullException(nameof(error)));
}

public sealed class Result<T> where T : notnull
{
    private readonly T? _value;
    public Error? Error { get; }
    public bool IsSuccess => Error is null;
    public T Value => IsSuccess ? _value! : throw new InvalidOperationException("No success value.");

    private Result(T? value, Error? error) => (_value, Error) = (value, error);

    public static Result<T> Success(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(value, null);
    }

    public static Result<T> Failure(Error error) =>
        new(default, error ?? throw new ArgumentNullException(nameof(error)));
}
