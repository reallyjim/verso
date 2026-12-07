namespace Verso.Domain.Common;

/// <summary>Small helpers that normalize text input and enforce limits, raising <see cref="DomainRuleException"/>.</summary>
internal static class Guard
{
    /// <summary>Trims the value; throws if it is empty or longer than <paramref name="maxLength"/>.</summary>
    public static string Required(string? value, string field, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainRuleException(field, "This field is required.");
        }

        return MaxLength(trimmed, field, maxLength);
    }

    /// <summary>Trims the value and turns blank into null; throws if it is longer than <paramref name="maxLength"/>.</summary>
    public static string? Optional(string? value, string field, int maxLength)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : MaxLength(trimmed, field, maxLength);
    }

    private static string MaxLength(string value, string field, int maxLength) =>
        value.Length <= maxLength
            ? value
            : throw new DomainRuleException(field, $"Must be at most {maxLength} characters.");
}
