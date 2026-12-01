using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>The damage adjustment a Containment Net effect carries, read by the suppression logic without naming the effect class.</summary>
    public interface IContainmentNetStatusEffect : IStatusEffect
    {
        int DamageAdjustmentPercent { get; }
    }
}
