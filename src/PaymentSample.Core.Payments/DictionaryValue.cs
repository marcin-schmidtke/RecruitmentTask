namespace PaymentSample.Core.Payments;

/// <summary>
/// Base for dictionary value objects: every valid value is a predefined static instance with a numeric code, used in
/// the database, and a name, used in logs. Code reads a value only from its code; a name is never parsed, so it can be
/// corrected without migrating stored data.
/// </summary>
public abstract class DictionaryValue<TSelf> : IEquatable<TSelf>
    where TSelf : DictionaryValue<TSelf>
{
    protected DictionaryValue(short code, string name)
    {
        Code = code;
        Name = name;
    }

    /// <summary>
    /// The value stored in the database. Each dictionary column allows exactly the codes of its supported values.
    /// </summary>
    public short Code { get; }

    public string Name { get; }

    public bool Equals(TSelf? other) => other is not null && Code == other.Code;

    public override bool Equals(object? obj) => obj is TSelf other && Equals(other);

    public override int GetHashCode() => Code.GetHashCode();

    public override string ToString() => Name;

    public static bool operator ==(DictionaryValue<TSelf>? left, DictionaryValue<TSelf>? right) =>
        left is null ? right is null : left.Equals(right as TSelf);

    public static bool operator !=(DictionaryValue<TSelf>? left, DictionaryValue<TSelf>? right) => !(left == right);

    /// <summary>
    /// Finds a value by its stored code. An unknown code means corrupted data, so it throws instead of guessing.
    /// </summary>
    protected static TSelf FindByCode(IReadOnlyList<TSelf> supportedValues, short code)
    {
        foreach (var candidate in supportedValues)
        {
            if (candidate.Code == code)
            {
                return candidate;
            }
        }

        var supportedCodes = string.Join(", ", supportedValues.Select(supported => $"{supported.Code} ({supported.Name})"));
        throw new ArgumentException(
            $"Code {code} is not a supported {typeof(TSelf).Name}. Supported codes: {supportedCodes}.",
            nameof(code));
    }
}
