using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// What the resistance totals ask of Mimicry: the resistance a creature's equipped traits add. Combat owns the interface and the
    /// Mimicry technique catalog implements it (<c>IMimicryService : IMimicryResistanceQuery</c>), so <c>ResistanceService</c> does not
    /// name an Abilities type.
    /// </summary>
    public interface IMimicryResistanceQuery
    {
        /// <summary>
        /// Sums the resistance adjustments contributed by a creature's equipped Mimicry traits.
        /// </summary>
        int GetResistanceBonus(uint creature, ResistanceType resistance);
    }
}
