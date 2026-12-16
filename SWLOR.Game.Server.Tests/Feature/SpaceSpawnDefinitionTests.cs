using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.SpawnDefinition;
using SWLOR.Game.Server.Service.SpawnService;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// The space spawn tables (plan section 11): the rare Sith and Mandalorian capitals are level 65 bosses and spawn only
/// in the tier 5-6 orbits.
/// </summary>
public class SpaceSpawnDefinitionTests
{
    private static readonly Dictionary<string, SpawnTable> SpawnTables = new SpaceSpawnDefinition().BuildSpawnTables();

    private static readonly string[] FactionCapitals =
    {
        "sithcap1", "sithcap2", "sithcap3", "sithcap4", "sithcap5", "sithcap6", "sithcap7",
        "mandocap1", "mandocap2", "mandocap3",
    };

    /// <summary>The highest faction tier a table spawns (its tN ships), or 0 when it has none (Wild Space).</summary>
    private static int TopTier(SpawnTable table) =>
        table.Spawns
            .Select(x => Regex.Match(x.Resref, @"^t(\d)"))
            .Where(x => x.Success)
            .Select(x => int.Parse(x.Groups[1].Value))
            .DefaultIfEmpty(0)
            .Max();

    [Test]
    public void FactionCapitals_SpawnOnlyInTier5And6Tables()
    {
        var lowTiers = SpawnTables.Where(x => TopTier(x.Value) is >= 1 and <= 4).ToList();
        var highTiers = SpawnTables.Where(x => TopTier(x.Value) >= 5).ToList();

        lowTiers.Select(x => x.Key).Should().Contain(new[]
        {
            "SPACE_VISCARA_ORBIT", "SPACE_NARSHADDAA_ORBIT", "SPACE_MONCALA_ORBIT", "SPACE_HUTLAR_ORBIT",
            "SPACE_TATOOINE_ORBIT", "SPACE_VISCARA_BELT", "SPACE_MIDRIM_NEBULA",
        });
        highTiers.Select(x => x.Key).Should().Contain(new[]
        {
            "SPACE_DATHOMIR_ORBIT", "SPACE_ESHAN_ORBIT", "SPACE_DANTOOINE_ORBIT", "SPACE_MIDRIM_1",
            "SPACE_MIDRIM_2", "SPACE_KORRIBAN_ORBIT", "SPACE_KORRIBAN_DEBRIS",
        });

        foreach (var (name, table) in lowTiers)
            table.Spawns.Select(x => x.Resref).Should().NotIntersectWith(FactionCapitals, name);

        foreach (var (name, table) in highTiers)
            table.Spawns.Select(x => x.Resref).Should().Contain(FactionCapitals, name);
    }

    /// <summary>
    /// A tier 1-4 orbit weighs its faction tier alone; a tier 5 orbit adds the 192 weight of the rare capitals. (Hutlar
    /// and Tatooine also carry the Hutt Cartel enforcers.)
    /// </summary>
    [Test]
    public void OrbitTables_AddTheCapitalsWeightOnlyAtTier5()
    {
        foreach (var name in new[] { "SPACE_VISCARA_ORBIT", "SPACE_MONCALA_ORBIT" })
            SpawnTables[name].Spawns.Where(x => !x.IsRare).Sum(x => x.Weight).Should().Be(75456, name);

        SpawnTables["SPACE_DATHOMIR_ORBIT"].Spawns.Where(x => !x.IsRare).Sum(x => x.Weight).Should().Be(75648);
    }
}
