using Nwn.Authoring.Areas.Creation;
using Nwn.Authoring.Documents.Native;
using Nwn.Authoring.Documents.NimGff;
using Nwn.Authoring.Editing;
using Nwn.Formats.Io;
using Nwn.Formats.Resources;
using SWLOR.NWN.Formats.Common;

namespace SWLOR.Toolset.Domain.Workspace;

/// <summary>
/// Copies an existing area's ARE, GIT and GIC under a new resref and registers it in module.ifo,
/// the way the new-area wizard registers a blank one. The GIT and GIC are copied byte for byte;
/// the ARE is re-encoded through the round-trip-exact codec with only ResRef, Tag and Name changed.
/// </summary>
public static class AreaDuplicator
{
    /// <summary>Validates a new area resref: lowercase a-z, 0-9 and underscore, 1-16 characters, not used by any area.</summary>
    public static bool TryValidateResRef(ModuleWorkspace workspace, string? resRef, out string error)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        var value = resRef ?? string.Empty;
        if (!ResourceReferenceRules.IsCanonical(value))
        {
            error = $"ResRef must be 1-{ResourceReferenceRules.MaxLength} characters: lowercase letters, digits and underscore only.";
            return false;
        }

        if (AreaResRefIsTaken(workspace, value))
        {
            error = $"An area named '{value}' already exists.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>True when any area file or module.ifo registration already uses <paramref name="resRef"/>.</summary>
    public static bool AreaResRefIsTaken(ModuleWorkspace workspace, string resRef)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (Paths(workspace, resRef).Any(File.Exists))
            return true;

        var ifoPath = IfoPath(workspace);
        if (!File.Exists(ifoPath))
            return false;

        try
        {
            var ifo = new IfoDocument(new NimGffDocumentCodec().Decode(File.ReadAllBytes(ifoPath)));
            return ifo.AreaResRefs.Contains(resRef, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Duplicates <paramref name="sourceResRef"/> as <paramref name="newResRef"/>. Nothing is written
    /// when validation or reading fails; a failure while writing removes the files already created.
    /// </summary>
    public static bool TryDuplicate(
        ModuleWorkspace workspace,
        string sourceResRef,
        string newResRef,
        string newName,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        error = string.Empty;
        var resRef = (newResRef ?? string.Empty).Trim().ToLowerInvariant();
        if (!TryValidateResRef(workspace, resRef, out error))
            return false;

        var created = new List<string>();
        try
        {
            using var moduleLease = ModuleWriteLock.Acquire(workspace.ModuleRoot);
            using var ifoLease = ModuleIfoUpdateLock.Acquire(workspace.ModuleRoot);

            // Re-check under the lock: another toolset window may have taken the name meanwhile.
            if (!TryValidateResRef(workspace, resRef, out error))
                return false;

            var source = Paths(workspace, sourceResRef);
            var missing = source.FirstOrDefault(path => !File.Exists(path));
            if (missing != null)
            {
                error = $"The source area is missing '{Path.GetFileName(missing)}'.";
                return false;
            }

            var ifoPath = IfoPath(workspace);
            if (!File.Exists(ifoPath))
            {
                error = "module.ifo was not found; cannot register the new area.";
                return false;
            }

            var codec = new NimGffDocumentCodec();
            var ifoBaseline = File.ReadAllBytes(ifoPath);
            var areBytes = File.ReadAllBytes(source[0]);
            var are = new AreDocument(codec.Decode(areBytes));
            if (!string.Equals(are.Document.DataType, "ARE ", StringComparison.Ordinal))
            {
                error = $"'{Path.GetFileName(source[0])}' contains GFF type '{are.Document.DataType}', expected 'ARE '.";
                return false;
            }

            var ifo = new IfoDocument(codec.Decode(ifoBaseline));
            using (EditScope.EnterConstruction())
            {
                are.Fields.SetString("ResRef", GffFieldType.ResRef, resRef);
                are.Tag = resRef;
                are.Name.Text = string.IsNullOrWhiteSpace(newName) ? resRef : newName.Trim();
                AreaTemplateFactory.AddAreaToModule(ifo, resRef);
            }

            var destination = Paths(workspace, resRef);
            var contents = new[]
            {
                codec.Encode(are.Document),
                File.ReadAllBytes(source[1]),
                File.ReadAllBytes(source[2])
            };

            for (var index = 0; index < destination.Length; index++)
            {
                WriteNew(destination[index], contents[index]);
                created.Add(destination[index]);
            }

            if (!File.ReadAllBytes(ifoPath).AsSpan().SequenceEqual(ifoBaseline))
                throw new IOException("module.ifo changed while the area was being duplicated. Try again.");

            WriteReplace(ifoPath, codec.Encode(ifo.Document));
            return true;
        }
        catch (Exception exception)
        {
            foreach (var path in created)
            {
                try { File.Delete(path); }
                catch (Exception) { /* Best effort: a leftover file is reported by the next attempt as taken. */ }
            }

            error = $"Failed to duplicate area '{sourceResRef}' as '{resRef}': {exception.Message}";
            return false;
        }
    }

    private static string[] Paths(ModuleWorkspace workspace, string resRef) => new[]
    {
        workspace.GetResourcePath(ResourceType.Area, resRef),
        Path.Combine(workspace.ModuleRoot, "git", resRef + ".git.json"),
        Path.Combine(workspace.ModuleRoot, "gic", resRef + ".gic.json")
    };

    private static string IfoPath(ModuleWorkspace workspace) =>
        Path.Combine(workspace.ModuleRoot, "ifo", "module.ifo.json");

    private static void WriteNew(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static void WriteReplace(string path, byte[] bytes)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
