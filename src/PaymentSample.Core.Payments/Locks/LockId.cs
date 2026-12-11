namespace PaymentSample.Core.Payments.Locks;

/// <summary>
/// The name of an application-wide lock. Each kind of lock has its own subclass that builds the name, so every code
/// path that locks the same resource uses the same name.
/// </summary>
public abstract class LockId
{
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or starts or ends with whitespace.</exception>
    protected LockId(string name) => Name = CommonTypesValidation.NotEmptyOrPadded(name);

    public string Name { get; }

    public override string ToString() => Name;
}
