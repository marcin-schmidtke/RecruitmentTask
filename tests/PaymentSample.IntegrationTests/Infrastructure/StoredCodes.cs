namespace PaymentSample.IntegrationTests.Infrastructure;

/// <summary>
/// The codes the schema stores for dictionary values, written out here independently of Core. The tests read and
/// write the tables with these codes, so a wrong code in Core fails a test instead of cancelling out.
/// </summary>
public static class StoredCodes
{
    public static IReadOnlyDictionary<string, short> Currency { get; } = new Dictionary<string, short>
    {
        ["PLN"] = 985,
    };

    public static IReadOnlyDictionary<string, short> Provider { get; } = new Dictionary<string, short>
    {
        ["PayU"] = 1,
        ["Przelewy24"] = 2,
    };

    public static IReadOnlyDictionary<string, short> Outcome { get; } = new Dictionary<string, short>
    {
        ["Settled"] = 1,
        ["Overpayment"] = 2,
    };

    public static IReadOnlyDictionary<string, short> RefundStatus { get; } = new Dictionary<string, short>
    {
        ["Pending"] = 1,
    };

    /// <summary>
    /// A SQL expression that reads a code column as the name of its value; an unknown code reads as <c>NULL</c>.
    /// </summary>
    public static string NameOf(string column, IReadOnlyDictionary<string, short> codes) =>
        $"CASE {column} {string.Join(" ", codes.Select(code => $"WHEN {code.Value} THEN '{code.Key}'"))} END";
}
