namespace PaymentSample.Infrastructure.Payments.Providers.PayU;

/// <summary>
/// PayU settings, bound from <see cref="SectionName"/>. There are no defaults in code: a missing value stops the
/// application.
/// </summary>
public sealed class PayUOptions
{
    public const string SectionName = "PayU";

    public const string MissingSecondKeyMessage = "PayU:SecondKey must be set.";

    /// <summary>
    /// The second key (MD5 key) of the PayU point of sale, which signs notifications. It is a secret.
    /// </summary>
    public string SecondKey { get; set; } = "";

    public bool IsValid() => !string.IsNullOrWhiteSpace(SecondKey);
}
