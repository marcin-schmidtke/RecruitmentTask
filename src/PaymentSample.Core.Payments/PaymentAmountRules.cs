using System.Globalization;

namespace PaymentSample.Core.Payments;

/// <summary>
/// The single rule for an amount exact to the second decimal place. <see cref="Money"/> normalizes every amount with
/// <see cref="Normalize"/>; boundary validation checks input with <see cref="IsValid"/>.
/// </summary>
public static class PaymentAmountRules
{
    /// <summary>
    /// The largest amount: 16 digits before the decimal point and 2 after it, the range of <c>numeric(18, 2)</c>.
    /// The <c>payment.amount</c> domain of the database enforces the same limit.
    /// </summary>
    public const decimal MaxValue = 9999999999999999.99m;

    /// <summary>
    /// The scale of every amount stored in a domain model.
    /// </summary>
    public const int Scale = 2;

    /// <summary>
    /// The message for an amount that is not <see cref="IsValid"/>. The limit is written with a decimal point,
    /// whatever the culture of the server.
    /// </summary>
    public static string InvalidAmountMessage { get; } = string.Create(
        CultureInfo.InvariantCulture,
        $"The amount must be greater than 0, at most {MaxValue} and exact to the second decimal place.");

    /// <summary>
    /// Checks the exact value without rounding: trailing zeros (50.000) are valid, a digit beyond the second decimal
    /// place (50.001) is not.
    /// </summary>
    public static bool IsValid(decimal value) =>
        value > 0m && value <= MaxValue && value == decimal.Round(value, Scale);

    /// <summary>
    /// Returns a valid amount with scale exactly 2 (50 and 50.000 become 50.00). The value never changes: an amount
    /// with a digit beyond the second decimal place is rejected instead of rounded.
    /// </summary>
    /// <param name="value">The amount to normalize.</param>
    /// <param name="paramName">The name reported in the exception, e.g. the property of a domain model; defaults to
    /// <c>value</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not valid.</exception>
    public static decimal Normalize(decimal value, string? paramName = null)
    {
        if (!IsValid(value))
        {
            throw new ArgumentOutOfRangeException(paramName ?? nameof(value), value, InvalidAmountMessage);
        }

        // Round lowers a larger scale to 2; adding 0.00m raises a smaller scale to 2 (decimal addition keeps the larger scale).
        return decimal.Round(value, Scale) + 0.00m;
    }
}
