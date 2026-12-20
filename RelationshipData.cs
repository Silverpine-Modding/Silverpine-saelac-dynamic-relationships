#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Newtonsoft.Json;

namespace DynamicNPCRelationships;

public enum DynamicRelationshipStage
{
    Enemies = -2,
    Stranger = -1,
    Acquaintance = 0,
    Friend = 1,
    Lover = 2,
    Married = 3
}

public enum WorldRelationshipKnowledgeState
{
    None = 0,
    Married = 1,
    Divorced = 2
}

[Serializable]
public sealed class DefaultRelationshipSettings
{
    public int schemaVersion = 1;
    public List<DefaultNpcRelationshipSettings> npcs = new();

    public void Normalize()
    {
        if (schemaVersion > 1)
            throw new NotSupportedException("Unsupported default-policy schema: " + schemaVersion);
        schemaVersion = 1;
        npcs ??= new List<DefaultNpcRelationshipSettings>();
        npcs.RemoveAll(npc => npc == null);
        foreach (DefaultNpcRelationshipSettings npc in npcs)
            npc.Normalize();
        npcs = npcs
            .Where(npc => !string.IsNullOrWhiteSpace(npc.id))
            .GroupBy(npc => npc.id, StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderBy(npc => npc.id, StringComparer.Ordinal)
            .ToList();
    }
}

[Serializable]
public sealed class DefaultNpcRelationshipSettings
{
    public string id = "";
    public string displayName = "";
    public bool dynamicRelationshipsEnabled = true;
    public List<string> disabledWith = new();

    public void Normalize()
    {
        id = (id ?? "").Trim();
        displayName = (displayName ?? "").Trim();
        disabledWith ??= new List<string>();
        disabledWith = disabledWith
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

[Serializable]
public sealed class RelationshipDatabase
{
    public int schemaVersion = 4;
    public List<SaveRelationshipData> saves = new();

    public void Normalize(int minimumScore, int maximumScore)
    {
        if (schemaVersion > 4)
            throw new NotSupportedException("Unsupported relationship database schema: " + schemaVersion);
        schemaVersion = 4;
        saves ??= new List<SaveRelationshipData>();
        saves.RemoveAll(save => save == null);
        foreach (SaveRelationshipData save in saves)
            save.Normalize(minimumScore, maximumScore);
    }
}

[Serializable]
public sealed class SaveRelationshipData
{
    public int schemaVersion = 4;
    public string runId = "";
    public string playerName = "";
    public bool enabled = true;
    public bool defaultPolicyApplied;
    public bool startingRelationshipsInitialized;
    public List<string> initializedNpcIds = new();
    public List<string> disabledDynamicPairs = new();
    public List<string> disabledDynamicNpcIds = new();
    public List<PairRelationshipData> pairs = new();

    [JsonIgnore]
    internal string RuntimeSourcePath { get; set; } = "";

    [JsonIgnore]
    internal bool RuntimeRecoveredFromBackup { get; set; }

    [JsonIgnore]
    internal string RuntimeExpectedPath { get; set; } = "";

    [JsonIgnore]
    internal DateTime RuntimeSourceWriteTimeUtc { get; set; }

    public void Normalize(int minimumScore, int maximumScore)
    {
        if (schemaVersion > 4)
            throw new NotSupportedException("Unsupported relationship save schema: " + schemaVersion);
        schemaVersion = 4;
        runId ??= "";
        playerName = (playerName ?? "").Trim();
        initializedNpcIds ??= new List<string>();
        initializedNpcIds = initializedNpcIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
        disabledDynamicPairs ??= new List<string>();
        disabledDynamicPairs = disabledDynamicPairs
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
        disabledDynamicNpcIds ??= new List<string>();
        disabledDynamicNpcIds = disabledDynamicNpcIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal).ToList();
        pairs ??= new List<PairRelationshipData>();
        HashSet<string> seen = new(StringComparer.Ordinal);
        pairs.RemoveAll(pair =>
        {
            if (pair == null || string.IsNullOrWhiteSpace(pair.firstNpc)
                || string.IsNullOrWhiteSpace(pair.secondNpc) || pair.firstNpc == pair.secondNpc)
                return true;
            if (pair.firstNpc.Contains('\n') || pair.secondNpc.Contains('\n'))
                throw new InvalidDataException("A saved NPC identity contains the pair-key separator.");
            pair.Normalize(minimumScore, maximumScore);
            return !seen.Add(pair.Id);
        });
        if (startingRelationshipsInitialized && pairs.Count == 0 && initializedNpcIds.Count == 0)
            startingRelationshipsInitialized = false;
    }
}

[Serializable]
public sealed class PairRelationshipData
{
    public string firstNpc = "";
    public string secondNpc = "";
    public int originalNativeTier = (int)NPCRelationship.Acquaintance;
    public bool originalRelationshipMissing;
    public string originalFirstCustomName = "";
    public string originalSecondCustomName = "";
    public int score;
    public DynamicRelationshipStage stage;
    public int nextReviewScore = 30;
    public int interactionCount;
    public int lastInteractionTurn = -1;
    public int lastSharedConversationDay = -1;
    public int lastDailyDecreaseDay = -1;
    public string lastReason = "";
    public bool suspended;
    public bool tierLocked;
    public bool promotionCeilingLocked;
    public DynamicRelationshipStage promotionCeilingStage;
    public string promotionLockReason = "";
    public int firstLoverRejections;
    public int secondLoverRejections;
    public int firstMarriageRejections;
    public int secondMarriageRejections;
    public bool marriageProposalPending;
    public WorldRelationshipKnowledgeState worldKnowledgeState;
    public int worldKnowledgeTurn = -1;
    public string firstDisplayName = "";
    public string secondDisplayName = "";
    public string firstMarriageTitle = "spouse";
    public string secondMarriageTitle = "spouse";
    public bool worldKnowledgeWordCloudDirty;
    public List<string> worldKnowledgeNouns = new();
    public List<string> worldKnowledgeVerbs = new();
    public List<string> worldKnowledgeAdjectives = new();
    public List<string> worldKnowledgeKeywords = new();

    [JsonIgnore]
    public string Id => firstNpc + "\n" + secondNpc;

    [JsonIgnore]
    internal int RuntimeRevision { get; set; }

    [JsonIgnore]
    internal int RuntimeReviewRevision { get; set; }

    [JsonIgnore]
    internal int RuntimeKnowledgeFailures { get; set; }

    [JsonIgnore]
    internal float RuntimeKnowledgeRetryAt { get; set; }

    public void Normalize(int minimumScore, int maximumScore)
    {
        if (!Enum.IsDefined(typeof(DynamicRelationshipStage), stage)
            || !Enum.IsDefined(typeof(DynamicRelationshipStage), promotionCeilingStage)
            || !Enum.IsDefined(typeof(WorldRelationshipKnowledgeState), worldKnowledgeState))
            throw new InvalidDataException("Invalid relationship tier or world-knowledge state.");
        firstNpc ??= "";
        secondNpc ??= "";
        originalFirstCustomName ??= "";
        originalSecondCustomName ??= "";
        lastReason ??= "";
        promotionLockReason ??= "";
        firstDisplayName ??= "";
        secondDisplayName ??= "";
        firstMarriageTitle ??= "spouse";
        secondMarriageTitle ??= "spouse";
        worldKnowledgeNouns ??= new List<string>();
        worldKnowledgeVerbs ??= new List<string>();
        worldKnowledgeAdjectives ??= new List<string>();
        worldKnowledgeKeywords ??= new List<string>();
        if (string.CompareOrdinal(firstNpc, secondNpc) > 0)
        {
            (firstNpc, secondNpc) = (secondNpc, firstNpc);
            (originalFirstCustomName, originalSecondCustomName) = (originalSecondCustomName, originalFirstCustomName);
            (firstLoverRejections, secondLoverRejections) = (secondLoverRejections, firstLoverRejections);
            (firstMarriageRejections, secondMarriageRejections) = (secondMarriageRejections, firstMarriageRejections);
            (firstDisplayName, secondDisplayName) = (secondDisplayName, firstDisplayName);
            (firstMarriageTitle, secondMarriageTitle) = (secondMarriageTitle, firstMarriageTitle);
        }
        if (worldKnowledgeState != WorldRelationshipKnowledgeState.None
            && !HasCachedWorldKnowledgeCloud())
        {
            worldKnowledgeWordCloudDirty = true;
        }
        score = Math.Max(
            minimumScore, Math.Min(maximumScore, score));
        interactionCount = Math.Max(0, interactionCount);
        firstLoverRejections = Math.Max(0, firstLoverRejections);
        secondLoverRejections = Math.Max(0, secondLoverRejections);
        firstMarriageRejections = Math.Max(0, firstMarriageRejections);
        secondMarriageRejections = Math.Max(0, secondMarriageRejections);
        if (stage != DynamicRelationshipStage.Lover || tierLocked || suspended || promotionCeilingLocked)
            marriageProposalPending = false;
        int reviewLimit = tierLocked || promotionCeilingLocked || stage == DynamicRelationshipStage.Married
            ? maximumScore + 1 : maximumScore;
        nextReviewScore = Math.Min(reviewLimit, Math.Max(minimumScore, nextReviewScore));
    }

    private bool HasCachedWorldKnowledgeCloud() =>
        worldKnowledgeNouns.Count > 0
        || worldKnowledgeVerbs.Count > 0
        || worldKnowledgeAdjectives.Count > 0
        || worldKnowledgeKeywords.Count > 0;
}
