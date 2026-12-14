using System.Collections;
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using static SWLOR.Game.Server.Tests.Service.DMPossessionHarness;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Runs the production combat point flow from CombatPoint.cs against the engine model of DM possession: a creature a
/// DM possesses passes GetIsPC but has no player record, so it must never earn combat points, and a kill must still
/// pay every other contributor and clear its trackers.
/// </summary>
public class CombatPointDeathXPTests
{
    private const uint DM = 1;
    private const uint PossessedCreature = 2;
    private const uint FirstPlayer = 3;
    private const uint SecondPlayer = 4;
    private const uint Npc = 50;
    private const uint Area = 100;

    private DMPossessionHarness _harness = null!;

    [OneTimeSetUp]
    public void CompileProductionCombatPointFlow()
    {
        const string path = "Service/CombatPoint.cs";
        _harness = Compile($$"""
            public enum SkillType { Invalid, OneHanded, Armor, Mimicry, BeastMastery }
            public enum CombatPointCategoryType { Weapon, Exempt }
            public enum LogGroup { Error }
            public enum BodyFrame { Humanoid, Astromech }
            public sealed class PlayerSkill { public int Rank; }
            public sealed class Player { public Dictionary<SkillType, PlayerSkill> Skills = new(); public BodyFrame BodyFrame; }
            public sealed class NPCStats { public int Level = 10; }
            public sealed class SkillDetail { public CombatPointCategoryType CombatPointCategory; }

            public static class DB
            {
                public static readonly Dictionary<string, Player> Records = new();
                public static T Get<T>(string id) where T : class => Records.TryGetValue(id, out var record) ? (T)(object)record : null;
            }

            public static class Stat { public static NPCStats GetNPCStats(uint npc) => new(); }
            public static class Space { public static bool IsPlayerInSpaceMode(uint player) => false; }
            public static class ShipKillXpRules { public static float GetRange(bool inSpace) => 40.0f; }
            public static class EdictEffects { public static int GetHuntingGroundsPoints(Player dbPlayer, uint area) => 0; }
            public static class Race { public static BodyFrame GetBodyFrame(uint creature) => BodyFrame.Humanoid; }
            public static class SkillBodyFrames
            {
                public static SkillType GetDefenseSkill(BodyFrame frame) => SkillType.Armor;
                public static SkillType GetTrainedSkill(SkillType skill, BodyFrame frame) => skill;
            }

            public static class Skill
            {
                public static readonly List<(uint Player, SkillType Skill, int XP)> Awards = new();
                public static uint ThrowFor = OBJECT_INVALID;
                public static SkillDetail GetSkillDetails(SkillType skill) => new()
                {
                    CombatPointCategory = skill == SkillType.Armor ? CombatPointCategoryType.Exempt : CombatPointCategoryType.Weapon,
                };
                public static int GetDeltaXP(int delta) => 100;
                public static int GiveSkillXP(uint player, SkillType skill, int xp, bool ignoreBonuses = false,
                    bool applyHenchmanPenalty = true, uint xpMessageSource = OBJECT_INVALID, int extraBonusPoints = 0)
                {
                    if (player == ThrowFor)
                        throw new InvalidOperationException("Award failed.");
                    Awards.Add((player, skill, xp));
                    return xp;
                }
            }

            public static class EventsPlugin
            {
                public static readonly List<uint> Distributed = new();
                public static void PushEventData(string key, string value) { }
                public static void SignalEvent(string name, uint player) => Distributed.Add(player);
            }

            public static class Log
            {
                public static readonly List<string> Errors = new();
                public static void Write(LogGroup group, string details, bool printToConsole = false) => Errors.Add(details);
            }

            public static class CombatPoint
            {
                public static uint Self;
                private static uint OBJECT_SELF => Self;
                private static bool GetIsDead(uint creature) => false;
                private static int GetCurrentHitPoints(uint creature) => 10;
                private static int GetLocalInt(uint obj, string name) => 0;
                private static void SetLocalInt(uint obj, string name, int value) { }
                private static void SetLocalString(uint obj, string name, string value) { }
                private static string ObjectToString(uint obj) => obj.ToString();
                private static string GetTag(uint obj) => "npc_tag";

                public static void Kill(uint npc)
                {
                    Self = npc;
                    OnCreatureDeath();
                }

                {{Field(path, "_creatureCombatPointTracker")}}
                {{Field(path, "_playerToCreatureTracker")}}
                {{Method(path, "IsCombatPointPlayer")}}
                {{Method(path, "OnCreatureDeath")}}
                {{Method(path, "AddCombatPoint")}}
                {{Method(path, "UpdateLastCreatureLevel")}}
                {{Method(path, "GetTaggedCreatureCount")}}
                {{Method(path, "AddPlayerToNPCReferenceToCache")}}
                {{Method(path, "RemovePlayerToNPCReferenceFromCache")}}
            }
            """);
    }

    [SetUp]
    public void Reset()
    {
        _harness.Reset();
        ((IDictionary)_harness.GetField("DB", "Records")).Clear();
        ((IList)_harness.GetField("Skill", "Awards")).Clear();
        ((IList)_harness.GetField("EventsPlugin", "Distributed")).Clear();
        ((IList)_harness.GetField("Log", "Errors")).Clear();
        _harness.SetField("Skill", "ThrowFor", Invalid);
        ((IDictionary)_harness.GetField("CombatPoint", "_creatureCombatPointTracker")).Clear();
        ((IDictionary)_harness.GetField("CombatPoint", "_playerToCreatureTracker")).Clear();

        _harness.AddPlayer(DM, isDM: true, area: Area);
        _harness.AddPlayer(FirstPlayer, area: Area);
        _harness.AddPlayer(SecondPlayer, area: Area);
        _harness.Place(Npc, Area);
    }

    [Test]
    public void DMPossessedCreature_EarnsNoCombatPoints()
    {
        _harness.Possess(DM, PossessedCreature, DMPossess, Area);

        AddCombatPoint(PossessedCreature);
        AddCombatPoint(FirstPlayer);

        TaggedCount(PossessedCreature).Should().Be(-1, "a creature a DM possesses has no player record to award XP to");
        TaggedCount(FirstPlayer).Should().Be(1);
    }

    [Test]
    public void KillWithDMPossessedAttacker_PaysEveryPlayerWithoutError()
    {
        _harness.Possess(DM, PossessedCreature, DMPossessFullPower, Area);
        AddRecord(FirstPlayer);
        AddRecord(SecondPlayer);

        AddCombatPoint(PossessedCreature);
        AddCombatPoint(FirstPlayer);
        AddCombatPoint(SecondPlayer);
        Kill();

        AwardedPlayers().Should().BeEquivalentTo(new[] { FirstPlayer, SecondPlayer });
        Distributed().Should().BeEquivalentTo(new[] { FirstPlayer, SecondPlayer });
        Errors().Should().BeEmpty();
        TrackedCreatureCount().Should().Be(0);
    }

    [Test]
    public void PlayerWithoutRecord_IsLoggedAndTheRestOfThePartyIsPaid()
    {
        // The recordless player is tracked first, so the old flow threw before paying anyone after them.
        AddRecord(SecondPlayer);
        AddCombatPoint(FirstPlayer);
        AddCombatPoint(SecondPlayer);

        Kill();

        AwardedPlayers().Should().BeEquivalentTo(new[] { SecondPlayer });
        Errors().Should().ContainSingle().Which.Should().Contain(FirstPlayer.ToString()).And.Contain("no player record");
        TrackedCreatureCount().Should().Be(0);
        TaggedCount(FirstPlayer).Should().Be(0);
        TaggedCount(SecondPlayer).Should().Be(0);
    }

    [Test]
    public void FailedAward_StillClearsTheKillsTrackers()
    {
        AddRecord(FirstPlayer);
        AddCombatPoint(FirstPlayer);
        _harness.SetField("Skill", "ThrowFor", FirstPlayer);

        var kill = () => Kill();

        kill.Should().Throw<TargetInvocationException>().WithInnerException<InvalidOperationException>();
        TrackedCreatureCount().Should().Be(0);
        TaggedCount(FirstPlayer).Should().Be(0);
    }

    private void AddRecord(uint player)
    {
        var record = Activator.CreateInstance(HarnessType("Player"))!;
        var skills = (IDictionary)record.GetType().GetField("Skills")!.GetValue(record)!;
        foreach (var skill in new[] { "OneHanded", "Armor" })
        {
            var playerSkill = Activator.CreateInstance(HarnessType("PlayerSkill"))!;
            playerSkill.GetType().GetField("Rank")!.SetValue(playerSkill, 5);
            skills[Enum.Parse(HarnessType("SkillType"), skill)] = playerSkill;
        }

        ((IDictionary)_harness.GetField("DB", "Records"))[player.ToString()] = record;
    }

    private void AddCombatPoint(uint player) =>
        _harness.Invoke("CombatPoint", "AddCombatPoint", player, Npc, Enum.Parse(HarnessType("SkillType"), "OneHanded"), 1);

    private void Kill() => _harness.Invoke("CombatPoint", "Kill", Npc);

    private int TaggedCount(uint player) => _harness.Invoke<int>("CombatPoint", "GetTaggedCreatureCount", player);

    private int TrackedCreatureCount() =>
        ((IDictionary)_harness.GetField("CombatPoint", "_creatureCombatPointTracker")).Count;

    private IEnumerable<uint> AwardedPlayers() =>
        ((IEnumerable)_harness.GetField("Skill", "Awards")).Cast<object>()
        .Select(award => (uint)award.GetType().GetField("Item1")!.GetValue(award)!)
        .Distinct();

    private IEnumerable<uint> Distributed() => ((IEnumerable<uint>)_harness.GetField("EventsPlugin", "Distributed")).ToList();

    private IEnumerable<string> Errors() => (IEnumerable<string>)_harness.GetField("Log", "Errors");

    private Type HarnessType(string name) => _harness.TypeOf(name);
}
