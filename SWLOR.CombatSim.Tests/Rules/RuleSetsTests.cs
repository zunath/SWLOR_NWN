using FluentAssertions;
using NUnit.Framework;
using SWLOR.CombatSim.Engine;
using SWLOR.CombatSim.Rules;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.CombatSim.Tests.Rules
{
    [TestFixture]
    public class RuleSetsTests
    {
        private string _directory;

        [SetUp]
        public void CreateTemporaryDirectory()
        {
            _directory = Path.Combine(Path.GetTempPath(), "combatsim-rules-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }

        [TearDown]
        public void DeleteTemporaryDirectory()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, true);
        }

        [TestCase("{ \"fpCostMultiplier\": -1 }", "FpCostMultiplier")]
        [TestCase("{ \"fpCostMultiplier\": 1e20 }", "FpCostMultiplier")]
        [TestCase("{ \"stmCostMultiplier\": 101 }", "StmCostMultiplier")]
        [TestCase("{ \"stmCostMultiplier\": NaN }", "StmCostMultiplier")]
        [TestCase("{ \"forceAffinityHealingCap\": 0.9 }", "ForceAffinityHealingCap")]
        [TestCase("{ \"recastOverrides\": { \"MedKit\": -2 } }", "RecastOverrides[MedKit]")]
        [TestCase("{ \"recastOverrides\": { \"Benevolance\": 10 } }", "Benevolance")]
        [TestCase("{ \"recastOverrides\": { \"benevolence\": 10 } }", "benevolence")]
        [TestCase("{ \"temporaryHpCapPercent\": -5 }", "TemporaryHpCapPercent")]
        [TestCase("{ \"convergenceDurationSeconds\": Infinity }", "ConvergenceDurationSeconds")]
        [TestCase("{ \"pvpCombatWindowSeconds\": 0 }", "PvpCombatWindowSeconds")]
        [TestCase("{ \"pvpHealingRamp\": [ { \"atSeconds\": 120, \"percent\": 150 } ] }", "PvpHealingRamp[0].Percent")]
        [TestCase("{ \"pvpDamageBackstop\": [ { \"atSeconds\": -1, \"percent\": 20 } ] }", "PvpDamageBackstop[0].AtSeconds")]
        [TestCase("{ \"revives\": 7 }", "Revives")]
        [TestCase("{ \"healStatMultiplierAtBaseline\": -0.5 }", "HealStatMultiplierAtBaseline")]
        [TestCase("{ \"healStatMultiplierAtCap\": 2.5 }", "HealStatMultiplierAtCap")]
        public void Load_RejectsValuesOutsideTheirRange_NamingFileAndValue(string json, string valueName)
        {
            var path = WriteRules("out-of-range.json", json);

            var act = () => RuleSets.Load(path);

            act.Should().Throw<InvalidDataException>().WithMessage($"*out-of-range.json*{valueName}*");
        }

        [Test]
        public void Load_RejectsAMisspelledSetting()
        {
            var path = WriteRules("typo.json", "{ \"fpCostMultipler\": 1.2 }");

            var act = () => RuleSets.Load(path);

            act.Should().Throw<InvalidDataException>().WithMessage("*typo.json*fpCostMultipler*");
        }

        [Test]
        public void Presets_HaveNoProblems()
        {
            foreach (var name in RuleSets.Names)
                RuleSets.Get(name).GetProblems().Should().BeEmpty(name);
        }

        [TestCase("null")]
        [TestCase("   ")]
        [TestCase("{ \"recastOverrides\": null }")]
        [TestCase("{ \"pvpHealingRamp\": null }")]
        [TestCase("{ \"pvpDamageBackstop\": [ null ] }")]
        [TestCase("{ \"fpCostMultiplier\": }")]
        [TestCase("{ \"fpCostMultiplier\": 1.2,, }")]
        public void Load_RejectsAFileThatWouldFailMidRun_NamingTheFile(string json)
        {
            var path = WriteRules("broken.json", json);

            var act = () => RuleSets.Load(path);

            act.Should().Throw<InvalidDataException>().WithMessage("*broken.json*");
        }

        [Test]
        public void Load_NamesAnUnnamedRuleSetAfterItsFile()
        {
            var path = WriteRules("cheaper-fp.json", "{ \"fpCostMultiplier\": 1.1 }");

            var rules = RuleSets.Load(path);

            rules.Name.Should().Be("cheaper-fp");
            rules.FpCostMultiplier.Should().Be(1.1f);
        }

        [Test]
        public void Load_ReadsBackAPresetWrittenAsJson()
        {
            var path = WriteRules("current.json", Newtonsoft.Json.JsonConvert.SerializeObject(RuleSets.Current()));

            var rules = RuleSets.Load(path);

            rules.Name.Should().Be(RuleSets.CurrentName);
            rules.PvpHealingRamp.Should().HaveCount(RuleSets.Current().PvpHealingRamp.Count);
        }

        private string WriteRules(string name, string json)
        {
            var path = Path.Combine(_directory, name);
            File.WriteAllText(path, json);
            return path;
        }

        [Test]
        public void Names_ListThePresets()
        {
            RuleSets.Names.Should().Equal("pre-tuning", "current");
        }

        [TestCase("Pre-Tuning")]
        [TestCase("CURRENT")]
        public void Get_FindsPresetsRegardlessOfCase(string name)
        {
            RuleSets.Get(name).Name.Should().Be(name.ToLowerInvariant());
        }

        [Test]
        public void Get_WithAnUnknownName_ListsTheKnownPresets()
        {
            var act = () => RuleSets.Get("nonexistent");

            act.Should().Throw<ArgumentException>().WithMessage("*nonexistent*pre-tuning*current*");
        }

        [Test]
        public void Get_ReturnsAFreshInstanceEachTime()
        {
            var first = RuleSets.Get("pre-tuning");
            first.RecastOverrides["Benevolence"] = 99f;

            RuleSets.Get("pre-tuning").RecastOverrides["Benevolence"].Should().Be(6f);
        }

        [Test]
        public void PreTuning_MatchesTheRulesBeforeTheTuning()
        {
            var rules = RuleSets.PreTuning();

            rules.ForceAffinityHealingCap.Should().Be(1.5f);
            rules.RecastOverrides.Should().Contain("Benevolence", 6f).And.Contain("MedKit", 6f).And.HaveCount(2);
            rules.TemporaryHpCapPercent.Should().BeNull();
            rules.ConvergenceDurationSeconds.Should().Be(30f);
            rules.HarmonyInstantHealsOnly.Should().BeFalse();
            rules.HarmonyCooldownSeconds.Should().Be(0f);
            rules.HostileAbilityDelaySeconds.Should().Be(0f);
            rules.FpCostMultiplier.Should().Be(1f / 1.2f);
            rules.StmCostMultiplier.Should().Be(1f);
            rules.Revives.Should().Be(ReviveRule.Unrestricted);
            rules.PvpHealingMultiplier.Should().Be(1f);
            rules.PvpHealingRamp.Should().BeEmpty();
            rules.PvpDamageBackstop.Should().BeEmpty();
        }

        [Test]
        public void PreTuning_SizesHealsAsAPercentWithTheOldWillpowerBonus()
        {
            var rules = RuleSets.PreTuning();

            rules.FlatHeals.Should().BeFalse("every heal was a percent of the target's max HP");
            rules.HealStatMultiplierAtBaseline.Should().Be(1f);
            rules.HealStatMultiplierAtCap.Should().Be(1.25f, "Willpower added up to 25%");
        }

        [Test]
        public void Current_SizesHealsAsTheGameDoes()
        {
            var rules = RuleSets.Current();

            rules.FlatHeals.Should().BeTrue();
            rules.HealStatMultiplierAtBaseline.Should().Be(AbilityEffectScalingService.RestorativeMultiplierAtBaseline);
            rules.HealStatMultiplierAtCap.Should().Be(AbilityEffectScalingService.RestorativeMultiplierAtCap);
            HealFormula.From(rules).Should().Be(HealFormula.Game);
        }

        [Test]
        public void Load_ReadsTheHealFormula()
        {
            var path = WriteRules("flat.json", "{ \"flatHeals\": true, \"healStatMultiplierAtBaseline\": 0.625 }");

            var rules = RuleSets.Load(path);

            rules.FlatHeals.Should().BeTrue();
            rules.HealStatMultiplierAtBaseline.Should().Be(0.625f);
            rules.HealStatMultiplierAtCap.Should().Be(1.25f);
        }

        [Test]
        public void Current_ContainsThePveHealingCostAndFixChanges()
        {
            var rules = RuleSets.Current();

            rules.ForceAffinityHealingCap.Should().Be(1.25f);
            // The new recasts and FP costs are in the game data the catalog reads.
            rules.RecastOverrides.Should().BeEmpty();
            rules.TemporaryHpCapPercent.Should().Be(50f);
            rules.ConvergenceDurationSeconds.Should().Be(20f);
            rules.HarmonyInstantHealsOnly.Should().BeTrue();
            rules.HarmonyCooldownSeconds.Should().Be(6f);
            rules.FpCostMultiplier.Should().Be(1f);
            rules.StmCostMultiplier.Should().Be(1f);
            rules.CostSkillThreshold.Should().Be(28);
            rules.Revives.Should().Be(ReviveRule.BlockedInPvpLimitedInPve);
            rules.RefuseHitPointCostsAtOneHitPoint.Should().BeTrue();
            rules.ScaleHitPointSpendRestoreToHitPointsLost.Should().BeTrue();
            rules.HostileAbilityDelaySeconds.Should().Be(HostileAbilityDelay.Seconds);
        }

        [Test]
        public void PreTuning_HasNoPvpHealingOrDamageRules()
        {
            var rules = RuleSets.PreTuning();

            rules.PvpHealingMultiplier.Should().Be(1f);
            rules.PvpTemporaryHpMultiplier.Should().Be(1f);
            rules.PvpHealingRamp.Should().BeEmpty();
            rules.PvpDamageBackstop.Should().BeEmpty();
        }

        [Test]
        public void Current_TakesThePvpRulesFromTheGame()
        {
            var current = RuleSets.Current();

            current.PvpHealingMultiplier.Should().Be(1f, "there is no flat PvP healing cut");
            current.PvpTemporaryHpMultiplier.Should().Be(1f, "shields are not cut");
            current.PvpCombatWindowSeconds.Should().Be(PvpCombatRules.CombatWindowSeconds);
            current.PvpHealingRamp.Select(s => (s.AtSeconds, s.Percent))
                .Should().Equal((120f, 10f), (150f, 20f), (180f, 30f), (210f, 45f), (240f, 60f));
            current.PvpDamageBackstop.Select(s => (s.AtSeconds, s.Percent))
                .Should().Equal((180f, 20f), (210f, 40f), (240f, 60f), (270f, 80f), (300f, 100f));
            current.PvpHealingRamp.Select(s => (s.AtSeconds, (int)s.Percent)).Should().Equal(
                PvpCombatRules.HealingReductionSteps.Select(step => (step.AtSeconds, step.Percent)));
            current.PvpDamageBackstop.Select(s => (s.AtSeconds, (int)s.Percent)).Should().Equal(
                PvpCombatRules.DamageIncreaseSteps.Select(step => (step.AtSeconds, step.Percent)));
        }
    }
}
