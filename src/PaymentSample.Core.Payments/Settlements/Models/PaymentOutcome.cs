namespace PaymentSample.Core.Payments.Settlements.Models;

public sealed class PaymentOutcome : DictionaryValue<PaymentOutcome>
{
    /// <summary>
    /// The unique index <c>uq_payments_settled_order_id</c> allows one payment with this code per order.
    /// </summary>
    public static PaymentOutcome Settled { get; } = new(1, "Settled");

    public static PaymentOutcome Overpayment { get; } = new(2, "Overpayment");

    public static IReadOnlyList<PaymentOutcome> SupportedValues { get; } = [Settled, Overpayment];

    private PaymentOutcome(short code, string name)
        : base(code, name)
    {
    }

    public static PaymentOutcome FromCode(short code) => FindByCode(SupportedValues, code);
}
