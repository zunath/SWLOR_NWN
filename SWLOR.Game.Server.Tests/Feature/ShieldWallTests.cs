using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Feature.AbilityDefinition.Vibroblade;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

public class ShieldWallTests
{
    private const uint Droid = 1001;
    private const uint Player = 1002;
    private const uint Companion = 1003;

    [Test]
    public void SelectCover_NoChannels_CoversNothing()
    {
        ShieldWallCoverPolicy.SelectCover(new List<(uint, int)>(), Droid).Should().Be(-1);
    }

    [Test]
    public void SelectCover_PicksTheStrongestWall()
    {
        var candidates = new List<(uint, int)> { (Player, 20), (Droid, 35), (Companion, 20) };

        ShieldWallCoverPolicy.SelectCover(candidates, Player).Should().Be(1);
    }

    [Test]
    public void SelectCover_EqualWalls_KeepTheCurrentSource()
    {
        var candidates = new List<(uint, int)> { (Player, 35), (Droid, 35) };

        ShieldWallCoverPolicy.SelectCover(candidates, Droid).Should().Be(1);
        ShieldWallCoverPolicy.SelectCover(candidates, Player).Should().Be(0);
    }

    [Test]
    public void SelectCover_EqualWallsWithoutCurrentSource_PicksTheFirst()
    {
        var candidates = new List<(uint, int)> { (Player, 35), (Droid, 35) };

        ShieldWallCoverPolicy.SelectCover(candidates, Companion).Should().Be(0);
    }

    [Test]
    public void SelectCover_StrongerWallReplacesTheCurrentSource()
    {
        var candidates = new List<(uint, int)> { (Player, 20), (Droid, 35) };

        ShieldWallCoverPolicy.SelectCover(candidates, Player).Should().Be(1);
    }

    [TestCase(20)]
    [TestCase(35)]
    public void ShieldWallStatus_ReducesDamageTakenAndDoesNotOutliveTheSession(int percent)
    {
        var status = new ShieldWallStatusEffect(percent);

        status.DamageReductionPercent.Should().Be(percent);
        status.StatGroup.Stats[StatType.DamageTakenPercentAdjustment].Should().Be(-percent);
        status.PersistsOnLogout.Should().BeFalse();
        ((ShieldWallStatusEffect)status.Clone()).DamageReductionPercent.Should().Be(percent);
    }

    [Test]
    public void ShieldWallStatus_SuppressesRepeatAnnouncements()
    {
        new ShieldWallStatusEffect(35).SendsApplicationMessage.Should().BeTrue();
        new ShieldWallStatusEffect(35) { AnnouncesApplication = false }.SendsApplicationMessage.Should().BeFalse();
    }

    [TestCase(20)]
    [TestCase(35)]
    public void ShieldWallChannel_IsAHiddenTransientDriver(int percent)
    {
        var channel = new ShieldWallChannelStatusEffect(percent);

        channel.DamageReductionPercent.Should().Be(percent);
        channel.StatGroup.Stats.Values.Should().OnlyContain(value => value == 0,
            "the channeler takes its reduction from the Shield Wall status like everyone else");
        channel.Icon.Should().Be(EffectIconType.Invalid);
        channel.SendsApplicationMessage.Should().BeFalse();
        channel.SendsWornOffMessage.Should().BeFalse();
        channel.PersistsOnLogout.Should().BeFalse();
        channel.Frequency.Should().Be(1f);
        ((ShieldWallChannelStatusEffect)channel.Clone()).DamageReductionPercent.Should().Be(percent);
    }

    [Test]
    public void ShieldWallAbilities_ChannelForThirtySecondsAndGrantTheirRankReduction()
    {
        var abilities = new ShieldWallAbilityDefinition().BuildAbilities();

        abilities.Keys.Should().BeEquivalentTo(new[] { FeatType.ShieldWall1, FeatType.ShieldWall2 });
        foreach (var ability in abilities.Values)
        {
            ability.IsChanneled.Should().BeTrue();
            ability.ActivationType.Should().Be(AbilityActivationType.Casted);
            ability.ChannelInterruptAction.Should().NotBeNull();
            ability.ImpactAction.Should().NotBeNull();
            ability.RecastGroup.Should().Be(RecastGroup.ShieldWall);
            ability.ActivationDelay(0, 0, 1).Should().Be(30f);
            ability.RecastDelay(0).Should().Be(45f);
        }
    }
}
