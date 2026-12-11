using System.Collections.Immutable;

namespace PaymentSample.Core.Payments;

/// <summary>
/// The event ids of the settlement logs. An id is a stable key for filters and alerts: it does not change when the
/// message does. Each constant is named after its log method, which is also the event name.
/// </summary>
/// <remarks>
/// Ranges keep the ids of the payment module unique: 1–99 the settlement, here; 101–199 the notifications of payment
/// providers, next to the logs of the webhooks that receive them.
/// </remarks>
public static class PaymentLogEvents
{
    // Reserved values are used by other modules of the application.
    public static ImmutableArray<int> ReservedValues = Enumerable.Range(101, 99).ToImmutableArray();

    // 1–99: the settlement of a payment confirmation.
    public const int PaymentSettled = 1;
    public const int Overpayment = 2;
    public const int ConfirmationReplayed = 3;
    public const int ConfirmationConflict = 4;
    public const int AttemptNotFound = 5;
    public const int AttemptMismatch = 6;
    public const int ObligationMismatch = 7;
    public const int LockTimeout = 8;
    public const int AttemptAlreadyPaid = 9;
}