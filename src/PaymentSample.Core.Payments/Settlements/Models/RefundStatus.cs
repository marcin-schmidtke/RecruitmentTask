namespace PaymentSample.Core.Payments.Settlements.Models;

public sealed class RefundStatus : DictionaryValue<RefundStatus>
{
    public static RefundStatus Pending { get; } = new(1, "Pending");

    public static IReadOnlyList<RefundStatus> SupportedValues { get; } = [Pending];

    private RefundStatus(short code, string name)
        : base(code, name)
    {
    }

    public static RefundStatus FromCode(short code) => FindByCode(SupportedValues, code);
}
