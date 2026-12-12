using System.IO;
using System.Linq;
using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

public class GripTests
{
    [TestCase(0, 0)]
    [TestCase(1, 0)]
    [TestCase(2, 0)]
    [TestCase(3, 1)]
    [TestCase(4, 1)]
    public void DoublehandRankAutomaticallySelectsStyle(int rank, int expected)
    {
        Grip.GetMode(rank, BaseItem.Lightsaber, false).Should().Be(expected);
    }

    [Test]
    public void DoublehandPurchaseAndRefundTriggerAnimationRefresh()
    {
        // BuildPerks resolves feat icons via the native engine. Verify the actual
        // registration wiring without initializing NWN.Core in the unit test.
        const string path = "SWLOR.Game.Server/Feature/PerkDefinition/ArmorPerkDefinition.cs";
        for (var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
             directory != null; directory = directory.Parent)
        {
            var file = Path.Combine(directory.FullName, path);
            if (!File.Exists(file)) continue;

            var source = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetCompilationUnitRoot();
            var build = source.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Single(method => method.Identifier.Text == "BuildPerks");
            build.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Should().ContainSingle(call => call.Expression.ToString() == "Doublehand");

            var definition = source.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Single(method => method.Identifier.Text == "Doublehand");
            var calls = definition.DescendantNodes().OfType<InvocationExpressionSyntax>().ToArray();
            calls.Should().ContainSingle(call => call.Expression.ToString() == "_builder.Create" &&
                call.ArgumentList.Arguments.Any(argument => argument.Expression.ToString() == "PerkType.Doublehand"));
            foreach (var trigger in new[] { "TriggerPurchase", "TriggerRefund" })
            {
                var registration = calls.Single(call =>
                    call.Expression is MemberAccessExpressionSyntax member && member.Name.Identifier.Text == trigger);
                registration.ArgumentList.Arguments.Should().ContainSingle()
                    .Which.Expression.ToString().Should().Be("Grip." + nameof(Grip.OnDoublehandRankChanged));
            }
            return;
        }

        Assert.Fail("Could not locate ArmorPerkDefinition.cs to verify Doublehand trigger wiring.");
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
        Grip.GetMode(3, weapon, false).Should().Be(expected);
        Grip.GetMode(0, weapon, false).Should().Be(0);
        Grip.GetMode(1, weapon, false).Should().Be(0);
        Grip.GetMode(2, weapon, false).Should().Be(0);
        Grip.GetMode(3, weapon, true).Should().Be(0);
        Grip.GetMode(3, null, false).Should().Be(0);
    }

    [TestCase(BaseItem.Lightsaber)]
    [TestCase(BaseItem.Longsword)]
    [TestCase(BaseItem.Electroblade)]
    public void DowngradingDoublehandIIIToIIClearsTwoHandedMappings(BaseItem weapon)
    {
        var mappings = new Dictionary<string, string> { ["dodges"] = "custom_dodge" };
        void Replace(string source, string destination)
        {
            if (destination.Length == 0) mappings.Remove(source);
            else mappings[source] = destination;
        }

        var applied = Grip.GetMode(3, weapon, false);
        Grip.ApplyTransition(applied, 0, true, Replace);
        mappings.Should().HaveCount(23);

        var desired = Grip.GetMode(2, weapon, false);
        Grip.ApplyTransition(desired, applied, true, Replace);
        mappings.Should().ContainSingle().Which.Should()
            .Be(new KeyValuePair<string, string>("dodges", "custom_dodge"));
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
        // Both parry directions use stock two-handed clips while Doublehand is active.
        foreach (var source in new[] { "1h", "2w" })
        {
            mappings[source + "parryl"].Should().Be("2hparryl");
            mappings[source + "parryr"].Should().Be("2hparryr");
        }
        mappings.Values.Should().NotContain(value => mappings.ContainsKey(value));

        Grip.ApplyTransition(0, 1, false, Replace);
        mappings.Should().HaveCount(4);
        mappings["dodges"].Should().Be("custom_dodge");
        mappings["plpause1"].Should().Be("native_hold");
    }

    [Test]
    public void DoublehandMapsBothParriesAndClearsThemWhenDisabled()
    {
        var mappings = new Dictionary<string, string>();
        void Replace(string source, string destination)
        {
            if (destination.Length == 0) mappings.Remove(source);
            else mappings[source] = destination;
        }

        Grip.ApplyTransition(1, 0, false, Replace);
        foreach (var source in new[] { "1h", "2w" })
        {
            mappings[source + "parryl"].Should().Be("2hparryl");
            mappings[source + "parryr"].Should().Be("2hparryr");
        }

        Grip.ApplyTransition(0, 1, false, Replace);
        mappings.Should().BeEmpty();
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
        mappings["1hparryr"].Should().Be("2hparryr");
        mappings["2wparryl"].Should().Be("2hparryl");
    }

    [Test]
    public void ForceRefreshReappliesSelectionWithoutIntroducingStanceEmotes()
    {
        var mappings = new Dictionary<string, string>();
        Grip.ApplyTransition(1, 1, true, (source, destination) => mappings[source] = destination);
        mappings.Should().HaveCount(22);
        mappings.Keys.Should().OnlyContain(source => source.StartsWith("1h") || source.StartsWith("2w"));
        mappings.Keys.Should().NotContain(source => source == "dodges" || source == "plpause1");
    }
}
