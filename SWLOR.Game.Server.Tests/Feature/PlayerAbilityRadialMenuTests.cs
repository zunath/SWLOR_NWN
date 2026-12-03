using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

public class PlayerAbilityRadialMenuTests : SWLOR.Game.Server.Tests.Support.SkillFacadeFixture
{
    private const int GeneratedFeatStart = 2000;
    private const int GeneratedFeatEnd = 2899;

    [Test]
    public void UnarmedAbilities_RemainInsideAllGeneratedFeatToolBounds()
    {
        var root = FindRepositoryRoot();
        var unarmedFeats = typeof(IAbilityListDefinition).Assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract &&
                           typeof(IAbilityListDefinition).IsAssignableFrom(type) &&
                           type.Namespace == "SWLOR.Game.Server.Feature.AbilityDefinition.Unarmed")
            .SelectMany(type => ((IAbilityListDefinition)Activator.CreateInstance(type)!).BuildAbilities().Keys)
            .Select(feat => (int)feat).ToArray();
        unarmedFeats.Should().NotBeEmpty();

        foreach (var script in new[] { "LinkCombatUpgradeFeatSpells.ps1", "GenerateCooldownIcons.ps1", "UpdateGameplayIconStandards.ps1" })
        {
            var source = File.ReadAllText((root / "tools" / script).FullName);
            var end = System.Text.RegularExpressions.Regex.Match(source, @"\[int\]\$GeneratedFeatEnd\s*=\s*(\d+)");
            end.Success.Should().BeTrue($"{script} must declare its generated feat bound");
            int.Parse(end.Groups[1].Value).Should().BeGreaterThanOrEqualTo(unarmedFeats.Max(),
                $"{script} must still include Unarmed abilities after native ID conflict resolution");
        }
    }

    // Jab I and II moved outside Twin Pistols' feats and master's Unnerving Roar (3161).
    [TestCase(FeatType.Jab1, FeatType.AutoCastJab1)]
    [TestCase(FeatType.Jab2, FeatType.AutoCastJab2)]
    public void UnarmedJab_UsesCoordinatedNativeAllocationAndKeepsItsAutomaticAlias(FeatType canonical, FeatType automatic)
    {
        var root = FindRepositoryRoot();
        var featRows = Read2da(root / "SWLOR_Haks" / "sw_2da" / "feat.2da");
        var spellRows = Read2da(root / "SWLOR_Haks" / "sw_2da" / "spells.2da");
        var classRows = Read2da(root / "SWLOR_Haks" / "sw_2da" / "CLS_FEAT_FIGHT.2da");
        var canonicalId = (int)canonical;
        var automaticId = (int)automatic;

        canonicalId.Should().NotBeInRange(3216, 3265, "Twin Pistols owns this feat allocation");
        automaticId.Should().NotBeInRange(3216, 3265, "Twin Pistols owns this feat allocation");
        canonicalId.Should().NotBe(3161, "master owns this feat for Unnerving Roar");
        featRows[canonicalId]["LABEL"].Should().Be(canonical.ToString());
        featRows[automaticId]["LABEL"].Should().Be(automatic.ToString());
        featRows[automaticId]["SPELLID"].Should().Be(featRows[canonicalId]["SPELLID"]);
        featRows[automaticId]["ICON"].Should().Be(featRows[canonicalId]["ICON"]);
        spellRows[int.Parse(featRows[canonicalId]["SPELLID"])]["FeatID"].Should().Be(canonicalId.ToString());

        var menu = classRows.Single(row => row.Value.GetValueOrDefault("FeatIndex") == canonicalId.ToString());
        menu.Key.Should().BeLessThan(1024);
        menu.Value["List"].Should().Be("1");
        menu.Value["OnMenu"].Should().Be("1");
    }

    [Test]
    public void CustomPlayerAbilityFeats_AreLinkedAndAvailableOnFighterMenu()
    {
        var root = FindRepositoryRoot();
        var featRows = Read2da(root / "SWLOR_Haks" / "sw_2da" / "feat.2da");
        var spellRows = Read2da(root / "SWLOR_Haks" / "sw_2da" / "spells.2da");
        var classFeatRows = Read2da(root / "SWLOR_Haks" / "sw_2da" / "CLS_FEAT_FIGHT.2da");
        var playerAbilities = BuildPlayerAbilities()
            .Where(entry => (int)entry.Key >= GeneratedFeatStart)
            .OrderBy(entry => (int)entry.Key)
            .ToArray();
        var playerAbilityFeatIds = playerAbilities
            .Select(entry => (int)entry.Key)
            .ToHashSet();
        var npcAbilityFeatIds = BuildNpcAbilityFeats()
            .Select(feat => (int)feat)
            .ToHashSet();
        // Mimicry trait techniques are passive: they are granted (and appear in the class feat
        // table) like other techniques but are not cast, so they intentionally have no spells.2da
        // link. Their passiveness is validated by MimicryTests instead.
        var mimicryTraitFeatIds = BuildMimicryTraitFeatIds();
        var failures = new List<string>();

        playerAbilities.Should().NotBeEmpty();

        foreach (var (feat, ability) in playerAbilities)
        {
            var featId = (int)feat;
            featRows.Should().ContainKey(featId, $"{feat} must exist in feat.2da");

            var featRow = featRows[featId];
            var featLabel = featRow["LABEL"];

            if (!mimicryTraitFeatIds.Contains(featId))
            {
                featRow["SPELLID"].Should().NotBe("****", $"{feat} must link to spells.2da");

                var spellId = int.Parse(featRow["SPELLID"]);
                spellRows.Should().ContainKey(spellId, $"{feat} must have a spell row");
                spellRows[spellId]["Label"].Should().Be(featLabel, $"{feat} spell row should use the feat.2da label");
                spellRows[spellId]["FeatID"].Should().Be(featId.ToString(), $"{feat} spell row should point back to its feat");
            }

            var classFeatEntry = classFeatRows
                .Should()
                .ContainSingle(row => row.Value["FeatIndex"] == featId.ToString(), $"{feat} must be available to the fighter class radial menu")
                .Which;
            var classFeatRow = classFeatEntry.Value;

            classFeatRow["FeatLabel"].Should().Be(featLabel);
            classFeatRow["List"].Should().Be("1");
            classFeatRow["GrantedOnLevel"].Should().Be("99");
            classFeatRow["OnMenu"].Should().Be("1");
            if (feat == FeatType.GhostProtocol)
            {
                classFeatEntry.Key.Should().BeLessThan(1024,
                    "Ghost Protocol must remain discoverable when automatic quickbar placement has no primary-bar slot");
            }
            var requiresManualTargetCursor =
                ability.IsHostileAbility &&
                ability.ActivationType != AbilityActivationType.Weapon &&
                (ability.RequiresTarget || ability.RequiresLocationTarget);
            if (requiresManualTargetCursor)
            {
                if (featRow["TARGETSELF"] != "****" || featRow["HostileFeat"] != "1")
                {
                    failures.Add(
                        $"{feat} requires a manual hostile cursor but feat.2da has " +
                        $"TARGETSELF={featRow["TARGETSELF"]} HostileFeat={featRow["HostileFeat"]}.");
                }

                if (classFeatEntry.Key >= 1024)
                {
                    failures.Add(
                        $"{feat} requires a manual targeting cursor but its class-feat row is " +
                        $"{classFeatEntry.Key}, outside the client hotbar scan range.");
                }
            }
        }

        foreach (var (rowNumber, row) in classFeatRows.OrderBy(row => row.Key))
        {
            if (!row.TryGetValue("FeatIndex", out var featIndexValue) ||
                !int.TryParse(featIndexValue, out var featIndex) ||
                featIndex < GeneratedFeatStart ||
                featIndex > GeneratedFeatEnd)
            {
                continue;
            }

            var isVisible = row.GetValueOrDefault("List") == "1" ||
                            row.GetValueOrDefault("OnMenu") == "1";
            if (isVisible && !playerAbilityFeatIds.Contains(featIndex))
            {
                failures.Add($"CLS_FEAT_FIGHT row {rowNumber} exposes stale generated feat {featIndex} ({row.GetValueOrDefault("FeatLabel")}).");
            }
        }

        foreach (var (featId, row) in featRows.OrderBy(row => row.Key))
        {
            if (featId < GeneratedFeatStart || featId > GeneratedFeatEnd)
                continue;

            if (playerAbilityFeatIds.Contains(featId))
                continue;
            if (npcAbilityFeatIds.Contains(featId))
                continue;

            var spellId = row.GetValueOrDefault("SPELLID");
            if (string.IsNullOrWhiteSpace(spellId) || spellId == "****")
                continue;

            if (!int.TryParse(spellId, out var linkedSpellId) || !spellRows.TryGetValue(linkedSpellId, out var spellRow))
            {
                failures.Add($"feat.2da row {featId} ({row.GetValueOrDefault("LABEL")}) has invalid legacy SPELLID {spellId}.");
                continue;
            }

            spellRow["Label"].Should().Be(row.GetValueOrDefault("LABEL"));
            spellRow["IconResRef"].Should().Be(row.GetValueOrDefault("ICON"));
            spellRow["FeatID"].Should().Be(featId.ToString());
        }

        failures.Should().BeEmpty(string.Join(Environment.NewLine, failures));
    }

    [Test]
    public void FighterClassFeatRows_ReferenceValidFeats()
    {
        // The engine's class feat loader shortens the table by one row for every entry whose feat has
        // no FEAT name, so each stale reference drops one row from the end of the table, radial included.
        var root = FindRepositoryRoot();
        var featRows = Read2da(root / "SWLOR_Haks" / "sw_2da" / "feat.2da");
        var classFeatRows = Read2da(root / "SWLOR_Haks" / "sw_2da" / "CLS_FEAT_FIGHT.2da");
        var failures = new List<string>();

        foreach (var (rowNumber, row) in classFeatRows.OrderBy(row => row.Key))
        {
            var featIndexValue = row.GetValueOrDefault("FeatIndex", "****");
            var featId = featIndexValue == "****" ? 0 : int.Parse(featIndexValue);

            if (!featRows.TryGetValue(featId, out var featRow) || featRow.GetValueOrDefault("FEAT", "****") == "****")
            {
                failures.Add($"CLS_FEAT_FIGHT row {rowNumber} ({row.GetValueOrDefault("FeatLabel")}) references feat {featId}, which has no FEAT name in feat.2da.");
            }
        }

        failures.Should().BeEmpty(string.Join(Environment.NewLine, failures));
    }

    private static Dictionary<FeatType, AbilityDetail> BuildPlayerAbilities()
    {
        var definitionType = typeof(IAbilityListDefinition);
        var abilities = new Dictionary<FeatType, AbilityDetail>();
        var definitions = definitionType.Assembly
            .GetTypes()
            .Where(type =>
                type.IsClass &&
                !type.IsAbstract &&
                definitionType.IsAssignableFrom(type) &&
                type.Namespace != "SWLOR.Game.Server.Feature.AbilityDefinition.NPC")
            .Select(type => (IAbilityListDefinition)Activator.CreateInstance(type)!);

        foreach (var definition in definitions)
        {
            foreach (var (feat, ability) in definition.BuildAbilities())
            {
                abilities[feat] = ability;
            }
        }

        return abilities;
    }

    private static HashSet<int> BuildMimicryTraitFeatIds()
    {
        var definitionType = typeof(IAbilityListDefinition);
        var ids = new HashSet<int>();
        var definitions = definitionType.Assembly
            .GetTypes()
            .Where(type =>
                type.IsClass &&
                !type.IsAbstract &&
                definitionType.IsAssignableFrom(type) &&
                type.Namespace == "SWLOR.Game.Server.Feature.AbilityDefinition.Mimicry")
            .Select(type => (IAbilityListDefinition)Activator.CreateInstance(type)!);

        foreach (var definition in definitions)
        {
            foreach (var (feat, detail) in definition.BuildAbilities())
            {
                if (detail.IsMimicryTrait)
                    ids.Add((int)feat);
            }
        }

        return ids;
    }

    private static HashSet<FeatType> BuildNpcAbilityFeats()
    {
        var definitionType = typeof(IAbilityListDefinition);
        var feats = new HashSet<FeatType>();
        var definitions = definitionType.Assembly
            .GetTypes()
            .Where(type =>
                type.IsClass &&
                !type.IsAbstract &&
                definitionType.IsAssignableFrom(type) &&
                type.Namespace == "SWLOR.Game.Server.Feature.AbilityDefinition.NPC")
            .Select(type => (IAbilityListDefinition)Activator.CreateInstance(type)!);

        foreach (var definition in definitions)
        {
            foreach (var feat in definition.BuildAbilities().Keys)
            {
                feats.Add(feat);
            }
        }

        return feats;
    }

    private static Dictionary<int, Dictionary<string, string>> Read2da(PathInfo path)
    {
        var lines = File.ReadAllLines(path.FullName)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToArray();
        var header = lines
            .First(line => line.TrimStart().Length > 0 && !char.IsDigit(line.TrimStart()[0]) && !line.StartsWith("2DA"))
            .Split((char[])null!, StringSplitOptions.RemoveEmptyEntries);
        var result = new Dictionary<int, Dictionary<string, string>>();

        foreach (var line in lines)
        {
            var cells = line.Split((char[])null!, StringSplitOptions.RemoveEmptyEntries);
            if (!int.TryParse(cells[0], out var row))
                continue;

            var values = new Dictionary<string, string>();
            for (var index = 0; index < header.Length && index + 1 < cells.Length; index++)
            {
                values[header[index]] = cells[index + 1];
            }

            result[row] = values;
        }

        return result;
    }

    private static PathInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            var candidate = directory.FullName;
            if (File.Exists(Path.Combine(candidate, "SWLOR.Game.Server.sln")) &&
                File.Exists(Path.Combine(candidate, "SWLOR_Haks", "sw_2da", "feat.2da")))
            {
                return new PathInfo(candidate);
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the SWLOR_NWN repository root.");
    }

    private sealed record PathInfo(string FullName)
    {
        public static PathInfo operator /(PathInfo path, string child)
        {
            return new PathInfo(Path.Combine(path.FullName, child));
        }
    }
}
