using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

/// <summary>A logger that keeps every line it is given, rendered and with its named values.</summary>
/// <typeparam name="T">The category, as the production logger declares it.</typeparam>
public sealed class CapturedLog<T> : ILogger<T>
{
    private readonly ConcurrentQueue<CapturedLine> _lines = new();

    /// <summary>The lines written so far, oldest first.</summary>
    public IReadOnlyList<CapturedLine> Lines => [.. _lines];

    /// <summary>The value of a named placeholder, asserting that exactly one line carries it.</summary>
    /// <param name="name">The placeholder's name in the message template.</param>
    /// <returns>The value it was given.</returns>
    public object? Single(string name)
    {
        var values = Lines.SelectMany(line => line.Values).Where(value => value.Key == name).ToList();
        if (values.Count != 1)
        {
            throw new InvalidOperationException(
                $"Expected one line with {{{name}}}, found {values.Count}:{Environment.NewLine}" +
                string.Join(Environment.NewLine, Lines.Select(line => line.Message)));
        }

        return values[0].Value;
    }

    /// <summary>Every value given to a named placeholder, in the order the lines were written.</summary>
    /// <param name="name">The placeholder's name in the message template.</param>
    /// <returns>The values.</returns>
    public IReadOnlyList<object?> All(string name)
        => [.. Lines.SelectMany(line => line.Values).Where(value => value.Key == name).Select(value => value.Value)];

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        var values = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];
        _lines.Enqueue(new CapturedLine(logLevel, formatter(state, exception), values, exception));
    }
}

/// <summary>One line a <see cref="CapturedLog{T}"/> kept.</summary>
/// <param name="Level">Its level.</param>
/// <param name="Message">The rendered message.</param>
/// <param name="Values">The named values, the template included.</param>
/// <param name="Exception">The exception passed along, if any.</param>
public sealed record CapturedLine(
    LogLevel Level, string Message, IReadOnlyList<KeyValuePair<string, object?>> Values, Exception? Exception);
