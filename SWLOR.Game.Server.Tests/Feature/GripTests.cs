using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Feature.PerkDefinition;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

public class GripTests
{
    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(2, 1)]
    [TestCase(3, 1)]
    public void DoublehandRankAutomaticallySelectsStyle(int rank, int expected)
    {
        Grip.GetMode(rank, BaseItem.Lightsaber, false).Should().Be(expected);
    }

    [Test]
    public void DoublehandPurchaseAndRefundTriggerAnimationRefresh()
    {
        var definition = new ArmorPerkDefinition().BuildPerks()[PerkType.Doublehand];
        definition.PurchasedTriggers.Should().ContainSingle()
            .Which.Method.Name.Should().Be(nameof(Grip.OnDoublehandRankChanged));
        definition.RefundedTriggers.Should().ContainSingle()
            .Which.Method.Name.Should().Be(nameof(Grip.OnDoublehandRankChanged));
    }

    [TestCase(BaseItem.Lightsaber, 1)]
    [TestCase(BaseItem.Longsword, 1)]
    [TestCase(BaseItem.Electroblade, 1)]
    [TestCase(BaseItem.BastardSword, 0)]
    [TestCase(BaseItem.Katana, 0)]
    [TestCase(BaseItem.Scimitar, 0)]
    [TestCase(BaseItem.BattleAxe, 0)]
    [TestCase(BaseItem.Saberstaff, 0)]
    [TestCase(BaseItem.TwinElectroBlade, 0)]
    [TestCase(BaseItem.GreatSword, 0)]
    [TestCase(BaseItem.QuarterStaff, 0)]
    [TestCase(BaseItem.MagicStaff, 0)]
    [TestCase(BaseItem.Halberd, 0)]
    [TestCase(BaseItem.ShortSpear, 0)]
    [TestCase(BaseItem.Trident, 0)]
    [TestCase(BaseItem.TwoBladedSword, 0)]
    [TestCase(BaseItem.DoubleAxe, 0)]
    [TestCase(BaseItem.Dagger, 0)]
    [TestCase(BaseItem.Katar, 0)]
    [TestCase(BaseItem.PowerGlove, 0)]
    public void OnlySupportedOneHandedBladesReceiveTwoHandedStyle(BaseItem weapon, int expected)
    {
        Grip.GetMode(1, weapon, false).Should().Be(expected);
        Grip.GetMode(0, weapon, false).Should().Be(0);
        Grip.GetMode(1, weapon, true).Should().Be(0);
        Grip.GetMode(1, null, false).Should().Be(0);
    }

    [Test]
    public void EnablingThenDisablingChangesOnlyOneHandedCombatAnimations()
    {
        var mappings = new Dictionary<string, string>
        {
            ["dodges"] = "custom_dodge",
            ["plpause1"] = "native_hold",
            ["xbowr"] = "native_rifle",
            ["plslashl"] = "original_polearm"
        };
        void Replace(string source, string destination)
        {
            if (destination.Length == 0) mappings.Remove(source);
            else mappings[source] = destination;
        }

        Grip.ApplyTransition(1, 0, false, Replace);
        foreach (var source in new[] { "1h", "2w" })
            foreach (var suffix in Grip.CombatSuffixes)
                mappings[source + suffix].Should().Be("2h" + suffix);

        mappings["dodges"].Should().Be("custom_dodge");
        mappings["plpause1"].Should().Be("native_hold");
        mappings["xbowr"].Should().Be("native_rifle");
        mappings["plslashl"].Should().Be("original_polearm");
        // Defensive parries stay native even when Doublehand changes ready and attacks.
        foreach (var source in new[] { "1h", "2w" })
        {
            mappings.Should().NotContainKey(source + "parryl");
            mappings.Should().NotContainKey(source + "parryr");
        }
        mappings.Values.Should().NotContain(value => mappings.ContainsKey(value));

        Grip.ApplyTransition(0, 1, false, Replace);
        mappings.Should().HaveCount(4);
        mappings["dodges"].Should().Be("custom_dodge");
        mappings["plpause1"].Should().Be("native_hold");
    }

    [Test]
    public void SwitchingToDoublehandPreservesBothNativeParriesAndExistingOwners()
    {
        var mappings = new Dictionary<string, string>
        {
            ["1hparryl"] = "existing_parry_owner",
            ["1hparryr"] = "existing_other_parry",
            ["2wparryl"] = "existing_dual_parry"
        };

        void Replace(string source, string destination)
        {
            if (destination.Length == 0) mappings.Remove(source);
            else mappings[source] = destination;
        }

        Grip.ApplyTransition(1, 0, false, Replace);
        mappings["1hreadyr"].Should().Be("2hreadyr");
        mappings["1hslashl"].Should().Be("2hslashl");
        mappings["1hparryl"].Should().Be("existing_parry_owner");
        mappings["1hparryr"].Should().Be("existing_other_parry");
        mappings["2wparryl"].Should().Be("existing_dual_parry");
        mappings.Should().NotContainKey("2wparryr");

        Grip.ApplyTransition(0, 1, false, Replace);
        mappings.Should().HaveCount(3);
        mappings["1hparryl"].Should().Be("existing_parry_owner");
        mappings["1hparryr"].Should().Be("existing_other_parry");
        mappings["2wparryl"].Should().Be("existing_dual_parry");
    }

    [Test]
    public void QueuedSwingStaysOwnedUntilReleaseAndThenGripReapplies()
    {
        var mappings = new Dictionary<string, string>();
        void Replace(string source, string destination)
        {
            if (destination.Length == 0) mappings.Remove(source);
            else mappings[source] = destination;
        }

        Grip.ApplyTransition(1, 0, false, Replace);
        foreach (var key in QueuedAttackAnimationPlayback.SwingKeys) mappings[key] = "queued_attack";
        Grip.ApplyTransition(0, 1, false, (source, destination) =>
        {
            if (!QueuedAttackAnimationPlayback.SwingKeys.Contains(source)) Replace(source, destination);
        });
        foreach (var key in QueuedAttackAnimationPlayback.SwingKeys) mappings[key].Should().Be("queued_attack");
        mappings.Should().NotContainKey("1hreadyr");

        foreach (var key in QueuedAttackAnimationPlayback.SwingKeys) mappings.Remove(key);
        Grip.ApplyTransition(1, 0, true, Replace);
        mappings["1hslashl"].Should().Be("2hslashl");
        mappings["2wstab"].Should().Be("2hstab");
        mappings.Should().NotContainKey("1hparryr");
        mappings.Should().NotContainKey("2wparryl");
    }

    [Test]
    public void ForceRefreshReappliesSelectionWithoutIntroducingStanceEmotes()
    {
        var mappings = new Dictionary<string, string>();
        Grip.ApplyTransition(1, 1, true, (source, destination) => mappings[source] = destination);
        mappings.Should().HaveCount(18);
        mappings.Keys.Should().OnlyContain(source => source.StartsWith("1h") || source.StartsWith("2w"));
        mappings.Keys.Should().NotContain(source => source == "dodges" || source == "plpause1" || source.EndsWith("parryl") || source.EndsWith("parryr"));
    }
}
