namespace Verso.Domain.Common;

/// <summary>
/// An amount of money in a currency. Stored as numeric(12,2) plus an ISO 4217 code, so the amount is
/// limited to two decimal places and ten integer digits.
/// </summary>
public sealed record Money
{
    public const decimal MaxAmount = 9_999_999_999.99m;

    public Money(decimal amount, string currency)
    {
        if (amount < 0 || amount > MaxAmount)
        {
            throw new DomainRuleException("purchasePrice", "The amount must be between 0 and 9,999,999,999.99.");
        }

        if (decimal.Round(amount, 2) != amount)
        {
            throw new DomainRuleException("purchasePrice", "The amount can have at most two decimal places.");
        }

        var code = currency?.Trim().ToUpperInvariant() ?? "";
        if (code.Length != 3 || !code.All(char.IsAsciiLetterUpper))
        {
            throw new DomainRuleException("purchasePriceCurrency", "Use a three-letter currency code such as USD.");
        }

        Amount = amount;
        Currency = code;
    }

    public decimal Amount { get; }

    public string Currency { get; }
}
