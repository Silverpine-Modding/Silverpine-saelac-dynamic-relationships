using DynamicNPCRelationships;
using Mono.Cecil;
using Newtonsoft.Json;

int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    checks++;
}
void Throws<T>(Action action, string message) where T : Exception
{
    try { action(); }
    catch (T) { checks++; return; }
    throw new Exception(message);
}

// Use the production rules, not copies of their implementation.
Check(RelationshipRules.ClampScore((long)140 + int.MaxValue, -100, 150) == 150,
    "Positive score overflow became a negative relationship.");
Check(RelationshipRules.ClampScore((long)-90 + int.MinValue, -100, 150) == -100,
    "Negative score overflow became a positive relationship.");
foreach (int score in Enumerable.Range(-100, 251))
{
    foreach (int delta in new[] { int.MinValue, -150, -3, -1, 0, 1, 3, 150, int.MaxValue })
    {
        int applied = RelationshipRules.ClampScore((long)score + delta, -100, 150);
        Check(applied >= -100 && applied <= 150, "Score escaped configured bounds.");
        Check(delta < 0 ? applied <= score : applied >= score, "Score change reversed direction.");
    }
    foreach (int threshold in new[] { 0, 30, 80, 120, 150 })
    {
        int next = RelationshipRules.NextReview(threshold, score, 15, 150);
        Check(next >= threshold && next <= 150, "A review became unreachable.");
    }
}
Check(RelationshipRules.NextReview(120, 150, 1, 150) == 150,
    "Lover approval at the maximum must not block marriage.");
Check(RelationshipRules.NextReview(120, 149, int.MaxValue, 150) == 150,
    "Denied-review arithmetic overflowed.");
Check(RelationshipRules.IncrementCount(int.MaxValue) == int.MaxValue,
    "Interaction/rejection counters wrapped around.");
foreach (int failures in Enumerable.Range(0, 1000))
    Check(RelationshipRules.RetryDelay(failures) >= 5 && RelationshipRules.RetryDelay(failures) <= 300,
        "Word-cloud retry delay escaped its bounds.");

// A reload, disable/re-enable, or second reset must invalidate old owners.
var gate = new AsyncWorkGate();
object oldRequest = gate.Begin();
Throws<InvalidOperationException>(() => gate.Begin(), "Overlapping request was accepted.");
gate.Reset();
object newRequest = gate.Begin();
Check(!gate.Complete(oldRequest) && gate.IsBusy, "Old completion released the new request.");
Check(!gate.Complete(new object()) && gate.IsBusy, "An unrelated request released the gate.");
Check(gate.Complete(newRequest) && !gate.IsBusy, "Current request did not release its gate.");
Check(!gate.Complete(newRequest), "A completed request still owned the gate.");
for (int i = 0; i < 100; i++)
{
    object pending = gate.Begin();
    gate.Reset();
    Check(!gate.Complete(pending) && !gate.IsBusy, "Reset request remained live.");
}

var history = new List<TestDialog>
{
    new(false, "Earlier conversation"), new(true, "marker"),
    new(false, "Current conversation"), new(false, "Current response")
};
List<TestDialog> Snapshot() => RelationshipRules.SnapshotCurrentConversation(history,
    entry => entry.IsMarker, entry => new TestDialog(entry.IsMarker, entry.Text));
var snapshot = Snapshot();
Check(snapshot.Select(entry => entry.Text).SequenceEqual(new[] { "Current conversation", "Current response" }),
    "Sentiment snapshot included prior conversations or the marker.");
history[2].Text = "Edited after conversation";
history.Add(new(false, "Later conversation"));
Check(snapshot.Count == 2 && snapshot[0].Text == "Current conversation", "Snapshot shared mutable history.");
history.Clear();
Check(Snapshot().Count == 0, "Empty history produced context.");
history.Add(new(false, "No marker fallback"));
Check(Snapshot().Single().Text == "No marker fallback", "History without a marker was dropped.");
history.Add(new(true, "marker"));
Check(Snapshot().Count == 0, "An empty current conversation included old history.");
history.Add(new(false, "Older current"));
history.Add(new(true, "last marker"));
history.Add(new(false, "Newest current"));
Check(Snapshot().Single().Text == "Newest current", "Snapshot did not use the last marker.");

PairRelationshipData Pair(DynamicRelationshipStage stage = DynamicRelationshipStage.Friend) => new()
{
    firstNpc = "Aldric", secondNpc = "custom:Test NPC", stage = stage,
    score = 150, nextReviewScore = 151
};
foreach (var stage in new[] { DynamicRelationshipStage.Acquaintance, DynamicRelationshipStage.Friend,
    DynamicRelationshipStage.Lover })
{
    var pair = Pair(stage);
    pair.Normalize(-100, 150);
    Check(pair.nextReviewScore == 150, "Old unreachable review score was not repaired.");
    pair.tierLocked = true;
    pair.nextReviewScore = 151;
    pair.Normalize(-100, 150);
    Check(pair.tierLocked && pair.nextReviewScore == 151, "Tier lock was altered by normalization.");
    pair.tierLocked = false;
    pair.promotionCeilingLocked = true;
    pair.Normalize(-100, 150);
    Check(pair.nextReviewScore == 151, "Promotion ceiling sentinel was lost.");
}
var married = Pair(DynamicRelationshipStage.Married);
married.Normalize(-100, 150);
Check(married.nextReviewScore == 151, "Terminal marriage review sentinel was lost.");
var stranger = Pair(DynamicRelationshipStage.Stranger);
stranger.nextReviewScore = 0;
stranger.score = int.MinValue;
stranger.marriageProposalPending = true;
stranger.Normalize(-100, 150);
Check(stranger.nextReviewScore == 0 && stranger.score == -100 && !stranger.marriageProposalPending,
    "Stranger normalization changed its zero boundary or retained a proposal.");

var reversed = new PairRelationshipData
{
    firstNpc = "Z", secondNpc = "A", originalFirstCustomName = "carpenter", originalSecondCustomName = "client",
    firstLoverRejections = 2, secondLoverRejections = 1, firstMarriageRejections = 4, secondMarriageRejections = 3,
    firstDisplayName = "Z", secondDisplayName = "A", firstMarriageTitle = "wife", secondMarriageTitle = "husband"
};
reversed.Normalize(-100, 150);
Check(reversed.Id == "A\nZ" && reversed.originalFirstCustomName == "client"
    && reversed.originalSecondCustomName == "carpenter" && reversed.firstLoverRejections == 1
    && reversed.secondLoverRejections == 2 && reversed.firstMarriageRejections == 3
    && reversed.secondMarriageRejections == 4 && reversed.firstDisplayName == "A"
    && reversed.firstMarriageTitle == "husband", "Canonical ordering broke directional data.");
var save = new SaveRelationshipData
{
    runId = "test-run", playerName = " Test Player ", startingRelationshipsInitialized = true,
    pairs = new() { null!, Pair(), Pair(), new() { firstNpc = "A", secondNpc = "A" } },
    initializedNpcIds = new() { "Aldric", "Aldric", "", null! },
    disabledDynamicNpcIds = new() { "Aldric", "Aldric", null! },
    RuntimeSourcePath = "private-test-path", RuntimeRecoveredFromBackup = true
};
save.Normalize(-100, 150);
Check(save.pairs.Count == 1 && save.initializedNpcIds.Count == 1 && save.disabledDynamicNpcIds.Count == 1,
    "Invalid or duplicate save entries were retained.");
Check(save.playerName == "Test Player", "Player-name normalization failed.");
save.pairs[0].RuntimeRevision = 42;
save.pairs[0].RuntimeKnowledgeRetryAt = 100;
string serialized = JsonConvert.SerializeObject(save);
Check(!serialized.Contains("Runtime") && !serialized.Contains("private-test-path"),
    "Runtime caches or retry state leaked into save JSON.");
var roundTrip = JsonConvert.DeserializeObject<SaveRelationshipData>(serialized)!;
roundTrip.Normalize(-100, 150);
Check(roundTrip.runId == save.runId && roundTrip.disabledDynamicNpcIds.Contains("Aldric")
    && roundTrip.pairs[0].firstNpc == "Aldric" && roundTrip.pairs[0].secondNpc == "custom:Test NPC",
    "Save round-trip lost stable custom identity or per-NPC exclusions.");
var empty = new SaveRelationshipData { startingRelationshipsInitialized = true };
empty.Normalize(-100, 150);
Check(!empty.startingRelationshipsInitialized, "Legacy empty initialization was not repaired.");
empty.startingRelationshipsInitialized = true;
empty.initializedNpcIds.Add("Aldric");
empty.Normalize(-100, 150);
Check(empty.startingRelationshipsInitialized, "An intentionally empty policy was reset.");
Throws<NotSupportedException>(() => new SaveRelationshipData { schemaVersion = 99 }.Normalize(-100, 150),
    "Future save schema was silently downgraded.");
Throws<InvalidDataException>(() => new PairRelationshipData { stage = (DynamicRelationshipStage)99 }.Normalize(-100, 150),
    "Invalid tiers were silently applied.");
var defaults = new DefaultRelationshipSettings
{
    npcs = new() { null!, new() { id = " Aldric ", disabledWith = new() { "Rosalyn", "rosalyn", "", null! } },
        new() { id = "Aldric" }, new() { id = " " } }
};
defaults.Normalize();
Check(defaults.npcs.Count == 1 && defaults.npcs[0].disabledWith.Count == 1,
    "Default-policy normalization retained invalid/duplicate entries.");

// All filesystem checks use a new, explicitly scoped temporary directory.
string temp = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "DynamicRelationshipsTests-" + Guid.NewGuid().ToString("N")));
Directory.CreateDirectory(temp);
try
{
    string path = Path.Combine(temp, "run.json");
    AtomicJsonFile.Write(path, "first", false);
    Check(File.ReadAllText(path) == "first" && !File.Exists(path + ".bak"), "Initial atomic write failed.");
    AtomicJsonFile.Write(path, "second", false);
    Check(File.ReadAllText(path) == "second" && File.ReadAllText(path + ".bak") == "first",
        "Atomic replacement did not keep the previous save.");
    File.WriteAllText(path, "corrupt-primary");
    AtomicJsonFile.Write(path, "recovered-and-updated", true);
    Check(File.ReadAllText(path + ".bak") == "first", "Recovery overwrote the good backup with corruption.");
    Check(Directory.GetFiles(temp, "*.unreadable-*.bak").Select(File.ReadAllText).Single() == "corrupt-primary",
        "Recovery did not retain the corrupt input for inspection.");
    string blocked = Path.Combine(temp, "directory-not-file");
    Directory.CreateDirectory(blocked);
    Throws<IOException>(() => AtomicJsonFile.Write(blocked, "cannot replace directory", false),
        "Invalid destination did not fail.");
    Check(!Directory.GetFiles(temp).Any(file => file.Contains(".tmp-")), "Temporary writes leaked after failure.");
}
finally
{
    string tempRoot = Path.GetFullPath(Path.GetTempPath());
    if (temp.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)
        && Path.GetFileName(temp).StartsWith("DynamicRelationshipsTests-", StringComparison.Ordinal))
        Directory.Delete(temp, recursive: true);
}

// Inspect the built plugin and installed game without instantiating Unity.
string pluginRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));
string gameRoot = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.GetFullPath(Path.Combine(pluginRoot, "../.."));
using var plugin = ModuleDefinition.ReadModule(Path.Combine(pluginRoot, "bin/Release/netstandard2.1/DynamicNPCRelationships.dll"));
using var game = ModuleDefinition.ReadModule(Path.Combine(gameRoot, "Silverpine_Data/Managed/Assembly-CSharp.dll"));
var pluginType = plugin.GetType("DynamicNPCRelationships.Plugin");
Check(!plugin.AssemblyReferences.Any(reference => reference.Name == "RuntimeNPCEditor"), "Editor became a hard dependency.");
Check(pluginType.CustomAttributes.Any(attribute => attribute.AttributeType.FullName == "BepInEx.BepInDependency"
    && attribute.ConstructorArguments.Count > 0
    && (string)attribute.ConstructorArguments[0].Value == "Saelac.Silverpine.ModdingTools"),
    "Modding Tools hard dependency is missing.");
var expectedMethods = new Dictionary<string, int>
{
    ["TryGetRelationshipInfo"] = 18, ["SetDynamicRelationshipState"] = 5,
    ["TryGetTierLockInfo"] = 3, ["TryGetPromotionLockInfo"] = 6,
    ["SetDynamicSystemEnabledForCurrentSave"] = 1, ["AddRelationshipScore"] = 4,
    ["GenerateNpcToPlayerProposalAsync"] = 2, ["ClassifyPlayerProposalResponseAsync"] = 3,
    ["TryPresentAndClassifyNpcToPlayerProposal"] = 3
};
foreach (var expected in expectedMethods)
    Check(pluginType.Methods.Any(method => method.Name == expected.Key && method.IsPublic && method.IsStatic
        && method.Parameters.Count == expected.Value), "Public API changed: " + expected.Key);
Check(pluginType.Events.Count == 3, "Player-proposal events changed.");
int patchCount = 0;
foreach (var type in plugin.Types)
{
    foreach (var attribute in type.CustomAttributes.Where(attribute => attribute.AttributeType.FullName == "HarmonyLib.HarmonyPatch"))
    {
        if (attribute.ConstructorArguments.Count != 2) continue;
        var targetType = (TypeReference)attribute.ConstructorArguments[0].Value;
        string targetMethod = (string)attribute.ConstructorArguments[1].Value;
        var targets = game.GetType(targetType.FullName)?.Methods.Where(method => method.Name == targetMethod).ToList();
        Check(targets?.Count == 1,
            "Harmony target is missing: " + targetType.Name + "." + targetMethod);
        foreach (var patch in type.Methods.Where(method => method.CustomAttributes.Any(attribute =>
            attribute.AttributeType.FullName is "HarmonyLib.HarmonyPrefix" or "HarmonyLib.HarmonyPostfix")))
        {
            foreach (var parameter in patch.Parameters)
            {
                if (parameter.Name.StartsWith("___", StringComparison.Ordinal))
                    Check(game.GetType(targetType.FullName).Fields.Any(field => field.Name == parameter.Name[3..]),
                        "Harmony field injection is missing: " + parameter.Name);
                else if (!parameter.Name.StartsWith("__", StringComparison.Ordinal))
                    Check(targets![0].Parameters.Any(target => target.Name == parameter.Name),
                        "Harmony argument injection is missing: " + parameter.Name);
            }
        }
        patchCount++;
    }
}
Check(patchCount == 9, "Expected nine verified game patches including enemy prompts.");
IEnumerable<MethodReference> Calls(string name) => pluginType.Methods.Single(method => method.Name == name)
    .Body.Instructions.Select(instruction => instruction.Operand).OfType<MethodReference>();
Check(Calls("TryQueueNextPromotion").First().Name == "get_pluginEnabled", "Promotion queue lost its enabled guard.");
Check(Calls("GenerateNextWorldKnowledgeWordCloudAsync").Any(), "Knowledge worker is missing.");
Check(Calls("FindPair").Any(call => call.Name == "TryGetValue")
    && !Calls("FindPair").Any(call => call.Name == "FirstOrDefault"), "Pair lookup regressed to a full scan.");
Check(Calls("TryResolvePair").Any(call => call.Name == "TryGetValue")
    && !Calls("TryResolvePair").Any(call => call.Name == "GetEnumerator"), "NPC lookup regressed to a full roster scan.");
Check(Calls("CaptureConversation").Any(call => call.Name == "SnapshotCurrentConversation"),
    "Conversation capture bypassed the tested snapshot rule.");
Check(!Calls("SaveDatabase").Any(call => call.DeclaringType.Namespace == "System.IO"),
    "A normal relationship mutation started writing to disk.");
Check(Calls("SaveRunData").Any(call => call.DeclaringType.Name == "AtomicJsonFile"), "Run saves bypassed atomic persistence.");
Check(Calls("AddInteraction").Any(call => call.Name == "ClampScore"), "Scoring bypassed overflow-safe clamping.");
foreach (string method in new[] { "PrepareSharedConversationAssessment", "AddInteraction", "BeginDynamicTracking" })
    Check(Calls(method).Any(call => call.Name == "get_acquaintanceThreshold")
        && Calls(method).Any(call => call.Name == "ClampScore"),
        "Enrollment bypassed the configured baseline/bounds: " + method);
Check(Calls("MigrateLegacyDatabase").Count(call => call.Name == "Normalize") == 2,
    "Legacy primary and backup are not both validated before accepting them.");
var decay = pluginType.Methods.Single(method => method.Name == "ApplyDailyScoreDecrease").Body.Instructions;
int dayGuard = decay.ToList().FindIndex(instruction => instruction.Operand is FieldReference field && field.Name == "lastProcessedDay");
int pairScan = decay.ToList().FindIndex(instruction => instruction.Operand is MethodReference method && method.Name == "GetEnumerator");
Check(dayGuard >= 0 && dayGuard < pairScan, "Daily decay scans pairs before checking whether the day changed.");
var closureMethods = pluginType.NestedTypes.SelectMany(type => type.Methods).Where(method => method.HasBody);
Check(closureMethods.Any(method => method.Name.StartsWith("<AppendPublicWorldRelationshipKnowledge>", StringComparison.Ordinal)
    && method.Body.Instructions.Any(instruction => instruction.Operand is FieldReference field && field.Name == "suspended")),
    "Public world-knowledge filter lost its suspension check.");
Check(pluginType.NestedTypes.Where(type => type.Name.StartsWith("<ReviewPromotionAsync>", StringComparison.Ordinal))
    .SelectMany(type => type.Methods).Where(method => method.HasBody).SelectMany(method => method.Body.Instructions)
    .Any(instruction => instruction.Operand is MethodReference method && method.DeclaringType.Name == "AsyncWorkGate" && method.Name == "Complete"),
    "Promotion cleanup bypasses ownership-aware completion.");
var debug = plugin.Assembly.CustomAttributes.FirstOrDefault(attribute => attribute.AttributeType.FullName == "System.Diagnostics.DebuggableAttribute");
Check(debug == null || (((int)debug.ConstructorArguments[0].Value & 256) == 0), "Release optimization is disabled.");
Console.WriteLine($"PASS: {checks} regression checks; {patchCount} game patch targets verified. No live gameplay or LLM calls performed.");

sealed class TestDialog(bool isMarker, string text)
{
    public bool IsMarker = isMarker;
    public string Text = text;
}

// Only the enum is needed by the linked data models; no fake game behavior.
public enum NPCRelationship { Stranger = 0, Acquaintance = 1, Friend = 2, Beloved_Sister = 3 }
