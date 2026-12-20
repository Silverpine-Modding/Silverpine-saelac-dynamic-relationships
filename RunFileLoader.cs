#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace DynamicNPCRelationships;

// Loading is read-only. A backup belongs to its primary path, even when that
// primary was renamed or is missing; it is never another active run file.
internal static class RunFileLoader
{
    internal static ICollection<SaveRelationshipData> Load(
        string directory, int minimum, int maximum, HashSet<string> unreadable,
        Action<string> warn, Action<string> error)
        => LoadForRun(directory, minimum, maximum, unreadable, warn, error, null);

    internal static ICollection<SaveRelationshipData> LoadForRun(
        string directory, int minimum, int maximum, HashSet<string> unreadable,
        Action<string> warn, Action<string> error, string? runId, bool includeOtherRuns = false)
    {
        string? filter = includeOtherRuns ? null : runId;
        HashSet<string> unsupported = new(StringComparer.Ordinal);
        Dictionary<string, SaveRelationshipData> loaded = new(StringComparer.Ordinal);
        string[] files;
        try
        {
            files = Directory.GetFiles(directory, "*", SearchOption.TopDirectoryOnly);
        }
        catch (DirectoryNotFoundException)
        {
            return loaded.Values;
        }

        // During ordinary play, inspect runId before deserializing thousands of
        // pairs. The combined legacy migration still needs the full inventory.
        JsonSerializer serializer = JsonSerializer.CreateDefault();
        HashSet<string> primaries = new(
            files.Where(path => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)),
            StringComparer.OrdinalIgnoreCase);
        HashSet<string> duplicates = new(StringComparer.Ordinal);
        foreach (string path in primaries.OrderBy(path => path, StringComparer.Ordinal))
        {
            SaveRelationshipData? save = Read(path, fromBackup: false, out bool differentRun);
            if (differentRun)
                continue;
            if (save == null && !unreadable.Contains(Path.GetFullPath(path)))
            {
                if (File.Exists(path + ".bak"))
                    save = Read(path, fromBackup: true, out _);
                if (save == null)
                    unreadable.Add(Path.GetFullPath(path));
            }
            if (save == null)
                continue;
            if (loaded.TryGetValue(save.runId, out var previous))
            {
                duplicates.Add(save.runId);
                if (!IsNewer(save, previous))
                    continue;
            }
            loaded[save.runId] = save;
        }

        // Old .json.bak files can remain after a player-name migration. Only
        // use an orphan if no readable primary (or its own backup) supplied
        // that run. Copying an old backup must not roll back an active save.
        HashSet<string> activeRunIds = new(loaded.Keys, StringComparer.Ordinal);
        foreach (string backup in files.Where(path => path.EndsWith(".json.bak",
                     StringComparison.OrdinalIgnoreCase)).OrderBy(path => path, StringComparer.Ordinal))
        {
            if (filter != null && activeRunIds.Contains(filter))
                break;
            string path = backup.Substring(0, backup.Length - ".bak".Length);
            if (primaries.Contains(path))
                continue;
            SaveRelationshipData? save = Read(path, fromBackup: true, out _);
            if (save == null || activeRunIds.Contains(save.runId))
                continue;
            if (!loaded.TryGetValue(save.runId, out var previous)
                || IsNewer(save, previous))
                loaded[save.runId] = save;
        }

        // Never resurrect an older duplicate, renamed backup or legacy entry
        // over an active run written by a newer plugin.
        if (runId != null && unsupported.Contains(runId))
            throw new NotSupportedException("Relationship run " + runId + " requires a newer plugin.");
        foreach (string id in unsupported)
            loaded.Remove(id);
        foreach (SaveRelationshipData save in loaded.Values)
        {
            string source = save.RuntimeSourcePath + (save.RuntimeRecoveredFromBackup ? ".bak" : "");
            if (duplicates.Contains(save.runId))
                warn("Found duplicate relationship files for " + save.runId + ". Selected: " + source);
            if (save.RuntimeRecoveredFromBackup)
                warn("Recovered dynamic relationship run data from " + source + ".");
        }
        return loaded.Values;

        SaveRelationshipData? Read(string path, bool fromBackup, out bool differentRun)
        {
            differentRun = false;
            string source = fromBackup ? path + ".bak" : path;
            SaveRelationshipData? save = null;
            try
            {
                using StreamReader stream = File.OpenText(source);
                if (filter != null)
                {
                    string? id = ReadRunId(stream);
                    if (!string.IsNullOrWhiteSpace(id) && !string.Equals(filter, id, StringComparison.Ordinal))
                    {
                        // A file for another run is never a valid write destination.
                        differentRun = true;
                        unreadable.Add(Path.GetFullPath(path));
                        return null;
                    }
                    stream.DiscardBufferedData();
                    stream.BaseStream.Seek(0, SeekOrigin.Begin);
                    if (stream.Peek() == '\uFEFF')
                        stream.Read();
                }
                using JsonTextReader reader = new(stream);
                save = serializer.Deserialize<SaveRelationshipData>(reader)
                    ?? throw new InvalidDataException("The relationship run is null.");
                while (reader.Read())
                    if (reader.TokenType != JsonToken.Comment)
                        throw new InvalidDataException("Unexpected data after relationship run.");
                save.Normalize(minimum, maximum);
                if (string.IsNullOrWhiteSpace(save.runId))
                    throw new InvalidDataException("The relationship run ID is missing.");
                if (filter != null && !string.Equals(filter, save.runId, StringComparison.Ordinal))
                    throw new InvalidDataException("The relationship run ID is inconsistent.");
                save.RuntimeSourcePath = path;
                save.RuntimeRecoveredFromBackup = fromBackup;
                save.RuntimeSourceWriteTimeUtc = File.GetLastWriteTimeUtc(source);
                return save;
            }
            catch (Exception exception)
            {
                if (exception is NotSupportedException && save != null && !string.IsNullOrWhiteSpace(save.runId))
                    unsupported.Add(save.runId);
                if (fromBackup || exception is NotSupportedException)
                    unreadable.Add(Path.GetFullPath(path));
                error("Could not load dynamic relationship run file " + source + ": " + exception);
                return null;
            }
        }
    }

    private static string? ReadRunId(TextReader stream)
    {
        using JsonTextReader reader = new(stream) { CloseInput = false, DateParseHandling = DateParseHandling.None };
        while (reader.Read())
        {
            if (reader.Depth != 1 || reader.TokenType != JsonToken.PropertyName)
                continue;
            if (string.Equals(reader.Value as string, "runId", StringComparison.OrdinalIgnoreCase))
                return reader.ReadAsString();
            reader.Skip();
        }
        return null;
    }

    private static bool IsNewer(SaveRelationshipData candidate, SaveRelationshipData previous) =>
        candidate.RuntimeRecoveredFromBackup != previous.RuntimeRecoveredFromBackup
            ? !candidate.RuntimeRecoveredFromBackup
            : candidate.RuntimeSourceWriteTimeUtc > previous.RuntimeSourceWriteTimeUtc;
}
