#nullable enable
using System;
using System.IO;

namespace DynamicNPCRelationships;

internal static class AtomicJsonFile
{
    internal static void Write(string path, string contents, bool recoveredFromBackup)
    {
        string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            File.WriteAllText(temporary, contents);
            if (File.Exists(path))
            {
                // Do not replace the last good .bak with the corrupt primary
                // from which we just recovered. Retain both for recovery.
                string backup = recoveredFromBackup
                    ? path + ".unreadable-" + Guid.NewGuid().ToString("N") + ".bak"
                    : path + ".bak";
                File.Replace(temporary, path, backup, ignoreMetadataErrors: true);
            }
            else
                File.Move(temporary, path);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
