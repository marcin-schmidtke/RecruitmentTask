using PaymentSample.Infrastructure.Payments.Persistence.Locks;

namespace PaymentSample.UnitTests.Infrastructure.Persistence.Locks;

public sealed class DbLockOptionsTests
{
    public static TheoryData<TimeSpan> InvalidLockTimeouts =>
    [
        TimeSpan.Zero,
        TimeSpan.FromMilliseconds(-1),
        DbLockOptions.MaxLockTimeout + TimeSpan.FromMilliseconds(1),
    ];

    public static TheoryData<TimeSpan> ValidLockTimeouts => [TimeSpan.FromMilliseconds(1), DbLockOptions.MaxLockTimeout];

    [Theory]
    [MemberData(nameof(ValidLockTimeouts))]
    public void PositiveLockTimeoutUpToThePostgresLimit_IsValid(TimeSpan lockTimeout)
    {
        Assert.True(new DbLockOptions { LockTimeout = lockTimeout }.IsValid());
    }

    [Theory]
    [MemberData(nameof(InvalidLockTimeouts))]
    public void NonPositiveOrTooLongLockTimeout_IsInvalid(TimeSpan lockTimeout)
    {
        Assert.False(new DbLockOptions { LockTimeout = lockTimeout }.IsValid());
    }
}
