#nullable enable
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The Mimicry instance with the calls into services that are not converted yet answered by the test. This is the stay-part: the technique
/// catalog and the trait reads.
/// <para>
/// <see cref="Techniques"/>, <see cref="Witness"/> and <see cref="Loadout"/> are the part accessors of the split (MI-1, MI-2, MI-3): a test
/// calls a member on the accessor of the part that owns it. The loadout and witness parts have moved: each is its own double, built over this one.
/// </para>
/// </summary>
public sealed class TestMimicry : MimicryService
{
    public TestMimicry(IDBService db, IQuickCastService quickCast, IDMPresenceService presence, IPlayerFeedbackService feedback, IGuiService gui)
        : base(db, quickCast, FacadeForwarder.For<IAbilityCatalog>(), FacadeForwarder.LazyFor<IStatService>())
    {
        Witness = new TestMimicryWitnessService(this, db, presence, feedback);
        Loadout = new TestMimicryLoadoutService(this, db, quickCast, gui);
    }

    /// <summary>MI-1, the stay-part: the technique catalog, descriptions, icons and the trait resistance read.</summary>
    public TestMimicry Techniques => this;

    /// <summary>MI-2: witnessing, analysis, learning and the witness sweep.</summary>
    public TestMimicryWitnessService Witness { get; }

    /// <summary>MI-3: slots, equip and unequip, the saved loadouts and the login restore.</summary>
    public TestMimicryLoadoutService Loadout { get; }

    public Dictionary<FeatType, AbilityDetail> Abilities { get; } = new();
    public Dictionary<StatType, int> StatAdjustments { get; } = new();

    /// <summary>The perk levels the witness and loadout parts read.</summary>
    public Dictionary<PerkType, int> PerkLevels { get; } = new();

    protected override IReadOnlyDictionary<FeatType, AbilityDetail> GetAllAbilityDetails() => Abilities;

    protected override int GetStatAdjustment(uint creature, StatType stat) => StatAdjustments.GetValueOrDefault(stat);
}
