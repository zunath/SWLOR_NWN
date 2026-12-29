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

/// <summary>The ground Leadership statuses the Piloting orders apply show under the order's name and icon.</summary>
public class PilotingOrderStatusNamesTests
{
    private const int CustomTlkOffset = 16777216;

    // The badge covers pixels 21-28 of the 32x32 icon, counted from the top left.
    private const int BadgeStart = 21;
    private const int BadgeEnd = 29;
    private static readonly string Root = FindRepositoryRoot();

    private static readonly (FeatType Order, FeatType Ground, Type Status, EffectIconType Icon, bool Ranked)[] Orders =
    {
        (FeatType.CommandFocusFire1, FeatType.PressTheAttack1, typeof(PressTheAttack1StatusEffect), EffectIconType.PilotingFocusFire1, true),
        (FeatType.CommandFocusFire2, FeatType.PressTheAttack2, typeof(PressTheAttack2StatusEffect), EffectIconType.PilotingFocusFire2, true),
        (FeatType.CommandFocusFire3, FeatType.PressTheAttack3, typeof(PressTheAttack3StatusEffect), EffectIconType.PilotingFocusFire3, true),
        (FeatType.CommandFormation, FeatType.WatchfulPresence2, typeof(WatchfulPresence2StatusEffect), EffectIconType.PilotingFormation, false),
        (FeatType.CommandFleetAction, FeatType.DecisiveCommand1, typeof(DecisiveCommand1StatusEffect), EffectIconType.PilotingFleetAction, false),
    };

    [Test]
    public void AStatusAnOrderApplied_ShowsAsTheOrder()
    {
        var abilities = BuildOrders();
        abilities.Keys.Should().BeEquivalentTo(Orders.Select(order => order.Order));
        foreach (var order in Orders)
        {
            PilotingOrderStatusNames.TryGet(Applied(order.Status, abilities[order.Order]), out var name, out var icon)
                .Should().BeTrue();
            name.Should().Be(abilities[order.Order].Name);
            icon.Should().Be(order.Icon);
            PilotingOrderStatusNames.ShowsIcon(order.Status, order.Icon).Should().BeTrue();
        }
    }

    [Test]
    public void AStatusTheGroundAbilityApplied_KeepsItsOwnName()
    {
        var abilities = Build(new PressTheAttackAbilityDefinition(), new WatchfulPresenceAbilityDefinition(),
            new DecisiveCommandAbilityDefinition());
        foreach (var order in Orders)
        {
            PilotingOrderStatusNames.TryGet(Applied(order.Status, abilities[order.Ground]), out _, out _).Should().BeFalse();
            PilotingOrderStatusNames.TryGet(Applied(order.Status, null), out _, out _).Should().BeFalse();
        }
    }

    [Test]
    public void AShipThatComesIntoRangeLater_ReadsTheAurasOwnAbility()
    {
        var source = File.ReadAllText(Path.Combine(Root, "SWLOR.Game.Server", "Service", "SpaceAuras.cs"));
        source.Should().Contain("OriginatingAbility = Ability.GetActiveAbilityImpactSummary(source)?.Ability,");
        source.Should().Contain("statusEffect.OriginatingAbility = aura.OriginatingAbility;");
    }

    [Test]
    public void AnotherStatusAPilotingAbilityApplied_KeepsItsOwnName()
    {
        var focusFire = new FocusFireAbilityDefinition().BuildAbilities()[FeatType.CommandFocusFire1];
        PilotingOrderStatusNames.TryGet(Applied(typeof(BurnStatusEffect), focusFire), out _, out _).Should().BeFalse();
    }

    [Test]
    public void EveryOrderIcon_HasItsOwnEffectIconRow_WithTheFeatsNameArtworkAndABadge()
    {
        var effectIcons = Read2da("effecticons.2da");
        var feats = Read2da("feat.2da");
        using var tlk = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "SWLOR_Haks", "sw_tlk", "sw_tlk.tlk.json")));
        var text = tlk.RootElement.GetProperty("entries").EnumerateArray()
            .ToDictionary(entry => entry.GetProperty("id").GetInt32(), entry => entry.GetProperty("text").GetString());
        var abilities = BuildOrders();
        var badges = new HashSet<string>();

        foreach (var order in Orders)
        {
            var row = effectIcons[(int)order.Icon];
            var feat = feats[(int)order.Order];
            row[0].Should().Be(((int)order.Icon).ToString());
            row[1].Should().Be(order.Icon.ToString());
            row[3].Should().Be(feat[2]);
            text[int.Parse(row[3]) - CustomTlkOffset].Should().Be(abilities[order.Order].Name);
            row[2].Length.Should().BeLessThanOrEqualTo(16);

            // The feat's artwork with a badge in the bottom-right corner: the rank, or a check for an order without ranks.
            var icon = ReadIcon(row[2]);
            var artwork = ReadIcon(feat[4]);
            var badge = ReadBadge(icon);
            badge.Should().NotEqual(ReadBadge(artwork), $"{row[2]} must differ from the ability icon");
            WithoutBadge(icon).Should().Equal(WithoutBadge(artwork), row[2]);
            if (order.Ranked)
                badges.Add(Convert.ToHexString(badge)).Should().BeTrue($"{row[2]} shows its own rank");
        }
    }

    [Test]
    public void StatusMessagesAndIcons_ReadTheOrdersName()
    {
        var source = File.ReadAllText(Path.Combine(Root, "SWLOR.Game.Server", "Service", "StatusEffect.cs"));
        source.Should().Contain("if (PilotingOrderStatusNames.TryGet(statusEffect, out var orderName, out _))");
        source.Should().Contain("if (PilotingOrderStatusNames.TryGet(statusEffect, out _, out var orderIcon))");
        source.Should().Contain("PilotingOrderStatusNames.ShowsIcon(x.Key, effectIcon)");
        File.ReadAllText(Path.Combine(Root, "SWLOR.Game.Server", "Feature", "GuiDefinition", "ViewModel", "DMPlayerExamineViewModel.cs"))
            .Should().Contain("StatusEffect.GetDisplayName(effect, _target, effect.Source)");
    }

    private static Dictionary<FeatType, AbilityDetail> BuildOrders() =>
        Build(new FocusFireAbilityDefinition(), new FormationAbilityDefinition(), new FleetActionAbilityDefinition());

    private static Dictionary<FeatType, AbilityDetail> Build(params IAbilityListDefinition[] definitions) =>
        definitions.SelectMany(definition => definition.BuildAbilities()).ToDictionary(entry => entry.Key, entry => entry.Value);

    private static IStatusEffect Applied(Type status, AbilityDetail ability)
    {
        var effect = (IStatusEffect)Activator.CreateInstance(status)!;
        effect.OriginatingAbility = ability;
        return effect;
    }

    private static byte[] ReadIcon(string resref) =>
        File.ReadAllBytes(Path.Combine(Root, "SWLOR_Haks", "sw_ability", resref + ".tga"));

    private static byte[] ReadBadge(byte[] icon) =>
        BadgeRows().SelectMany(row => icon.Skip(row).Take((BadgeEnd - BadgeStart) * 4)).ToArray();

    private static byte[] WithoutBadge(byte[] icon)
    {
        var copy = (byte[])icon.Clone();
        foreach (var row in BadgeRows())
            Array.Clear(copy, row, (BadgeEnd - BadgeStart) * 4);
        return copy;
    }

    private static IEnumerable<int> BadgeRows() =>
        Enumerable.Range(BadgeStart, BadgeEnd - BadgeStart).Select(y => PixelOffset(BadgeStart, y));

    /// <summary>The byte of a pixel in an uncompressed 32-bit 32x32 TGA, whose rows run bottom to top.</summary>
    private static int PixelOffset(int x, int y) => 18 + ((31 - y) * 32 + x) * 4;

    // The engine finds a row by its position, not its label.
    private static string[][] Read2da(string name) =>
        File.ReadAllLines(Path.Combine(Root, "SWLOR_Haks", "sw_2da", name))
            .Skip(3)
            .Select(line => line.Split(' ', '\t').Where(token => token.Length > 0).ToArray())
            .ToArray();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
