using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace PaymentSample.Core.Payments;

/// <summary>
/// Checks of constructor arguments shared by the domain models. Each returns the checked value, so a constructor
/// assigns and checks a property in one line.
/// </summary>
internal static class CommonTypesValidation
{
    /// <exception cref="ArgumentException"><paramref name="value"/> is <see cref="Guid.Empty"/>.</exception>
    public static Guid NotEmpty(Guid value, [CallerArgumentExpression(nameof(value))] string? paramName = null) =>
        value != Guid.Empty
            ? value
            : throw new ArgumentException($"{paramName} must not be empty.", paramName);

    /// <exception cref="ArgumentException">The <see cref="DateTime.Kind"/> of <paramref name="value"/> is not UTC.</exception>
    public static DateTime Utc(DateTime value, [CallerArgumentExpression(nameof(value))] string? paramName = null) =>
        value.Kind == DateTimeKind.Utc
            ? value
            : throw new ArgumentException($"{paramName} must be a UTC time, but has Kind {value.Kind}.", paramName);

    /// <summary>
    /// Whether the text is not empty and does not start or end with whitespace, which would give a second identity to
    /// the same value. Whitespace inside is allowed.
    /// </summary>
    public static bool IsNotEmptyOrPadded([NotNullWhen(true)] string? value) =>
        !string.IsNullOrEmpty(value) && !char.IsWhiteSpace(value[0]) && !char.IsWhiteSpace(value[^1]);

    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is empty or starts or ends with whitespace.</exception>
    public static string NotEmptyOrPadded(
        string value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        ArgumentNullException.ThrowIfNull(value, paramName);

        return IsNotEmptyOrPadded(value)
            ? value
            : throw new ArgumentException($"{paramName} must not be empty or start or end with whitespace.", paramName);
    }
}
