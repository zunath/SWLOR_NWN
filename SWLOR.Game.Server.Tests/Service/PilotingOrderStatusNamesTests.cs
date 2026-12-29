using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AbilityDefinition.Leadership;
using SWLOR.Game.Server.Feature.AbilityDefinition.Piloting;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Focus Fire applies the ground Press the Attack statuses. They show as Focus Fire when Focus Fire applied them and
/// as Press the Attack when the ground ability did.
/// </summary>
public class PilotingOrderStatusNamesTests
{
    private const int CustomTlkOffset = 16777216;

    // The rank badge covers pixels 21-28 of the 32x32 icon, counted from the top left.
    private const int BadgeStart = 21;
    private const int BadgeEnd = 29;
    private static readonly string Root = FindRepositoryRoot();

    private static readonly (FeatType FocusFire, FeatType PressTheAttack, Type Status, EffectIconType Icon)[] Ranks =
    {
        (FeatType.CommandFocusFire1, FeatType.PressTheAttack1, typeof(PressTheAttack1StatusEffect), EffectIconType.PilotingFocusFire1),
        (FeatType.CommandFocusFire2, FeatType.PressTheAttack2, typeof(PressTheAttack2StatusEffect), EffectIconType.PilotingFocusFire2),
        (FeatType.CommandFocusFire3, FeatType.PressTheAttack3, typeof(PressTheAttack3StatusEffect), EffectIconType.PilotingFocusFire3),
    };

    [Test]
    public void AStatusFocusFireApplied_ShowsAsFocusFire()
    {
        var abilities = new FocusFireAbilityDefinition().BuildAbilities();
        foreach (var rank in Ranks)
        {
            PilotingOrderStatusNames.TryGet(Applied(rank.Status, abilities[rank.FocusFire]), out var name, out var icon)
                .Should().BeTrue();
            name.Should().Be(abilities[rank.FocusFire].Name);
            icon.Should().Be(rank.Icon);
            PilotingOrderStatusNames.ShowsIcon(rank.Status, rank.Icon).Should().BeTrue();
        }
    }

    [Test]
    public void AStatusTheGroundAbilityApplied_KeepsItsOwnName()
    {
        var abilities = new PressTheAttackAbilityDefinition().BuildAbilities();
        foreach (var rank in Ranks)
        {
            PilotingOrderStatusNames.TryGet(Applied(rank.Status, abilities[rank.PressTheAttack]), out _, out _).Should().BeFalse();
            PilotingOrderStatusNames.TryGet(Applied(rank.Status, null), out _, out _).Should().BeFalse();
        }
    }

    [Test]
    public void AnotherStatusAPilotingAbilityApplied_KeepsItsOwnName()
    {
        var focusFire = new FocusFireAbilityDefinition().BuildAbilities()[FeatType.CommandFocusFire1];
        PilotingOrderStatusNames.TryGet(Applied(typeof(BurnStatusEffect), focusFire), out _, out _).Should().BeFalse();
    }

    [Test]
    public void EveryFocusFireIcon_HasItsOwnEffectIconRow_WithTheFeatsNameArtworkAndRankBadge()
    {
        var effectIcons = Read2da("effecticons.2da");
        var feats = Read2da("feat.2da");
        using var tlk = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "SWLOR_Haks", "sw_tlk", "sw_tlk.tlk.json")));
        var text = tlk.RootElement.GetProperty("entries").EnumerateArray()
            .ToDictionary(entry => entry.GetProperty("id").GetInt32(), entry => entry.GetProperty("text").GetString());
        var abilities = new FocusFireAbilityDefinition().BuildAbilities();

        foreach (var rank in Ranks)
        {
            var row = effectIcons[(int)rank.Icon];
            var feat = feats[(int)rank.FocusFire];
            row[1].Should().Be(rank.Icon.ToString());
            row[3].Should().Be(feat[2]);
            text[int.Parse(row[3]) - CustomTlkOffset].Should().Be(abilities[rank.FocusFire].Name);
            row[2].Length.Should().BeLessThanOrEqualTo(16);

            // The feat's artwork, with the rank badge the ground status carries in the bottom-right corner.
            var expected = ReadIcon(feat[4]);
            var ground = ReadIcon(effectIcons[(int)((IStatusEffect)Activator.CreateInstance(rank.Status)!).Icon][2]);
            for (var y = BadgeStart; y < BadgeEnd; y++)
                Array.Copy(ground, PixelOffset(BadgeStart, y), expected, PixelOffset(BadgeStart, y), (BadgeEnd - BadgeStart) * 4);
            ReadIcon(row[2]).Should().Equal(expected, row[2]);
        }
    }

    [Test]
    public void StatusMessagesAndIcons_ReadTheOrdersName()
    {
        var source = File.ReadAllText(Path.Combine(Root, "SWLOR.Game.Server", "Service", "StatusEffect.cs"));
        source.Should().Contain("if (PilotingOrderStatusNames.TryGet(statusEffect, out var orderName, out _))");
        source.Should().Contain("if (PilotingOrderStatusNames.TryGet(statusEffect, out _, out var orderIcon))");
        source.Should().Contain("PilotingOrderStatusNames.ShowsIcon(x.Key, effectIcon)");
    }

    private static IStatusEffect Applied(Type status, AbilityDetail ability)
    {
        var effect = (IStatusEffect)Activator.CreateInstance(status)!;
        effect.OriginatingAbility = ability;
        return effect;
    }

    private static byte[] ReadIcon(string resref) =>
        File.ReadAllBytes(Path.Combine(Root, "SWLOR_Haks", "sw_ability", resref + ".tga"));

    /// <summary>The byte of a pixel in an uncompressed 32-bit 32x32 TGA, whose rows run bottom to top.</summary>
    private static int PixelOffset(int x, int y) => 18 + ((31 - y) * 32 + x) * 4;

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
