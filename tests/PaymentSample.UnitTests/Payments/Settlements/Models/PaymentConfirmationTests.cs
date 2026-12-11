using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.UnitTests.Payments.Settlements.Models;

public sealed class PaymentConfirmationTests
{
    private static readonly ProviderTransactionId TransactionId = ProviderTransactionId.Create("TX-001");

    private static readonly Money Amount = new(50m, Currency.PLN);

    [Fact]
    public void EmptyPaymentAttemptId_IsRejected()
    {
        var exception = Assert.Throws<ArgumentException>(
            () => new PaymentConfirmation(Guid.Empty, PaymentProvider.PayU, TransactionId, Amount));

        Assert.Equal("paymentAttemptId", exception.ParamName);
    }

    [Theory]
    [InlineData("provider")]
    [InlineData("transactionId")]
    [InlineData("amount")]
    public void MissingValue_IsRejected(string parameter)
    {
        var exception = Assert.Throws<ArgumentNullException>(() => parameter switch
        {
            "provider" => new PaymentConfirmation(Guid.NewGuid(), null!, TransactionId, Amount),
            "transactionId" => new PaymentConfirmation(Guid.NewGuid(), PaymentProvider.PayU, null!, Amount),
            _ => new PaymentConfirmation(Guid.NewGuid(), PaymentProvider.PayU, TransactionId, null!),
        });

        Assert.Equal(parameter, exception.ParamName);
    }
}
