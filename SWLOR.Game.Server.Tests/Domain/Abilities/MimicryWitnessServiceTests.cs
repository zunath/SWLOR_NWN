using FluentAssertions;
using NUnit.Framework;
using Random = SWLOR.Game.Server.Domain.Foundation.Random;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The Mimicry witness and learn code: witnessing a technique, observation XP, the learn roll when the creature dies, the sweep of
/// witness entries, the boot handler that schedules it, and the learn-all tool. The technique catalog it reads is the stay-part's
/// (<see cref="MimicryServiceTests"/>); the world is <see cref="MimicryTestBase"/>. The engine and the NWNX plugins are recording
/// fakes, the database an in-memory one.
/// </summary>
[TestFixture]
public class MimicryWitnessServiceTests : MimicryTestBase
{
    private void WitnessSetup(int rank = 20, int rankRequired = 0)
    {
        Technique(Fire1, rank: rankRequired, source: NpcFire1);
        _db.With(NewPlayer(rank, analyzer: 1));
        _mimicry.Techniques.CacheData();
        _mimicry.PerkLevels[PerkType.CombatAnalyzer] = 1;
        _nearby.Add(Player);
    }

    [Test]
    public void OnCreatureAbilityUsed_RecordsTheTechniqueForAnAnalyzingPlayerOnce()
    {
        WitnessSetup();

        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);

        Messages().Should().ContainSingle().Which.Should().Contain("records Technique 3001");
    }

    [Test]
    public void OnCreatureAbilityUsed_WarnsWhenTheTechniqueIsBeyondTheAnalysisLevel()
    {
        WitnessSetup(rank: 2, rankRequired: 5);

        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);

        Messages().Should().BeEmpty();
        _warnings.Should().Equal($"MIMICRY_RANK_{(int)Fire1}");
    }

    [Test]
    public void OnCreatureAbilityUsed_IgnoresPlayersCreaturesAndFeatsThatTeachNothing()
    {
        WitnessSetup();

        _mimicry.Witness.OnCreatureAbilityUsed(ObjectInvalid, NpcFire1);
        _mimicry.Witness.OnCreatureAbilityUsed(Player, NpcFire1);
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, Plain);
        _invalid.Add(Npc);
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);

        Messages().Should().BeEmpty();
    }

    [Test]
    public void OnCreatureAbilityUsed_IgnoresATechniqueWhoseDetailIsGoneAndPlayersControlledByDms()
    {
        WitnessSetup();
        _controlledByDm.Add(Player);

        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);

        Messages().Should().BeEmpty();
        _mimicry.Abilities.Remove(Fire1);
        _controlledByDm.Clear();
        _mimicry.Techniques.CacheData();
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);
        Messages().Should().BeEmpty();
    }

    [Test]
    public void OnCreatureAbilityUsed_IgnoresPlayersOutOfRangeInAnotherAreaOrWithoutTheAnalyzerOrWhoKnowTheTechnique()
    {
        WitnessSetup();
        _engine.SetReturn("GetDistanceBetween", 20f);
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);
        _engine.SetReturn("GetDistanceBetween", 5f);

        _playerArea = Area + 1;
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);
        _playerArea = Area;

        _mimicry.PerkLevels[PerkType.CombatAnalyzer] = 0;
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);
        _mimicry.PerkLevels[PerkType.CombatAnalyzer] = 1;

        Record.LearnedTechniques[Fire1] = DateTime.UtcNow;
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);

        Messages().Should().BeEmpty();
    }

    [Test]
    public void OnCreatureDeath_LetsAWitnessLearnTheTechniqueAndPaysTheLearningXp()
    {
        WitnessSetup();
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);
        _engine.ClearCalls();
        _self = Npc;
        SeedLearnRoll(succeeds: true, chance: 20 + 2 * 20);

        _mimicry.Witness.OnCreatureDeath();

        Record.LearnedTechniques.Should().ContainKey(Fire1);
        _db.Saved.Should().Contain(Record);
        Messages().Should().ContainSingle().Which.Should().Contain("You learned the technique: Technique 3001!");
        _mimicry.Witness.XpGrants.Should().ContainSingle().Which.Should().Be((Player, SkillType.Mimicry, 400, false, Npc));
        _playerPlugin.CallsTo("PlaySound").Should().ContainSingle().Which.Arguments[1].Should().Be("gui_prompt");
    }

    [Test]
    public void OnCreatureDeath_WarnsWhenTheDecodeRollFailsAndForgetsTheWitnesses()
    {
        WitnessSetup();
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);
        _self = Npc;
        SeedLearnRoll(succeeds: false, chance: 60);

        _mimicry.Witness.OnCreatureDeath();

        Record.LearnedTechniques.Should().BeEmpty();
        _warnings.Should().Contain($"MIMICRY_DECODE_{(int)Fire1}");
        _mimicry.Witness.XpGrants.Should().BeEmpty();

        _warnings.Clear();
        _mimicry.Witness.OnCreatureDeath();
        _warnings.Should().BeEmpty("the witness entry is cleared on death");
    }

    [Test]
    public void OnCreatureDeath_SkipsWitnessesWhoCannotLearnRightNow()
    {
        WitnessSetup();
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);
        _self = Npc;
        SeedLearnRoll(succeeds: true, chance: 60);

        _playerDead = true;
        _mimicry.Witness.OnCreatureDeath();
        Record.LearnedTechniques.Should().BeEmpty();
    }

    [TestCase("hp")]
    [TestCase("area")]
    [TestCase("dm")]
    [TestCase("learned")]
    [TestCase("rank")]
    [TestCase("unwitnessed")]
    public void TryLearn_IsSkippedWhen(string reason)
    {
        WitnessSetup();
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);
        _self = Npc;
        SeedLearnRoll(succeeds: true, chance: 60);
        switch (reason)
        {
            case "hp": _playerHitPoints = 0; break;
            case "area": _playerArea = Area + 1; break;
            case "dm": _isDm = true; break;
            case "learned": Record.LearnedTechniques[Fire1] = DateTime.UtcNow; break;
            case "rank": Record.Skills[SkillType.Mimicry].Rank = 0; _mimicry.Abilities[Fire1].MimicrySkillRequirement = 9; break;
            case "unwitnessed": _nearby.Clear(); _nearby.Add(Bystander); break;
        }
        var before = Record.LearnedTechniques.Count;

        _mimicry.Witness.OnCreatureDeath();

        Record.LearnedTechniques.Count.Should().Be(before);
        _mimicry.Witness.XpGrants.Should().BeEmpty();
    }

    [Test]
    public void OnCreatureDeath_DoesNothingForACreatureNobodyWitnessed()
    {
        WitnessSetup();
        _self = Npc;

        _mimicry.Witness.OnCreatureDeath();

        _engine.CountOf("GetFirstPC").Should().Be(0);
    }

    [TestCase(0, 10, 0, 10, 20 + 2 * -10 + 0 + 0)]
    [TestCase(20, 10, 2, 10, 20 + 2 * 10 + 20 + 0)]
    [TestCase(10, 0, 1, 15, 20 + 20 + 10 + 5)]
    [TestCase(50, 0, 3, 30, 75)]
    public void CalculateLearnChance_ScalesWithRankPerkAndPerceptionAndIsCapped(
        int rank, int required, int patternRecognition, int perception, int expected)
    {
        _mimicry.Witness.CalculateLearnChance(rank, required, patternRecognition, perception).Should().Be(expected);
    }

    [Test]
    public void CalculateLearnChance_IgnoresPerceptionBelowTheBaseline()
    {
        _mimicry.Witness.CalculateLearnChance(5, 5, 0, 3).Should().Be(20);
    }

    // ---- Observation XP -------------------------------------------------------------------------------------------

    [Test]
    public void CalculateAnalysisXP_IsFivePercentOfTheRankRelativeXpCappedAtThirty()
    {
        _mimicry.Witness.CalculateAnalysisXP(20, 10).Should().Be(Math.Min(30, 1000 * 5 / 100));
        _mimicry.Witness.CalculateAnalysisXP(15, 10).Should().Be(500 * 5 / 100);
        _mimicry.Witness.CalculateAnalysisXP(20, 10).Should().BeLessThanOrEqualTo(30);
        var maxRank = SkillType.Mimicry.GetAttribute<SkillType, SkillAttribute>().MaxRank;
        _mimicry.Witness.CalculateAnalysisXP(60, maxRank).Should().Be(0, "mastered Mimicry earns no observation XP");
    }

    private void Observe()
    {
        WitnessSetup();
        _mimicry.Witness.CombatPoints = true;
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);
    }

    [Test]
    public void CombatPointXPDistributed_PaysTheObservationXpOnceWithoutBonuses()
    {
        Observe();
        _self = Player;
        _mimicry.Witness.NpcLevel = 30;

        _mimicry.Witness.CombatPointXPDistributed();
        _mimicry.Witness.CombatPointXPDistributed();

        var expected = _mimicry.Witness.CalculateAnalysisXP(30, 20);
        expected.Should().BeGreaterThan(0);
        _mimicry.Witness.XpGrants.Should().ContainSingle().Which.Should().Be((Player, SkillType.Mimicry, expected, true, Npc));
    }

    [Test]
    public void CombatPointXPDistributed_PaysNothingToAPlayerWhoWasNotObserving()
    {
        Observe();
        _self = Bystander;
        _db.With(new Player { Id = "uuid-1002" });

        _mimicry.Witness.CombatPointXPDistributed();

        _mimicry.Witness.XpGrants.Should().BeEmpty();
    }

    [Test]
    public void CombatPointXPDistributed_PaysNothingWhenTheAnalyzerWasLostOrXpIsZero()
    {
        Observe();
        _self = Player;
        _mimicry.PerkLevels[PerkType.CombatAnalyzer] = 0;
        _mimicry.Witness.CombatPointXPDistributed();
        _mimicry.Witness.XpGrants.Should().BeEmpty();

        Observe();
        _mimicry.PerkLevels[PerkType.CombatAnalyzer] = 1;
        Record.Skills[SkillType.Mimicry].Rank = SkillType.Mimicry.GetAttribute<SkillType, SkillAttribute>().MaxRank;
        _mimicry.Witness.CombatPointXPDistributed();
        _mimicry.Witness.XpGrants.Should().BeEmpty();
    }

    [Test]
    public void OnCreatureAbilityUsed_RecordsNoObservationWithoutCombatPointsOrTheAnalyzer()
    {
        WitnessSetup();
        _mimicry.Witness.CombatPoints = false;
        _mimicry.Witness.OnCreatureAbilityUsed(Npc, NpcFire1);
        _self = Player;
        _mimicry.Witness.CombatPointXPDistributed();

        _mimicry.Witness.XpGrants.Should().BeEmpty();
    }

    [Test]
    public void ClearAnalysisOnPlayerExit_DropsTheLeavingPlayersObservationCredit()
    {
        Observe();
        _exiting = Player;

        _mimicry.Witness.ClearAnalysisOnPlayerExit();
        _self = Player;
        _mimicry.Witness.CombatPointXPDistributed();

        _mimicry.Witness.XpGrants.Should().BeEmpty();
    }

    [Test]
    public void ClearAnalysisOnPlayerExit_IgnoresCreaturesAndDms()
    {
        Observe();
        _exiting = Npc;
        _mimicry.Witness.ClearAnalysisOnPlayerExit();
        _exiting = Player;
        _isDm = true;
        _mimicry.Witness.ClearAnalysisOnPlayerExit();
        _isDm = false;
        _mimicry.Witness.NpcLevel = 30;

        _mimicry.Witness.CombatPointXPDistributed();

        _mimicry.Witness.XpGrants.Should().ContainSingle("the credit was never dropped");
    }

    [Test]
    public void TheScheduledSweep_ForgetsWitnessesAndObserversOfCreaturesThatAreGone()
    {
        Observe();
        _mimicry.Witness.ScheduleWitnessSweep();
        _invalid.Add(Npc);

        _mimicry.Witness.Scheduled[0].Task();
        _invalid.Clear();
        _self = Npc;
        _mimicry.Witness.OnCreatureDeath();

        _engine.CountOf("GetFirstPC").Should().Be(1, "only the initial witness lookup ran; the death found no entry");
    }

    [Test]
    public void TheScheduledSweep_ForgetsObserversOfDeadCreaturesAndKeepsLivingOnes()
    {
        Observe();
        _mimicry.Witness.ScheduleWitnessSweep();
        _engine.SetReturnHandler("GetIsDead", args => (uint)args[0]! == Npc);
        _mimicry.Witness.Scheduled[0].Task();
        _self = Player;
        _mimicry.Witness.NpcLevel = 30;

        _mimicry.Witness.CombatPointXPDistributed();

        _mimicry.Witness.XpGrants.Should().BeEmpty();
    }

    // ---- Granting, slots and equipping ----------------------------------------------------------------------------

    [Test]
    public void GrantAllTechniques_MarksEveryUnlearnedTechniqueAsLearned()
    {
        Technique(Fire1);
        Technique(Ice1);
        Record.LearnedTechniques[Fire1] = DateTime.UtcNow;
        _mimicry.Techniques.CacheData();

        _mimicry.Witness.GrantAllTechniques(Player).Should().Be(1);
        Record.LearnedTechniques.Keys.Should().BeEquivalentTo(new[] { Fire1, Ice1 });
        _db.Saved.Should().ContainSingle();

        _mimicry.Witness.GrantAllTechniques(Player).Should().Be(0);
        _db.Saved.Should().ContainSingle("nothing changed the second time");
    }

    [Test]
    public void GrantAllTechniques_RefusesCreaturesAndDms()
    {
        Technique(Fire1);
        _mimicry.Techniques.CacheData();

        _mimicry.Witness.GrantAllTechniques(Npc).Should().Be(0);
        _isDm = true;
        _mimicry.Witness.GrantAllTechniques(Player).Should().Be(0);
    }

    // ---- The sweep schedule and the carried tables ----------------------------------------------------------------

    [Test]
    public void ScheduleWitnessSweep_SchedulesTheSweepEveryFiveMinutesOnce()
    {
        _mimicry.Witness.ScheduleWitnessSweep();
        _mimicry.Witness.ScheduleWitnessSweep();

        _mimicry.Witness.Scheduled.Should().ContainSingle().Which.Interval.Should().Be(TimeSpan.FromMinutes(5));
    }

    [Test]
    public void ScheduleWitnessSweep_IsARerunHandlerOnTheCacheEventThatCacheDataDoesNotCall()
    {
        var method = typeof(MimicryWitnessService).GetMethod(nameof(MimicryWitnessService.ScheduleWitnessSweep))!;

        method.GetCustomAttributes(typeof(BootPhaseAttribute), false).Cast<BootPhaseAttribute>().Should().ContainSingle()
            .Which.Reload.Should().Be(BootReload.Rerun);
        method.GetCustomAttributes(typeof(NWNEventHandler), false).Cast<NWNEventHandler>().Should().ContainSingle()
            .Which.Script.Should().Be(ScriptName.OnModuleCacheAfter);

        Technique(Fire1);
        _mimicry.Techniques.CacheData();
        _mimicry.Witness.Scheduled.Should().BeEmpty("the stay-part's cache no longer schedules the sweep");
    }

    [Test]
    public void ANewInstance_SchedulesItsOwnSweep()
    {
        _mimicry.Witness.ScheduleWitnessSweep();
        var next = new TestMimicry(_db, FacadeForwarder.For<IQuickCastService>(), FacadeForwarder.For<IDMPresenceService>(), FacadeForwarder.For<IPlayerFeedbackService>(), FacadeForwarder.For<IGuiService>());

        next.Witness.ScheduleWitnessSweep();

        next.Witness.Scheduled.Should().ContainSingle("each build schedules its own sweep once");
    }

    [Test]
    public void TheCarriedTables_AreMarkedAsCarriedFromTheStayPart()
    {
        foreach (var name in new[] { "_witnesses", "_analysisObservers" })
        {
            var field = typeof(MimicryWitnessService).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            field.GetCustomAttributes(typeof(ReloadStateAttribute), false).Cast<ReloadStateAttribute>().Should().ContainSingle()
                .Which.Kind.Should().Be(ReloadStateKind.Carried);
            field.GetCustomAttributes(typeof(ReloadCarriedFromAttribute), false).Cast<ReloadCarriedFromAttribute>().Should().ContainSingle()
                .Which.FormerOwner.Should().Be("SWLOR.Game.Server.Domain.Abilities.MimicryService");
        }
    }
}
