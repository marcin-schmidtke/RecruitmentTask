namespace PaymentSample.Infrastructure.Payments.Providers.PayU;

public enum PayUNotificationKind
{
    /// <summary>The signature is missing or does not match the body.</summary>
    InvalidSignature,

    /// <summary>The body is not a PayU notification.</summary>
    Malformed,

    /// <summary>A valid notification of an order that is not completed: nothing to settle.</summary>
    NotCompleted,

    /// <summary>A completed order whose data cannot be settled. Final.</summary>
    Unprocessable,

    /// <summary>A completed order, translated into a payment confirmation to settle.</summary>
    Completed,
}
