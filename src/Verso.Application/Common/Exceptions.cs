namespace Verso.Application.Common;

/// <summary>The thing asked for does not exist (or is not visible to the caller). The API returns 404.</summary>
public sealed class NotFoundException(string message) : Exception(message);

/// <summary>The request conflicts with the current state, e.g. an email that already has an account. The API returns 409.</summary>
public sealed class ConflictException(string message) : Exception(message);

/// <summary>
/// One or more fields are invalid. <see cref="Errors"/> is keyed by camelCase field name, matching the
/// problem-details <c>errors</c> dictionary the client maps onto form fields. The API returns 400.
/// </summary>
public sealed class ValidationFailedException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("One or more fields are invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;

    public static ValidationFailedException For(string field, params string[] messages) =>
        new(new Dictionary<string, string[]> { [field] = messages });
}
