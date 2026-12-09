using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The item requirement part with its perk and skill reads (the four seams that read the database and the static catalogs for a
/// player) answered by the test: the levels and ranks a test sets, and each perk and skill named by its enum member.
/// </summary>
public sealed class TestItemRequirementService : ItemRequirementService
{
    public TestItemRequirementService()
        : base(FacadeForwarder.For<IPerkService>(), FacadeForwarder.For<ISkillService>())
    {
    }

    public Dictionary<PerkType, int> PerkLevels { get; } = new();

    public Dictionary<SkillType, int> SkillRanks { get; } = new();

    protected override int GetPerkLevel(uint creature, PerkType perkType) => PerkLevels.GetValueOrDefault(perkType);

    protected override string GetPerkName(PerkType perkType) => perkType.ToString();

    protected override int GetCreatureSkillRank(uint creature, SkillType skillType) => SkillRanks.GetValueOrDefault(skillType);

    protected override string GetSkillName(SkillType skillType) => skillType.ToString();
}
