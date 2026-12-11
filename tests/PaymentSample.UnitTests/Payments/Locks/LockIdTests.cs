using PaymentSample.Core.Payments.Locks;

namespace PaymentSample.UnitTests.Payments.Locks;

public sealed class LockIdTests
{
    private sealed class TestLockId(string name) : LockId(name);

    [Theory]
    [InlineData("lock_test")]
    [InlineData("lock test")]
    public void Constructor_KeepsValidName(string name)
    {
        Assert.Equal(name, new TestLockId(name).Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" lock_test")]
    [InlineData("lock_test ")]
    [InlineData("lock_test\r\n")]
    public void Constructor_RejectsEmptyNameOrWhitespaceAtEdges(string name)
    {
        var exception = Assert.Throws<ArgumentException>(() => new TestLockId(name));

        Assert.Equal("name", exception.ParamName);
    }

    [Fact]
    public void Constructor_RejectsNullName()
    {
        Assert.Throws<ArgumentNullException>(() => new TestLockId(null!));
    }
}
