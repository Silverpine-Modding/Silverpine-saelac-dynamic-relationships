#nullable enable
using System;
using System.Collections.Generic;

namespace DynamicNPCRelationships;

// Pure rules shared by the plugin and the dependency-free regression runner.
internal static class RelationshipRules
{
    internal static int ClampScore(long score, int minimum, int maximum) =>
        (int)Math.Max(minimum, Math.Min(maximum, score));

    internal static int NextReview(int threshold, int score, int increment, int maximum) =>
        (int)Math.Min(maximum, Math.Max((long)threshold, (long)score + Math.Max(1, increment)));

    internal static int IncrementCount(int value) => value == int.MaxValue ? value : value + 1;

    internal static float RetryDelay(int failures) =>
        (float)Math.Min(300, 5 * Math.Pow(2, Math.Min(6, Math.Max(0, failures - 1))));

    internal static List<T> SnapshotCurrentConversation<T>(
        IReadOnlyList<T> history, Func<T, bool> isMarker, Func<T, T> copy)
    {
        int start = history.Count;
        while (start > 0 && !isMarker(history[start - 1]))
            start--;
        List<T> snapshot = new(history.Count - start);
        for (int i = start; i < history.Count; i++)
            snapshot.Add(copy(history[i]));
        return snapshot;
    }
}

// Reset invalidates ownership, not just the busy bit. An old request must never
// release a newer request's lock after loading a save or toggling the system.
internal sealed class AsyncWorkGate
{
    private object? active;
    internal bool IsBusy => active != null;

    internal object Begin()
    {
        if (IsBusy)
            throw new InvalidOperationException("A request is already running.");
        return active = new object();
    }

    internal bool Complete(object request)
    {
        if (!ReferenceEquals(active, request))
            return false;
        active = null;
        return true;
    }

    internal void Reset() => active = null;
}
