using System.Globalization;

namespace PaymentSample.Core.Payments;

/// <summary>
/// An amount of a payment in its currency. The value follows <see cref="PaymentAmountRules"/>: it is greater than 0, exact
/// to the second decimal place and kept with scale 2. Two amounts are equal when value and currency are equal, so
/// 50 PLN equals 50.00 PLN, and a value is never rounded.
/// Properties validate in their init accessors, so the rules also hold for copies made with <c>with</c>.
/// </summary>
public sealed record Money
{
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a valid payment amount.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="currency"/> is <see langword="null"/>.</exception>
    public Money(decimal value, Currency currency)
    {
        Value = value;
        Currency = currency;
    }

    public decimal Value { get; init => field = PaymentAmountRules.Normalize(value, nameof(Value)); }

    public Currency Currency
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Currency), "Money requires a currency.");
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Value} {Currency}");
}
