namespace PaymentSample.UnitTests.Payments;

public static class DomainTestData
{
    public static DateTime UtcTime { get; } = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

    public static TheoryData<decimal> ValidAmounts =>
    [
        0.01m,
        50m,
        50.0m,
        50.00m,
        50.000m,
        50.5m,
        9999999999999999.99m,
    ];

    public static TheoryData<decimal> InvalidAmounts =>
    [
        0m,
        -1m,
        -0.01m,
        50.001m,
        0.000000000000000000000000001m,
        10000000000000000.00m,
    ];

    public static TheoryData<string> ValidTransactionIds =>
    [
        "TX-001",
        "a",
        "TX 001",
        "tx-001",
    ];

    public static TheoryData<string> InvalidTransactionIds =>
    [
        "",
        " ",
        "\t",
        " TX-001",
        "TX-001 ",
        "\tTX-001",
        "TX-001\r\n",
    ];

    public static TheoryData<DateTimeKind> NonUtcKinds => [DateTimeKind.Local, DateTimeKind.Unspecified];

    public static DateTime TimeOfKind(DateTimeKind kind) => new(2026, 12, 9, 10, 0, 0, kind);
}
