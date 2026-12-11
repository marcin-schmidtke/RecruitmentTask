using PaymentSample.Core.Payments;

namespace PaymentSample.UnitTests.Payments;

public sealed class ProviderTransactionIdTests
{
    [Theory]
    [MemberData(nameof(DomainTestData.ValidTransactionIds), MemberType = typeof(DomainTestData))]
    public void IsValid_ReturnsTrueForNonEmptyValueWithoutSurroundingWhitespace(string transactionId)
    {
        Assert.True(ProviderTransactionId.IsValid(transactionId));
    }

    [Theory]
    [MemberData(nameof(DomainTestData.InvalidTransactionIds), MemberType = typeof(DomainTestData))]
    public void IsValid_ReturnsFalseForEmptyOrWhitespacePaddedValue(string transactionId)
    {
        Assert.False(ProviderTransactionId.IsValid(transactionId));
    }

    [Fact]
    public void IsValid_ReturnsFalseForNull()
    {
        Assert.False(ProviderTransactionId.IsValid(null));
    }

    [Theory]
    [MemberData(nameof(DomainTestData.ValidTransactionIds), MemberType = typeof(DomainTestData))]
    public void Create_KeepsValueInProviderFormat(string transactionId)
    {
        var id = ProviderTransactionId.Create(transactionId);

        Assert.Equal(transactionId, id.Value, StringComparer.Ordinal);
    }

    [Theory]
    [MemberData(nameof(DomainTestData.InvalidTransactionIds), MemberType = typeof(DomainTestData))]
    public void Create_RejectsEmptyOrWhitespacePaddedValue(string transactionId)
    {
        var exception = Assert.Throws<ArgumentException>(() => ProviderTransactionId.Create(transactionId));

        Assert.Equal("value", exception.ParamName);
    }

    [Fact]
    public void Create_RejectsNull()
    {
        var exception = Assert.Throws<ArgumentNullException>(() => ProviderTransactionId.Create(null!));

        Assert.Equal("value", exception.ParamName);
    }

    [Fact]
    public void ToString_ReturnsValue()
    {
        Assert.Equal("TX 001", ProviderTransactionId.Create("TX 001").ToString());
    }

    [Fact]
    public void SameValue_IsEqual()
    {
        var left = ProviderTransactionId.Create("TX-1");
        var right = ProviderTransactionId.Create("TX-1");

        Assert.NotSame(left, right);
        Assert.Equal(left, right);
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.True(left.Equals((object)right));
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    [Fact]
    public void ValueDifferingOnlyInCase_IsNotEqual()
    {
        var upper = ProviderTransactionId.Create("TX-1");
        var lower = ProviderTransactionId.Create("tx-1");

        Assert.NotEqual(upper, lower);
        Assert.False(upper == lower);
        Assert.True(upper != lower);
    }

    [Fact]
    public void Null_IsNotEqualToValue()
    {
        var id = ProviderTransactionId.Create("TX-1");

        Assert.False(id.Equals(null));
        Assert.False(id == null);
        Assert.False(null == id);
        Assert.True((ProviderTransactionId?)null == null);
    }
}
