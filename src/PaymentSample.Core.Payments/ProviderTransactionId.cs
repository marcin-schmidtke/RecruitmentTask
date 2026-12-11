using System.Diagnostics.CodeAnalysis;

namespace PaymentSample.Core.Payments;

/// <summary>
/// A transaction identifier assigned by a payment provider. The value keeps the provider's format: it is neither trimmed
/// nor case-changed, and equality is ordinal, because the provider's format is case-sensitive and surrounding whitespace
/// would create a second identity for the same payment.
/// </summary>
/// <remarks>
/// A sealed class with a private constructor: an instance exists only after <see cref="Create"/> has validated the value,
/// and there is no <c>with</c> expression that could copy it with another value.
/// </remarks>
public sealed class ProviderTransactionId : IEquatable<ProviderTransactionId>
{
    private ProviderTransactionId(string value) => Value = value;

    public string Value { get; }

    /// <summary>
    /// A valid identifier is not empty and does not start or end with whitespace. Whitespace inside is allowed.
    /// </summary>
    public static bool IsValid([NotNullWhen(true)] string? value) => CommonTypesValidation.IsNotEmptyOrPadded(value);

    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is empty or starts or ends with whitespace.</exception>
    public static ProviderTransactionId Create(string value) => new(CommonTypesValidation.NotEmptyOrPadded(value));

    public bool Equals(ProviderTransactionId? other) =>
        other is not null && string.Equals(Value, other.Value, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is ProviderTransactionId other && Equals(other);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);

    public override string ToString() => Value;

    public static bool operator ==(ProviderTransactionId? left, ProviderTransactionId? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(ProviderTransactionId? left, ProviderTransactionId? right) => !(left == right);
}
