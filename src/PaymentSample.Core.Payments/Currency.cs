namespace PaymentSample.Core.Payments;

public sealed class Currency : DictionaryValue<Currency>
{
    /// <summary>
    /// Polish złoty. The code is the ISO 4217 numeric code, so the database needs no dictionary of its own.
    /// </summary>
    public static Currency PLN { get; } = new(985, "PLN");

    public static IReadOnlyList<Currency> SupportedValues { get; } = [PLN];

    private Currency(short code, string name)
        : base(code, name)
    {
    }

    public static Currency FromCode(short code) => FindByCode(SupportedValues, code);
}
