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
Check(RelationshipRules.ReadDecision("Yes!") && !RelationshipRules.ReadDecision(" no. "),
    "Plain yes/no model answers should be recognized.");
Check(!RelationshipRules.ReadDecision("""{"answer":"no","reasoning":"It might sound like yes"}"""),
    "Reasoning overrode a no answer.");
Check(RelationshipRules.ReadDecision("```json\n{\"answer\":\"YES\",\"reasoning\":\"no\"}\n```"),
    "Fenced model answer was not recognized.");
foreach (string unclear in new[] { "", "yes/no", "maybe", "I did not say yes", "{\"reasoning\":\"no\"}", "{\"answer\":null}" })
    Throws<InvalidDataException>(() => RelationshipRules.ReadDecision(unclear),
        "A missing or unclear decision counted as approval/rejection.");
Throws<JsonReaderException>(() => RelationshipRules.ReadDecision("{\"answer\":\"yes\",\"answer\":\"no\"}"),
    "Duplicate conflicting answer was accepted.");
Throws<InvalidDataException>(() => RelationshipRules.ReadDecision("""{"answer":"yes","Answer":"no"}"""),
    "Conflicting case-variant answers were accepted.");
var memories = Enumerable.Range(0, 25).Select(_ => new object()).ToList();
object previousMemory = memories[^1];
Check(RelationshipRules.FirstNewMemory(memories, previousMemory) == 25,
    "An aborted delivery counted an existing rumor.");
memories.RemoveAt(0);
memories.Add(new object());
Check(RelationshipRules.FirstNewMemory(memories, previousMemory) == 24,
    "A full native memory list hid a successful delivery.");
memories.Add(new object());
Check(RelationshipRules.FirstNewMemory(memories, previousMemory) == 24
    && RelationshipRules.FirstNewMemory(memories, null) == 0
    && RelationshipRules.FirstNewMemory(memories, new object()) == memories.Count,
    "Rumor detection mishandled a reaction, an empty history or a replaced list.");
Check(RelationshipRules.IsRumorDelivery("A told B: \"News\".", "A", "B", "News")
    && RelationshipRules.IsRumorDelivery("A told B: \"News\" again.", "A", "B", "News")
    && !RelationshipRules.IsRumorDelivery("A told B: \"News\".", "B", "A", "News")
    && !RelationshipRules.IsRumorDelivery("A told B: \"News\".", "A", "B", "Old")
    && !RelationshipRules.IsRumorDelivery("After hearing the rumor from A, B reacted.", "A", "B", "News"),
    "Rumor detection missed a repeat or credited different content.");
string strangerLore = "A: B doesn't know anyone called A.";
string unrelatedLore = "AA: B doesn't know anyone called AA.";
Check(RelationshipRules.CorrectEnemyLore(unrelatedLore + "\n" + strangerLore, "B", "A")
    == unrelatedLore + "\nA: A is the enemy of B.", "Enemy correction did not preserve unrelated lore.");
Check(RelationshipRules.CorrectEnemyLore("A note: " + strangerLore, "B", "A")
    == "A note: " + strangerLore, "Enemy correction changed authored text.");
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
    object pendingRequest = gate.Begin();
    gate.Reset();
    Check(!gate.Complete(pendingRequest) && !gate.IsBusy, "Reset request remained live.");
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
var pending = Pair(DynamicRelationshipStage.Lover);
pending.nextReviewScore = 135;
pending.score = 135;
pending.marriageProposalPending = true;
Check(!RelationshipRules.ClearInvalidProposal(pending, 120) && pending.marriageProposalPending,
    "Proposal at its retry boundary was removed.");
pending.score--;
Check(RelationshipRules.ClearInvalidProposal(pending, 120) && !pending.marriageProposalPending,
    "Proposal below the retry score survived.");
pending.score += 2;
Check(!RelationshipRules.ClearInvalidProposal(pending, 120) && !pending.marriageProposalPending,
    "A rumor raised the score and revived a stale proposal.");
pending.marriageProposalPending = true;
pending.tierLocked = true;
Check(RelationshipRules.ClearInvalidProposal(pending, 120), "Locked pair retained its pending proposal.");
pending.tierLocked = false;
pending.marriageProposalPending = true;
Check(RelationshipRules.ClearInvalidProposal(pending, 140), "Raised marriage threshold did not invalidate a proposal.");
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

    string runs = Directory.CreateDirectory(Path.Combine(temp, "runs")).FullName;
    var warnings = new List<string>();
    var errors = new List<string>();
    var unreadable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    ICollection<SaveRelationshipData> LoadRuns()
    {
        warnings.Clear();
        errors.Clear();
        unreadable.Clear();
        return RunFileLoader.Load(runs, -100, 150, unreadable, warnings.Add, errors.Add);
    }
    string Run(string id, string player) =>
        JsonConvert.SerializeObject(new SaveRelationshipData { runId = id, playerName = player });
    string current = Path.Combine(runs, "Player--run-id-hash.json");
    string legacy = Path.Combine(runs, "run-id-hash.json");
    File.WriteAllText(current, Run("run-id", "Current"));
    File.WriteAllText(current + ".bak", Run("run-id", "Previous"));
    File.WriteAllText(legacy + ".renamed.bak", Run("run-id", "Archived"));
    File.WriteAllText(legacy + ".bak", Run("run-id", "Old"));
    File.SetLastWriteTimeUtc(legacy + ".bak", File.GetLastWriteTimeUtc(current).AddDays(1));
    var selected = LoadRuns().Single();
    Check(selected.playerName == "Current" && !selected.RuntimeRecoveredFromBackup
        && selected.RuntimeSourcePath == current, "Renamed run was replaced by a leftover backup.");
    Check(warnings.Count == 0 && errors.Count == 0 && unreadable.Count == 0,
        "An old filename generated a missing-file, duplicate or recovery diagnostic.");
    Check(!File.Exists(legacy) && Directory.GetFiles(runs).Length == 4,
        "Loading migrated files changed the save directory.");

    string missing = Path.Combine(runs, "orphan.json");
    File.WriteAllText(missing + ".bak", Run("orphan", "Recovered"));
    var orphan = LoadRuns().Single(record => record.runId == "orphan");
    Check(orphan.RuntimeSourcePath == missing && orphan.RuntimeRecoveredFromBackup && !File.Exists(missing),
        "Backup-only run was lost or restored before a game save.");
    Check(errors.Count == 0 && warnings.Count == 1 && warnings[0].Contains(missing + ".bak"),
        "Backup-only recovery must log only the actual backup used.");
    AtomicJsonFile.Write(missing, JsonConvert.SerializeObject(orphan), orphan.RuntimeRecoveredFromBackup);
    Check(LoadRuns().Count == 2 && warnings.Count == 0 && errors.Count == 0
        && File.ReadAllText(missing + ".bak") == Run("orphan", "Recovered"),
        "After repair the loader repeated recovery or changed the backup.");

    string duplicate = Path.Combine(runs, "duplicate.json");
    File.WriteAllText(duplicate, Run("run-id", "Another"));
    File.SetLastWriteTimeUtc(duplicate, File.GetLastWriteTimeUtc(current).AddDays(-1));
    Check(LoadRuns().Single(record => record.runId == "run-id").playerName == "Current"
        && warnings.Count == 1 && warnings[0].EndsWith(current) && errors.Count == 0,
        "Duplicate warning failed to name the selected file.");
    File.SetLastWriteTimeUtc(duplicate, File.GetLastWriteTimeUtc(current).AddDays(1));
    Check(LoadRuns().Single(record => record.runId == "run-id").playerName == "Another"
        && warnings.Count == 1 && warnings[0].EndsWith(duplicate), "Newer primary was not selected.");

    string damaged = Path.Combine(runs, "damaged.json");
    File.WriteAllText(damaged, "not-json");
    File.WriteAllText(damaged + ".bak", Run("damaged", "Safe"));
    Check(LoadRuns().Single(record => record.runId == "damaged").RuntimeRecoveredFromBackup
        && errors.Count == 1 && errors[0].Contains(damaged) && warnings.Any(w => w.Contains(damaged + ".bak"))
        && !unreadable.Contains(damaged), "A genuine parse error was hidden or its valid backup was ignored.");
    File.WriteAllText(damaged, "{\"schemaVersion\":99,\"runId\":\"damaged\"}");
    Check(!LoadRuns().Any(record => record.runId == "damaged") && unreadable.Contains(damaged)
        && errors.Count == 1, "An unsupported primary was downgraded to its older backup.");

    var filtered = Directory.CreateDirectory(Path.Combine(temp, "filtered")).FullName;
    ICollection<SaveRelationshipData> LoadActive(string id)
    {
        unreadable.Clear();
        errors.Clear();
        warnings.Clear();
        return RunFileLoader.LoadForRun(filtered, -100, 150, unreadable, warnings.Add, errors.Add, id);
    }
    string active = Path.Combine(filtered, "active.json");
    string inactive = Path.Combine(filtered, "inactive.json");
    string orphanPath = Path.Combine(filtered, "old-active.json");
    File.WriteAllText(inactive, "{\"runId\":\"inactive\",\"pairs\": [bad]}");
    File.WriteAllText(orphanPath + ".bak", "obsolete-not-json");
    AtomicJsonFile.WriteRun(active, save);
    var loadedActive = LoadActive(save.runId).Single();
    Check(loadedActive.runId == save.runId && loadedActive.pairs.Count == 1
        && loadedActive.pairs[0].secondNpc == "custom:Test NPC" && errors.Count == 0 && warnings.Count == 0,
        "Active-run load parsed unrelated pair data or obsolete backups.");
    Check(!File.ReadAllText(active).Contains("Runtime") && File.ReadAllText(active).Contains("\n"),
        "Streamed JSON leaked transient state or lost formatting.");
    Check(unreadable.Contains(inactive) && !unreadable.Contains(active),
        "The save destination of another run was not protected.");
    File.WriteAllText(orphanPath + ".bak", Run("orphan", "OnlyBackup"));
    Check(LoadActive("orphan").Single().RuntimeRecoveredFromBackup && errors.Count == 0,
        "Filtering prevented orphan recovery.");
    Check(LoadActive("not-present").Count == 0 && errors.Count == 0 && warnings.Count == 0,
        "Filtering unexpectedly loaded a different run.");
    File.WriteAllText(active, "{\"pairs\":[],\"nested\":{\"runId\":\"wrong\"},\"runId\":\"active\"}",
        new System.Text.UTF8Encoding(true));
    Check(LoadActive("active").Single().runId == "active" && errors.Count == 0,
        "Streamed reader mishandled a BOM or nested/reordered metadata.");
    File.WriteAllText(active + ".bak", Run("active", "LastGood"));
    File.WriteAllText(active, "{\"runId\":\"active\",bad}");
    var repaired = LoadActive("active").Single();
    Check(repaired.RuntimeRecoveredFromBackup && repaired.playerName == "LastGood" && errors.Count == 1,
        "Active-run backup recovery did not validate the whole file.");
    AtomicJsonFile.WriteRun(active, repaired);
    Check(File.ReadAllText(active + ".bak") == Run("active", "LastGood")
        && !LoadActive("active").Single().RuntimeRecoveredFromBackup,
        "Streamed recovery clobbered the good backup.");
    File.WriteAllText(inactive, Run("active", "Primary"));
    File.WriteAllText(active, "corrupt");
    File.SetLastWriteTimeUtc(active + ".bak", DateTime.UtcNow.AddDays(1));
    Check(LoadActive("active").Single().playerName == "Primary",
        "A newer backup displaced a readable duplicate primary.");
    File.WriteAllText(active, """{"schemaVersion":99,"runId":"active"}""");
    Throws<NotSupportedException>(() => LoadActive("active"),
        "An older duplicate downgraded a newer relationship schema.");
    Throws<NotSupportedException>(() => RunFileLoader.LoadForRun(filtered, -100, 150, new(),
        warnings.Add, errors.Add, "active", includeOtherRuns: true),
        "Legacy migration could downgrade the active run.");
    Check(LoadActive("orphan").Single().playerName == "OnlyBackup",
        "A future schema blocked unrelated runs.");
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
Check(Calls("LoadPerRunFiles").Any(call => call.DeclaringType.Name == "RunFileLoader"),
    "Plugin bypassed the tested run loader.");
Check(!Calls("Awake").Any(call => call.Name == "LoadDatabase")
    && Calls("RefreshSaveIdentity").Any(call => call.Name == "LoadDatabase"),
    "Run files must be loaded on save binding, not menu startup.");
Check(Calls("SaveRunData").Any(call => call.Name == "WriteRun")
    && !Calls("SaveRunData").Any(call => call.Name == "Normalize" || call.Name == "SerializeObject"),
    "Saving must stream without rebuilding all pair lists.");
Check(Calls("AddInteraction").Any(call => call.Name == "ClearInvalidProposal")
    && Calls("ApplyDailyScoreDecrease").Any(call => call.Name == "InvalidatePromotion"),
    "Stale promotion eligibility not cleared.");
Check(Calls("SuspendPair").Any(call => call.Name == "InvalidatePromotion")
    && Calls("NotifyExternalRelationshipOverride").Any(call => call.Name == "SuspendPair")
    && pluginType.Methods.Single(m => m.Name == "SuspendPair").Body.Instructions
        .Any(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Stfld && i.Operand is FieldReference field
            && field.Name == "marriageProposalPending"),
    "External overrides left a pending proposal or review live.");
foreach (string name in new[] { "PrepareSharedConversationAssessment", "AddInteraction", "SetDynamicRelationshipState" })
    Check(Calls(name).Any(call => call.Name == "SuspendPair")
        && pluginType.Methods.Single(m => m.Name == name).Body.Instructions
            .Any(i => i.Operand is FieldReference field && field.Name == "nativeApplyPending"),
        "Managed pair changes must respect runtime overrides: " + name);
Check(Calls("AppendPublicWorldRelationshipKnowledge").Any(call => call.Name == "CorrectEnemyLore"),
    "Missing correction for native unknown-person lore.");
Check(plugin.GetType("DynamicNPCRelationships.RumorDeliveryPatch").Methods.Single(method => method.Name == "CaptureDelivery")
    .Body.Instructions.Any(i => i.Operand is MethodReference method && method.Name == "get_ShouldObserveRumors"),
    "Rumor patch lost its early disabled guard.");
Check(game.GetType("NeuralNPC").Fields.Any(f => f.Name == "thingsThatHappened"
    && f.FieldType.FullName == "System.Collections.Generic.List`1<NeuralNPC/AdvancedMemoryElement>"),
    "The native recipient memory list no longer matches the rumor observer.");
Check(plugin.GetType("DynamicNPCRelationships.RumorDeliveryPatch").Methods.Single(method => method.Name == "RecordDelivery")
    .Body.Instructions.Any(i => i.Operand is MethodReference method && method.Name == "IsRumorDelivery"),
    "Rumor delivery detection no longer checks the actual recipient memory.");
Check(Calls("NeedsRecognizableRunPath").Any(call => call.Name == "get_RuntimeRecoveredFromBackup"),
    "Recovered runs are not scheduled for repair at the next game save.");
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
