using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AbilityDefinition.Piloting;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A piloting stance applies the status of the ground stance it copies (Ace Stance is Skirmisher Stance). On a ship
/// the status shows under the piloting stance's name and icon, so a pilot who switched Skirmisher Stance off and took
/// Ace Stance does not see Skirmisher Stance on their ship (test-server report, 2026-12-10).
/// </summary>
public class PilotingStanceStatusNamesTests
{
    private const int CustomTlkOffset = 16777216;
    private static readonly string Root = FindRepositoryRoot();

    [Test]
    public void AStanceOnAShip_ShowsThePilotingStanceNameAndIcon()
    {
        var skirmisher = new SkirmisherStanceStatusEffect();
        PilotingStanceStatusNames.Resolve(skirmisher, onShip: true).Should().Be("Ace Stance");
        PilotingStanceStatusNames.ResolveIcon(skirmisher, onShip: true).Should().Be(EffectIconType.PilotingAceStance);

        var defensive = new DefensiveStanceStatusEffect();
        PilotingStanceStatusNames.Resolve(defensive, onShip: true).Should().Be("Bulwark Stance");
        PilotingStanceStatusNames.ResolveIcon(defensive, onShip: true).Should().Be(EffectIconType.PilotingBulwarkStance);

        var ordnance = new OrdnanceStanceStatusEffect();
        PilotingStanceStatusNames.Resolve(ordnance, onShip: true).Should().Be("Ordnance Stance");
        PilotingStanceStatusNames.ResolveIcon(ordnance, onShip: true).Should().Be(EffectIconType.PilotingOrdnanceStance);
    }

    [Test]
    public void AStanceOnTheGround_KeepsItsOwnNameAndIcon()
    {
        var skirmisher = new SkirmisherStanceStatusEffect();
        PilotingStanceStatusNames.Resolve(skirmisher, onShip: false).Should().Be("Skirmisher Stance");
        PilotingStanceStatusNames.ResolveIcon(skirmisher, onShip: false).Should().Be(EffectIconType.SkirmisherStanceStatusEffect);

        // A status no piloting stance applies keeps its name and icon on a ship too.
        var hamstring = new HamstringStatusEffect();
        PilotingStanceStatusNames.Resolve(hamstring, onShip: true).Should().Be(hamstring.Name);
        PilotingStanceStatusNames.ResolveIcon(hamstring, onShip: true).Should().Be(hamstring.Icon);
        PilotingStanceStatusNames.TryGetName(typeof(HamstringStatusEffect), out _).Should().BeFalse();
    }

    [Test]
    public void EveryPilotingStance_IsNamedAfterItsAbility()
    {
        var stances = new Dictionary<Type, string>();
        foreach (var definition in new IAbilityListDefinition[]
                 {
                     new AceStanceAbilityDefinition(),
                     new BulwarkStanceAbilityDefinition(),
                     new OrdnanceStanceAbilityDefinition(),
                 })
        foreach (var (_, ability) in definition.BuildAbilities())
        {
            ability.SkillType.Should().Be(SkillType.Piloting);
            ability.CanBeUsedInSpace.Should().BeTrue();
            foreach (var type in ability.StatusEffectTypesRemovedOnPerkRefund)
            {
                var status = (IStatusEffect)Activator.CreateInstance(type)!;
                status.SourceType.Should().Be(StatusEffectSourceType.Stance, ability.Name);
                stances[type] = ability.Name;
            }
        }

        stances.Should().HaveCount(3);
        PilotingStanceStatusNames.All.Should().BeEquivalentTo(stances);
    }

    [Test]
    public void EveryPilotingStanceIcon_HasItsOwnEffectIconRow_WithTheFeatsNameAndArtwork()
    {
        var effectIcons = Read2da("effecticons.2da");
        var feats = Read2da("feat.2da");
        var featsByLabel = feats.Values.GroupBy(row => row[1]).ToDictionary(group => group.Key, group => group.First());
        using var tlk = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "SWLOR_Haks", "sw_tlk", "sw_tlk.tlk.json")));
        var text = tlk.RootElement.GetProperty("entries").EnumerateArray()
            .ToDictionary(entry => entry.GetProperty("id").GetInt32(), entry => entry.GetProperty("text").GetString());

        var cases = new[]
        {
            (Status: (IStatusEffect)new SkirmisherStanceStatusEffect(), Feat: nameof(FeatType.AceStance)),
            (Status: new DefensiveStanceStatusEffect(), Feat: nameof(FeatType.BulwarkShipStance)),
            (Status: new OrdnanceStanceStatusEffect(), Feat: nameof(FeatType.OrdnanceShipStance)),
        };
        foreach (var (status, featLabel) in cases)
        {
            var icon = PilotingStanceStatusNames.ResolveIcon(status, onShip: true);
            var row = effectIcons[(int)icon];
            row[1].Should().Be(icon.ToString());

            // The status row reads the feat's name and shows the feat's artwork, as a ground stance's does.
            var feat = featsByLabel[featLabel];
            row[3].Should().Be(feat[2], $"{icon} shares the {featLabel} name");
            text[int.Parse(row[3]) - CustomTlkOffset].Should().Be(PilotingStanceStatusNames.Resolve(status, onShip: true));
            row[2].Length.Should().BeLessThanOrEqualTo(16);
            var artwork = Path.Combine(Root, "SWLOR_Haks", "sw_ability", row[2] + ".tga");
            File.ReadAllBytes(artwork).Should().Equal(
                File.ReadAllBytes(Path.Combine(Root, "SWLOR_Haks", "sw_ability", feat[4] + ".tga")), row[2]);

            PilotingStanceStatusNames.ShowsIconOnShip(status, icon).Should().BeTrue();
            PilotingStanceStatusNames.ShowsIconOnShip(status, status.Icon).Should().BeFalse();
        }
    }

    [Test]
    public void AShipsStatusIconsAndStanceNotices_UseThePilotingNames()
    {
        var source = File.ReadAllText(Path.Combine(Root, "SWLOR.Game.Server", "Service", "StatusEffect.cs"));
        source.Should().Contain("PilotingStanceStatusNames.TryGetName(statusEffect.GetType(), out _) && Space.IsShipInSpace(holder)");
        source.Should().Contain("? PilotingStanceStatusNames.ResolveIcon(statusEffect, onShip: true)");
        source.Should().Contain("? PilotingStanceStatusNames.Resolve(statusEffect, onShip: true)");
        source.Should().Contain("var icon = GetDisplayIcon(statusEffect, creature);");
        source.Should().Contain("if (Space.IsShipInSpace(creature) && PilotingStanceStatusNames.TryGetName(statusEffectClass, out var shipName))");
        source.Should().Contain("PilotingStanceStatusNames.ShowsIconOnShip(x.Value.Create(), effectIcon)");

        // Switching a ship's stance off or replacing it names the stance as the ship shows it.
        var notice = File.ReadAllText(Path.Combine(Root, "SWLOR.Game.Server", "Service", "AbilityService", "ToggleDeactivationNotice.cs"));
        notice.Should().Contain("StatusEffect.GetStatusEffectName(namedOn, stanceType)");
        notice.Should().Contain("SendStance(recipient, replacedType, newStanceType, holder);");
        var toggles = File.ReadAllText(Path.Combine(Root, "SWLOR.Game.Server", "Feature", "AbilityDefinition", "WeaponActiveAbilityDefinitionBase.cs"));
        toggles.Should().Contain("ToggleDeactivationNotice.SendStance(Service.SpaceService.SpaceCrew.GetAbilityUser(activator), type, holder: activator);");
    }

    private static Dictionary<int, string[]> Read2da(string name) =>
        File.ReadAllLines(Path.Combine(Root, "SWLOR_Haks", "sw_2da", name))
            .Skip(3)
            .Select(line => line.Split(' ', '\t').Where(token => token.Length > 0).ToArray())
            .Where(tokens => tokens.Length >= 4 && int.TryParse(tokens[0], out _))
            .ToDictionary(tokens => int.Parse(tokens[0]));

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
