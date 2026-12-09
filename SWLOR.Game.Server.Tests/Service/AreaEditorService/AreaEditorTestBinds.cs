using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

/// <summary>Reads the bind values the Area Editor's pictures are drawn from.</summary>
internal static class AreaEditorTestBinds
{
    public static readonly (int, int, int, int) Clear = (0, 0, 0, 0);

    /// <summary>The texts of an array bind.</summary>
    public static List<string> Texts(IReadOnlyDictionary<string, string> binds, string name)
    {
        return JArray.Parse(binds[name]).Select(value => (string)value!).ToList();
    }

    /// <summary>The true and false values of an array bind.</summary>
    public static List<bool> Flags(IReadOnlyDictionary<string, string> binds, string name)
    {
        return JArray.Parse(binds[name]).Select(value => (bool)value).ToList();
    }

    /// <summary>The colours of an array bind, as red, green, blue and alpha.</summary>
    public static List<(int, int, int, int)> Colors(IReadOnlyDictionary<string, string> binds, string name)
    {
        return JArray.Parse(binds[name])
            .Select(value => ((int)value["r"]!, (int)value["g"]!, (int)value["b"]!, (int)value["a"]!))
            .ToList();
    }

    /// <summary>The names of every bind a layout reads.</summary>
    public static HashSet<string> NamesIn(string layout)
    {
        return Regex.Matches(layout, "\"bind\":\"([^\"]+)\"").Select(match => match.Groups[1].Value).ToHashSet();
    }
}
