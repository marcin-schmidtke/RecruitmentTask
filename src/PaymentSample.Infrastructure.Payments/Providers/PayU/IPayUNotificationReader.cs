namespace PaymentSample.Infrastructure.Payments.Providers.PayU;

/// <summary>
/// The anti-corruption layer of the PayU webhook: checks the signature and translates a notification into the terms
/// of the settlement. PayU's model, statuses and amount format stay behind it.
/// </summary>
public interface IPayUNotificationReader
{
    /// <param name="body">The exact bytes of the request body, which the signature covers.</param>
    /// <param name="signatureHeader">The <c>OpenPayu-Signature</c> header, or <see langword="null"/> when it is missing.</param>
    PayUNotificationReadResult Read(ReadOnlySpan<byte> body, string? signatureHeader);
}
