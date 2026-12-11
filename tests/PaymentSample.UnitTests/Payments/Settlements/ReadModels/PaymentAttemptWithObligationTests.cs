using PaymentSample.Core.Payments;
using PaymentSample.Core.Payments.Settlements.ReadModels;
using PaymentSample.Core.Payments.Settlements.Models;

namespace PaymentSample.UnitTests.Payments.Settlements.ReadModels;

public sealed class PaymentAttemptWithObligationTests
{
    private static readonly Money Amount = new(50m, Currency.PLN);

    private static readonly PaymentAttempt Attempt =
        new(Guid.NewGuid(), Guid.NewGuid(), PaymentProvider.PayU, Amount);

    [Fact]
    public void Constructor_KeepsTheAttemptAndTheObligationOfItsOrder()
    {
        var obligation = new PaymentObligation(Attempt.OrderId, Amount);

        var dto = new PaymentAttemptWithObligation(Attempt, obligation);

        Assert.Same(Attempt, dto.Attempt);
        Assert.Same(obligation, dto.Obligation);
    }

    [Fact]
    public void Constructor_RejectsObligationOfAnotherOrder()
    {
        var exception = Assert.Throws<ArgumentException>(
            () => new PaymentAttemptWithObligation(Attempt, new PaymentObligation(Guid.NewGuid(), Amount)));

        Assert.Equal("obligation", exception.ParamName);
    }

    [Fact]
    public void Constructor_RejectsMissingParts()
    {
        Assert.Throws<ArgumentNullException>(
            () => new PaymentAttemptWithObligation(null!, new PaymentObligation(Attempt.OrderId, Amount)));
        Assert.Throws<ArgumentNullException>(() => new PaymentAttemptWithObligation(Attempt, null!));
    }
}
