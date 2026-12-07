namespace Verso.Domain.Common;

/// <summary>
/// Thrown when an operation would break a domain invariant. <see cref="Field"/> names the offending
/// property (camelCase, as the API serializes it) so the API can return it in a problem-details
/// <c>errors</c> dictionary and the client can show it next to the right form field.
/// </summary>
public sealed class DomainRuleException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}
