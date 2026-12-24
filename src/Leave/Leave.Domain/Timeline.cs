using System.Collections.Immutable;

namespace MyShell.LeaveDomain;

/// <summary>From <paramref name="Effective"/> onwards, until a later entry, the value is <paramref name="Value"/>.</summary>
public sealed record Dated<T>(DateOnly Effective, T Value);

/// <summary>Effective-dated values, as Organisation publishes them: each applies from its date until a later one replaces it.</summary>
internal static class Timeline
{
    /// <summary>Records a value from a date, replacing any value recorded from the same date.</summary>
    public static ImmutableList<Dated<T>> Set<T>(ImmutableList<Dated<T>>? timeline, DateOnly effective, T value) =>
        (timeline ?? []).RemoveAll(d => d.Effective == effective).Add(new(effective, value)).Sort((a, b) => a.Effective.CompareTo(b.Effective));

    /// <summary>The value on <paramref name="date"/>, or default before the first entry.</summary>
    public static T? At<T>(ImmutableList<Dated<T>>? timeline, DateOnly date) =>
        timeline?.LastOrDefault(d => d.Effective <= date) is { } entry ? entry.Value : default;
}
