using Nwn.Authoring.Documents.Native;
using SWLOR.Toolset.Domain.GameData.Resources;

namespace SWLOR.Toolset.Services.TestModule;

internal sealed record TestModuleAssets(IReadOnlyList<string> Haks, string? Tlk)
{
    public static TestModuleAssets Load(string moduleRoot)
    {
        var ifo = IfoDocument.Load(Path.Combine(moduleRoot, "ifo", "module.ifo.json"));
        return new TestModuleAssets(ifo.HakNames.ToArray(), ifo.CustomTlk);
    }

    public string? Missing(NwnIniProfile profile)
    {
        var missing = profile.ResolveHakLayers(Haks).MissingHakNames;
        var files = missing.Select(name => name + ".hak").ToList();
        if (!string.IsNullOrWhiteSpace(Tlk) && profile.FindTlkPath(Tlk) == null)
            files.Add(Tlk + ".tlk");
        if (files.Count == 0) return null;
        return string.Join(", ", files.Take(3)) + (files.Count > 3 ? $" and {files.Count - 3} more" : "");
    }

    public string? ServerError(string folder)
    {
        var missing = Missing(new NwnIniProfile("", Path.Combine(folder, "hak"), Path.Combine(folder, "tlk"), null));
        return missing == null ? null : $"Missing server content in {folder}: {missing}. Run Setup, then Test Module from the checkout.";
    }

    public string? ClientError(string folder, NwnIniProfile profile)
    {
        var home = Path.GetDirectoryName(profile.IniPath)!;
        var missing = Missing(profile with
        {
            HakDirectory = profile.HakDirectory ?? Path.Combine(home, "hak"),
            TlkDirectory = profile.TlkDirectory ?? Path.Combine(home, "tlk")
        });
        if (missing == null) return null;

        return $"The game client needs {missing}. Close NWN. In [Alias] in {profile.IniPath}, set these paths " +
               $"or copy the files to your profile's hak and tlk folders. Then retry Test Module.\n" +
               $"HAK={Path.Combine(folder, "hak")}\nTLK={Path.Combine(folder, "tlk")}";
    }
}
