namespace Verso.Api.Endpoints;

/// <summary>Collects required-field errors for a request body into a problem-details response.</summary>
internal sealed class RequestValidation
{
    private readonly Dictionary<string, string[]> _errors = [];

    public RequestValidation Required(string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            _errors[field] = ["This field is required."];
        }

        return this;
    }

    /// <summary>A 400 validation problem when any field failed; otherwise null.</summary>
    public IResult? Result() => _errors.Count == 0 ? null : TypedResults.ValidationProblem(_errors);
}
