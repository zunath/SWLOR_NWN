using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of the ship combat stats, a part of the space service: a pilot's level is their Piloting rank from the database,
/// an NPC's (and a DM's) the level of its NPC stats; accuracy and evasion add the ship's own bonus to three times Agility, the
/// attack uses the attack stat (Willpower in place of Perception when the pilot may and it is higher), the defense Vitality.
/// The engine is a fake, the database is in memory, and the stay part and the stat service are scripted.
/// </summary>
[TestFixture]
public class SpaceCombatStatServiceTests
{
    private const uint Pilot = 101;
    private const uint Raider = 111;
    private const uint Dm = 121;
    private const uint Drifter = 131;

    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private InMemoryDBService _db = null!;
    private readonly Dictionary<uint, ShipStatus> _ships = new();
    private readonly Dictionary<(uint Creature, AbilityType Ability), int> _abilities = new();
    private readonly Dictionary<uint, int> _npcLevels = new();
    private int _willpowerAdjustment;
    private SpaceCombatStatService _stats = null!;

    [SetUp]
    public void SetUp()
    {
        _ships.Clear();
        _abilities.Clear();
        _npcLevels.Clear();
        _willpowerAdjustment = 0;

        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! is Pilot or Dm);
        _engine.SetReturnHandler("GetIsDM", args => (uint)args[0]! == Dm);
        _engine.SetReturnHandler("GetObjectUUID", args => $"uuid-{(uint)args[0]!}");
        _engine.SetReturnHandler("GetAbilityScore", args =>
            _abilities.TryGetValue(((uint)args[0]!, (AbilityType)args[1]!), out var score) ? score : 10);
        _scope = NWScriptRuntime.Override(_engine);

        var pilot = new Player($"uuid-{Pilot}");
        pilot.Skills[SkillType.Piloting] = new PlayerSkill { Rank = 20 };
        _db = new InMemoryDBService().With(pilot);

        var space = ScriptedProxy.Create<ISpaceService>(out var scriptedSpace);
        scriptedSpace.On("GetShipStatus", args => _ships.TryGetValue((uint)args[0]!, out var status) ? status : null);
        var stat = ScriptedProxy.Create<IStatService>(out var scriptedStat);
        scriptedStat.On("GetNPCStats", args => new NPCStats { Level = _npcLevels[(uint)args[0]!] });
        scriptedStat.On("GetStatAdjustment", args =>
            (StatType)args[1]! == StatType.UseWillpowerForPilotingModuleEffectiveness ? _willpowerAdjustment : 0);

        _stats = new SpaceCombatStatService(_db, stat, space);
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    [Test]
    public void CalculateChanceToHit_RollsTheAttackersAccuracyAgainstTheDefendersEvasion()
    {
        _ships[Pilot] = new ShipStatus { Accuracy = 5, Evasion = 40 };
        _ships[Raider] = new ShipStatus { Accuracy = 40, Evasion = 3 };
        _abilities[(Pilot, AbilityType.Agility)] = 12;
        _abilities[(Raider, AbilityType.Agility)] = 9;
        _npcLevels[Raider] = 15;

        // Accuracy 12 * 3 + Piloting 20 + 5 = 61; evasion 9 * 3 + level 15 + 3 = 45.
        _stats.CalculateChanceToHit(Pilot, Raider).Should().Be(CombatRules.CalculateHitRate(61, 45, 0));
        // Accuracy 9 * 3 + 15 + 40 = 82; evasion 12 * 3 + 20 + 40 = 96.
        _stats.CalculateChanceToHit(Raider, Pilot).Should().Be(CombatRules.CalculateHitRate(82, 96, 0));
    }

    [Test]
    public void CalculateChanceToHit_IsZeroWhenEitherSideHasNoShip()
    {
        _ships[Pilot] = new ShipStatus { Accuracy = 5, Evasion = 5 };

        _stats.CalculateChanceToHit(Pilot, Drifter).Should().Be(0, "the defender has no ship");
        _stats.CalculateChanceToHit(Drifter, Pilot).Should().Be(0, "the attacker has no ship");
        _db.Reads.Should().BeEmpty("no level is read without both ships");
    }

    [Test]
    public void GetShipAttack_AddsTwiceTheLevelThePerceptionAndTheBonusToEight()
    {
        _abilities[(Pilot, AbilityType.Perception)] = 14;
        _abilities[(Raider, AbilityType.Perception)] = 11;
        _npcLevels[Raider] = 15;

        _stats.GetShipAttack(Pilot, 3).Should().Be(8 + 2 * 20 + 14 + 3);
        _stats.GetShipAttack(Raider, 0).Should().Be(8 + 2 * 15 + 11);
    }

    [Test]
    public void A_DM_is_levelled_by_its_NPC_stats_not_a_player_record()
    {
        _abilities[(Dm, AbilityType.Perception)] = 10;
        _abilities[(Dm, AbilityType.Vitality)] = 10;
        _npcLevels[Dm] = 7;

        _stats.GetShipAttack(Dm, 0).Should().Be(8 + 2 * 7 + 10);
        _stats.GetShipDefense(Dm, 0).Should().Be(8 + 15 + 7);
        _db.Reads.Should().BeEmpty();
    }

    [Test]
    public void GetShipDefense_AddsOneAndAHalfVitalityTheLevelAndTheBonusToEight_RoundedDown()
    {
        _abilities[(Pilot, AbilityType.Vitality)] = 11;
        _abilities[(Raider, AbilityType.Vitality)] = 12;
        _npcLevels[Raider] = 15;

        _stats.GetShipDefense(Pilot, 2).Should().Be(46, "8 + 16.5 + 20 + 2 = 46.5");
        _stats.GetShipDefense(Raider, 0).Should().Be(8 + 18 + 15);
    }

    [TestCase(14, 10, 1, 14, TestName = "GetAttackStat_UsesWillpowerWhenThePilotMayAndItIsHigher")]
    [TestCase(14, 10, 0, 10, TestName = "GetAttackStat_UsesPerceptionWithoutTheWillpowerAdjustment")]
    [TestCase(10, 10, 1, 10, TestName = "GetAttackStat_UsesPerceptionWhenWillpowerIsNotHigher")]
    public void GetAttackStat(int willpower, int perception, int adjustment, int expected)
    {
        _abilities[(Pilot, AbilityType.Willpower)] = willpower;
        _abilities[(Pilot, AbilityType.Perception)] = perception;
        _willpowerAdjustment = adjustment;

        _stats.GetAttackStat(Pilot).Should().Be(expected);
        _stats.GetShipAttack(Pilot, 0).Should().Be(8 + 2 * 20 + expected, "the attack reads the same stat");
    }
}
