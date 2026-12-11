using Microsoft.Extensions.Logging;

namespace PaymentSample.UnitTests;

/// <summary>
/// Keeps every log entry, so a test can check which event was logged and at what level.
/// </summary>
public sealed class RecordingLogger<T> : ILogger<T>
{
    private readonly List<Entry> _entries = [];

    public IReadOnlyList<Entry> Entries => _entries;

    /// <summary>
    /// The only entry of the event with the given name, the name of its method in the log definitions.
    /// </summary>
    public Entry Single(string eventName) => Assert.Single(_entries, entry => entry.EventId.Name == eventName);

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        _entries.Add(new Entry(logLevel, eventId, formatter(state, exception)));

    public sealed record Entry(LogLevel Level, EventId EventId, string Message);
}
