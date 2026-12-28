using System.Text.Json.Serialization;

namespace Gymvoryn.Shared;

// Use schema field names only. Never include rejected values.
public sealed class ValidationError
{
    public string Field { get; }
    public string Code => Error.Validation.Code;

    public ValidationError(string field)
    {
        if (string.IsNullOrWhiteSpace(field) || field.Length > 100 ||
            field.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '[' or ']')))
            throw new ArgumentException("Invalid field name.", nameof(field));
        Field = field;
    }
}

public sealed class ApiProblem
{
    [JsonPropertyName("type")] public string Type => "about:blank";
    [JsonPropertyName("status")] public int Status { get; }
    [JsonPropertyName("title")] public string Title { get; }
    [JsonPropertyName("detail")] public string Detail { get; }
    [JsonPropertyName("code")] public string Code { get; }
    [JsonPropertyName("errors")] public IReadOnlyList<ValidationError> Errors { get; }

    public ApiProblem(Error error, IEnumerable<ValidationError>? errors = null)
    {
        ArgumentNullException.ThrowIfNull(error);
        (Status, Title) = error switch
        {
            _ when error == Error.Validation => (400, "Bad Request"),
            _ when error == Error.NotFound => (404, "Not Found"),
            _ when error == Error.Forbidden || error == Error.TenantMissing => (403, "Forbidden"),
            _ when error == Error.Conflict || error == Error.BusinessRule => (409, "Conflict"),
            _ => (500, "Internal Server Error")
        };
        Code = error.Code;
        Detail = error.Message;
        Errors = Array.AsReadOnly(errors?.ToArray() ?? []);
        if (Errors.Any(e => e is null) || Errors.Count > 0 && error != Error.Validation)
            throw new ArgumentException("Invalid validation errors.", nameof(errors));
    }
}
