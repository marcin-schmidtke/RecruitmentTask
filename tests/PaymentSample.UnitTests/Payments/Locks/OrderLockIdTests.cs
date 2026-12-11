using PaymentSample.Core.Payments.Locks;

namespace PaymentSample.UnitTests.Payments.Locks;

public sealed class OrderLockIdTests
{
    [Fact]
    public void Create_NamesLockAfterOrderInCanonicalGuidFormat()
    {
        var orderId = Guid.Parse("3F2504E0-4F89-11D3-9A0C-0305E82C3301");

        var lockId = OrderLockId.Create(orderId);

        Assert.Equal("lock_order_3f2504e0-4f89-11d3-9a0c-0305e82c3301", lockId.Name);
        Assert.Equal(orderId, lockId.OrderId);
    }

    [Fact]
    public void Create_RejectsEmptyOrderId()
    {
        var exception = Assert.Throws<ArgumentException>(() => OrderLockId.Create(Guid.Empty));

        Assert.Equal("orderId", exception.ParamName);
    }
}
