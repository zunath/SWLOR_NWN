using System.Collections;
using FluentAssertions;
using NUnit.Framework;
using static SWLOR.Game.Server.Tests.Service.DMPossessionHarness;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Runs the production Skill.GetCreatureSkillRank against the engine model of DM possession. A creature a DM
/// possesses passes GetIsPC but has no player record, so it must rank like any other NPC instead of throwing.
/// Scavenge sites and assault gadgets reach this with any creature that passes GetIsPC.
/// </summary>
public class CreatureSkillRankTests
{
    private const uint DM = 1;
    private const uint PossessedCreature = 2;
    private const uint Player = 3;
    private const uint Npc = 50;

    private DMPossessionHarness _harness = null!;

    [OneTimeSetUp]
    public void CompileProductionRankLookup()
    {
        _harness = Compile($$"""
            public enum SkillType { Invalid, Gathering, Devices }
            public sealed class PlayerSkill { public int Rank; }
            public sealed class Player { public Dictionary<SkillType, PlayerSkill> Skills = new(); }
            public sealed class DroidDetails { public Dictionary<SkillType, int> Skills = new(); }

            public static class DB
            {
                public static readonly Dictionary<string, Player> Records = new();
                public static T Get<T>(string id) where T : class => Records.TryGetValue(id, out var record) ? (T)(object)record : null;
            }

            public static class Droid
            {
                public static bool IsDroid(uint creature) => false;
                public static uint GetControllerItem(uint creature) => OBJECT_INVALID;
                public static DroidDetails LoadDroidItemPropertyDetails(uint controller) => new();
            }

            public static class Skill
            {
                public static void AddRecord(uint player, int gatheringRank) =>
                    DB.Records[player.ToString()] = new Player
                    {
                        Skills = { [SkillType.Gathering] = new PlayerSkill { Rank = gatheringRank } },
                    };

                public static int GatheringRank(uint creature) => GetCreatureSkillRank(creature, SkillType.Gathering);

                {{Method("Service/Skill.cs", "GetCreatureSkillRank")}}
            }
            """);
    }

    [SetUp]
    public void Reset()
    {
        _harness.Reset();
        ((IDictionary)_harness.GetField("DB", "Records")).Clear();
        _harness.AddPlayer(DM, isDM: true);
        _harness.AddPlayer(Player);
        _harness.Invoke("Skill", "AddRecord", Player, 30);
    }

    [Test]
    public void DMPossessedCreature_RanksAsAnNPCWithoutReadingARecord()
    {
        _harness.Possess(DM, PossessedCreature, DMPossess);

        GatheringRank(PossessedCreature).Should().Be(0);
    }

    [Test]
    public void PlayerRank_ComesFromTheirRecord()
    {
        GatheringRank(Player).Should().Be(30);
        GatheringRank(Npc).Should().Be(0);
    }

    private int GatheringRank(uint creature) => _harness.Invoke<int>("Skill", "GatheringRank", creature);
}
