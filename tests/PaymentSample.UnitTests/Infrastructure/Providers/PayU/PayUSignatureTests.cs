using System.Text;
using PaymentSample.Infrastructure.Payments.Providers.PayU;

namespace PaymentSample.UnitTests.Infrastructure.Providers.PayU;

public sealed class PayUSignatureTests
{
    private const string SecondKey = "13a980d4f851f3d9a1cfc792fb1f5e50";
    private static readonly byte[] Body = Encoding.UTF8.GetBytes("""{"order":{"orderId":"LDLW5N7MF4140324WEB"}}""");

    // MD5 of the body followed by the second key, computed independently: md5(body + key).
    private const string BodySignature = "124a49b533a477e68ec459ef5561314a";

    [Fact]
    public void Md5OfTheBodyAndTheSecondKey_IsValid()
    {
        Assert.True(PayUSignature.IsValid(Body, Header(BodySignature), SecondKey));
    }

    [Fact]
    public void HeaderParts_MayComeInAnyOrderAndTheHexInAnyCase()
    {
        var header = $"algorithm=MD5; content=DOCUMENT ;signature={BodySignature.ToUpperInvariant()};sender=checkout";

        Assert.True(PayUSignature.IsValid(Body, header, SecondKey));
    }

    [Fact]
    public void HeaderPartWithoutAValue_IsIgnored()
    {
        var header = $"sender=checkout;DOCUMENT;=MD5;signature={BodySignature};algorithm=MD5";

        Assert.True(PayUSignature.IsValid(Body, header, SecondKey));
    }

    [Fact]
    public void AnotherBodyOrKey_IsNotValid()
    {
        Assert.False(PayUSignature.IsValid(Encoding.UTF8.GetBytes("{}"), Header(BodySignature), SecondKey));
        Assert.False(PayUSignature.IsValid(Body, Header(BodySignature), "another-key"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sender=checkout;algorithm=MD5")]
    [InlineData("sender=checkout;signature=124a49b533a477e68ec459ef5561314a")]
    [InlineData("signature=zz;algorithm=MD5")]
    [InlineData("signature=124a49b533a477e68ec459ef5561314a;algorithm=SHA1")]
    [InlineData("signature=124a49b533a477e68ec459ef5561314;algorithm=MD5")]
    public void MissingOrMalformedHeader_IsNotValid(string? header)
    {
        Assert.False(PayUSignature.IsValid(Body, header, SecondKey));
    }

    [Fact]
    public void Sha256_IsSupported()
    {
        var hash = PayUSignature.Hash("SHA-256", Body, SecondKey)!;

        Assert.True(PayUSignature.IsValid(
            Body,
            $"signature={Convert.ToHexStringLower(hash)};algorithm=SHA-256",
            SecondKey));
    }

    private static string Header(string signature) =>
        $"sender=checkout;signature={signature};algorithm=MD5;content=DOCUMENT";
}
