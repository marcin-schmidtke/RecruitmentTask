namespace PaymentSample.Core.Payments;

public sealed class PaymentProvider : DictionaryValue<PaymentProvider>
{
    public static PaymentProvider PayU { get; } = new(1, "PayU");

    public static PaymentProvider Przelewy24 { get; } = new(2, "Przelewy24");

    public static IReadOnlyList<PaymentProvider> SupportedValues { get; } = [PayU, Przelewy24];

    private PaymentProvider(short code, string name)
        : base(code, name)
    {
    }

    public static PaymentProvider FromCode(short code) => FindByCode(SupportedValues, code);
}
