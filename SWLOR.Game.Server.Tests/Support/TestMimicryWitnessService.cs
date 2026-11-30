#nullable enable
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The witness part with its calls into other services answered by the test: the perk level (from the table the <see cref="TestMimicry"/> it
/// reads the technique table from holds), the NPC level, the combat points and skill XP calls of the analysis and learn code, and the sweep schedule.
/// </summary>
public sealed class TestMimicryWitnessService : MimicryWitnessService
{
    private readonly TestMimicry _mimicry;

    public TestMimicryWitnessService(TestMimicry mimicry, IDBService db, IDMPresenceService presence, IPlayerFeedbackService feedback)
        : base(db, presence, feedback, FacadeForwarder.For<IPerkService>(), FacadeForwarder.For<IStatService>(), FacadeForwarder.For<ISkillXPService>(),
            FacadeForwarder.For<ICombatPointService>(), mimicry)
    {
        _mimicry = mimicry;
    }

    public int NpcLevel { get; set; } = 30;
    public bool CombatPoints { get; set; } = true;
    public List<(uint Player, SkillType Skill, int Xp, bool IgnoreBonuses, uint Source)> XpGrants { get; } = new();
    public List<(Action Task, TimeSpan Interval)> Scheduled { get; } = new();

    protected override int GetPerkLevel(uint creature, PerkType perkType) => _mimicry.PerkLevels.GetValueOrDefault(perkType);

    protected override int GetNpcLevel(uint npc) => NpcLevel;

    protected override int GiveSkillXP(uint player, SkillType skill, int xp, bool ignoreBonuses = false,
        bool applyHenchmanPenalty = true, uint xpMessageSource = 0x7F000000)
    {
        XpGrants.Add((player, skill, xp, ignoreBonuses, xpMessageSource));
        return xp;
    }

    protected override int GetDeltaXP(int delta) => delta * 100;

    protected override bool HasCombatPoints(uint player, uint creature) => CombatPoints;

    protected override void ScheduleRepeating(Action task, TimeSpan interval) => Scheduled.Add((task, interval));
}
