#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DynamicNPCRelationships;

// Pure rules shared by the plugin and the dependency-free regression runner.
internal static class RelationshipRules
{
    internal static int ClampScore(long score, int minimum, int maximum) =>
        (int)Math.Max(minimum, Math.Min(maximum, score));

    internal static int NextReview(int threshold, int score, int increment, int maximum) =>
        (int)Math.Min(maximum, Math.Max((long)threshold, (long)score + Math.Max(1, increment)));

    internal static int IncrementCount(int value) => value == int.MaxValue ? value : value + 1;

    internal static int FirstNewMemory<T>(IReadOnlyList<T> memories, T? previous) where T : class
    {
        if (previous == null)
            return 0;
        for (int i = memories.Count - 1; i >= 0; i--)
            if (ReferenceEquals(memories[i], previous))
                return i + 1;
        // The entire list was replaced: old entries aren't delivery evidence.
        return memories.Count;
    }

    internal static bool IsRumorDelivery(string memory, string source, string target, string rumor)
    {
        string statement = source + " told " + target + ": \"" + rumor + "\"";
        return string.Equals(memory, statement + ".", StringComparison.Ordinal)
            || string.Equals(memory, statement + " again.", StringComparison.Ordinal);
    }

    internal static float RetryDelay(int failures) =>
        (float)Math.Min(300, 5 * Math.Pow(2, Math.Min(6, Math.Max(0, failures - 1))));

    // Only a decision is evidence. The native last-word parser also counts
    // "yes"/"no" inside reasoning and maps missing answers to rejection.
    internal static bool ReadDecision(string? output)
    {
        string answer = output?.Trim() ?? "";
        if (answer.StartsWith("```", StringComparison.Ordinal) && answer.EndsWith("```", StringComparison.Ordinal)
            && answer.Length >= 6)
        {
            answer = answer.Substring(3, answer.Length - 6).Trim();
            if (answer.StartsWith("json", StringComparison.OrdinalIgnoreCase))
                answer = answer.Substring(4).Trim();
        }
        if (answer.StartsWith("{", StringComparison.Ordinal))
        {
            JObject obj = JObject.Parse(answer, new JsonLoadSettings
            {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
            });
            JToken? decision = null;
            foreach (var field in obj.Properties())
            {
                if (!string.Equals(field.Name, "answer", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (decision != null)
                    throw new InvalidDataException("The model supplied multiple decision fields.");
                decision = field.Value;
            }
            answer = decision?.Type == JTokenType.String ? decision.ToString().Trim() : "";
        }
        answer = answer.Trim('"', '\'', '.', '!', ' ', '\r', '\n');
        if (string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase))
            return true;
        if (string.Equals(answer, "no", StringComparison.OrdinalIgnoreCase))
            return false;
        throw new InvalidDataException("The model returned no unambiguous yes/no decision.");
    }

    internal static bool ClearInvalidProposal(PairRelationshipData pair, int marriageThreshold)
    {
        if (!pair.marriageProposalPending || (pair.stage == DynamicRelationshipStage.Lover
                && !pair.suspended && !pair.tierLocked && !pair.promotionCeilingLocked
                && pair.score >= Math.Max(marriageThreshold, pair.nextReviewScore)))
            return false;
        pair.marriageProposalPending = false;
        return true;
    }

    internal static string CorrectEnemyLore(string lore, string owner, string target)
    {
        string oldEntry = target + ": " + owner + " doesn't know anyone called " + target + ".";
        int start = lore.IndexOf(oldEntry, StringComparison.Ordinal);
        if (start < 0 || (start != 0 && lore[start - 1] != '\n'))
            return lore;
        int end = start + oldEntry.Length;
        if (end < lore.Length && lore[end] != '\n' && lore[end] != '\r')
            return lore;
        return lore.Substring(0, start) + target + ": " + target + " is the enemy of "
            + owner + "." + lore.Substring(end);
    }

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
