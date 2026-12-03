using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>
/// Unit tests of the members of <see cref="CraftRankMilestonesService"/> that read a creature's skill rank: each reads the right
/// skill and turns the rank into the value the static rank tables give (which <c>CraftRankMilestonesTests</c> pins). The skill
/// service is scripted with the ranks of one creature.
/// </summary>
[TestFixture]
public class CraftRankMilestonesServiceTests
{
    private const uint Creature = 0x2000u;
    private const uint Other = 0x2001u;

    private readonly Dictionary<(uint Creature, SkillType Skill), int> _ranks = new();
    private readonly List<(uint Creature, SkillType Skill)> _reads = new();
    private CraftRankMilestonesService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _ranks.Clear();
        _reads.Clear();
        var skill = ScriptedProxy.Create<ISkillService>(out var script);
        script.On("GetCreatureSkillRank", args =>
        {
            var key = ((uint)args[0]!, (SkillType)args[1]!);
            _reads.Add(key);
            return _ranks.TryGetValue(key, out var rank) ? rank : 0;
        });
        _service = new CraftRankMilestonesService(skill);
    }

    private void Rank(SkillType skill, int rank) => _ranks[(Creature, skill)] = rank;

    [TestCase(0)]
    [TestCase(9)]
    [TestCase(10)]
    [TestCase(25)]
    [TestCase(45)]
    [TestCase(50)]
    public void The_gathering_members_turn_the_creatures_gathering_rank_into_the_static_schedule(int rank)
    {
        Rank(SkillType.Gathering, rank);

        _service.GetHarvesterTier(Creature).Should().Be(CraftRankMilestonesService.TierForRank(rank));
        _service.GetRefiningTier(Creature).Should().Be(CraftRankMilestonesService.TierForRank(rank));
        _service.GetScavengingTier(Creature).Should().Be(CraftRankMilestonesService.TierForRank(rank));
        _service.GetRefineryManagementLevel(Creature).Should().Be(CraftRankMilestonesService.RefineryManagementLevelForRank(rank));
        _service.GetHardLookLevel(Creature).Should().Be(CraftRankMilestonesService.HardLookLevelForRank(rank));
        _service.GetSearches(Creature).Should().Be(CraftRankMilestonesService.SearchesForRank(rank));
        _service.GetPromisingSpots(Creature).Should().Be(CraftRankMilestonesService.PromisingSpotsForRank(rank));
        _service.GetPromisingChance(Creature).Should().Be(CraftRankMilestonesService.PromisingChanceForRank(rank));
        _reads.Should().OnlyContain(read => read.Skill == SkillType.Gathering && read.Creature == Creature, "these read Gathering only");
    }

    [TestCase(0, 1)]
    [TestCase(9, 1)]
    [TestCase(10, 2)]
    [TestCase(49, 5)]
    [TestCase(50, 5)]
    public void The_droid_assembly_tier_reads_the_engineering_rank(int rank, int tier)
    {
        Rank(SkillType.Engineering, rank);
        Rank(SkillType.Gathering, 50);
        Rank(SkillType.Fabrication, 50);

        _service.GetDroidAssemblyTier(Creature).Should().Be(tier);
        _reads.Should().Equal((Creature, SkillType.Engineering));
    }

    [TestCase(0, 0, 1, 0)]
    [TestCase(9, 0, 1, 0)]
    [TestCase(10, 1, 1, 0)]
    [TestCase(24, 2, 1, 0)]
    [TestCase(25, 2, 2, 1)]
    [TestCase(49, 4, 2, 1)]
    [TestCase(50, 5, 3, 2)]
    public void The_research_members_read_the_fabrication_rank(int rank, int researchTier, int concurrentJobs, int licensedRuns)
    {
        Rank(SkillType.Fabrication, rank);
        Rank(SkillType.Gathering, 50);
        Rank(SkillType.Engineering, 50);

        _service.GetResearchTier(Creature).Should().Be(researchTier);
        _service.GetMaxConcurrentResearchJobs(Creature).Should().Be(concurrentJobs);
        _service.GetBlueprintLicensedRunBonus(Creature).Should().Be(licensedRuns);
        _reads.Should().OnlyContain(read => read.Skill == SkillType.Fabrication, "these read Fabrication only");
    }

    [Test]
    public void Each_creature_gets_its_own_ranks()
    {
        Rank(SkillType.Gathering, 40);
        _ranks[(Other, SkillType.Gathering)] = 0;

        _service.GetHarvesterTier(Creature).Should().Be(5);
        _service.GetHarvesterTier(Other).Should().Be(1);
    }

    [Test]
    public void The_static_members_need_no_skill_service()
    {
        CraftRankMilestonesService.TierForRank(20).Should().Be(3);
        CraftRankMilestonesService.RequiredFabricationRankForResearchTier(2).Should().Be(20);
        CraftRankMilestonesService.SearchSchedule().Should().NotBeEmpty();
        _reads.Should().BeEmpty();
    }
}
