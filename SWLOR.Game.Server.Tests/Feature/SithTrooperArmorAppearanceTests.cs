using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// Neck 250 is the "rascal hat": a neck mesh with a wide-brimmed hat skinned to the head. The older Sith trooper,
/// elite, medic and conscript armors used it under their helmets, so those NPCs wore a black hat over the helmet.
/// They use neck 2, as the newer Sith Trooper armor (sith_tarmour) does.
/// </summary>
public class SithTrooperArmorAppearanceTests
{
    private const int RascalHatNeck = 250;
    private const int TrooperNeck = 2;

    private static readonly string[] HelmetedSithArmors = { "vnpcatroop1", "vnpcaelite1", "vnpcacon1", "sith_tarmour" };

    // Areas whose placed Sith soldiers embed their own copy of vnpcatroop1 (tag sith_tarmor).
    private static readonly string[] AreasWithEmbeddedTrooperArmor = { "r_prax_interiors", "v_sithlake_int" };

    [Test]
    public void HelmetedSithArmorBlueprints_UseTheTrooperNeck()
    {
        var uti = Path.Combine(FindRepositoryRoot(), "Module", "uti");
        foreach (var resref in HelmetedSithArmors)
        {
            using var blueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(uti, resref + ".uti.json")));
            foreach (var field in new[] { "ArmorPart_Neck", "xArmorPart_Neck" })
                Number(blueprint.RootElement, field).Should().Be(TrooperNeck, $"{resref} {field}");
        }
    }

    [Test]
    public void PlacedSithSoldiers_DoNotWearTheRascalHat()
    {
        var git = Path.Combine(FindRepositoryRoot(), "Module", "git");
        foreach (var area in AreasWithEmbeddedTrooperArmor)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(git, area + ".git.json")));
            var armors = 0;
            foreach (var creature in document.RootElement.GetProperty("Creature List").GetProperty("value").EnumerateArray())
            foreach (var item in creature.GetProperty("Equip_ItemList").GetProperty("value").EnumerateArray())
            {
                if (!item.TryGetProperty("Tag", out var tag) || tag.GetProperty("value").GetString() != "sith_tarmor")
                    continue;
                armors++;
                foreach (var field in new[] { "ArmorPart_Neck", "xArmorPart_Neck" })
                    Number(item, field).Should().NotBe(RascalHatNeck, $"{area} {field}");
            }

            armors.Should().BePositive($"{area} still places Sith soldiers in trooper armor");
        }
    }

    private static int Number(JsonElement root, string field) => root.GetProperty(field).GetProperty("value").GetInt32();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        directory.Should().NotBeNull();
        return directory!.FullName;
    }
}
