using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The Guarded status effect as the combat logic reads and refreshes the guard it shares. Only the Guarded effect implements
    /// it, so <c>GetStatusEffect&lt;IGuardedStatusEffect&gt;</c> finds the effect <c>GetStatusEffect&lt;GuardedStatusEffect&gt;</c> found.
    /// </summary>
    public interface IGuardedStatusEffect : IStatusEffect
    {
        /// <summary>True while the guard and the guarded creature are a valid party pair within the guard's range.</summary>
        bool IsProtectionActive(uint creature);

        /// <summary>Shares the guard's current Guard with the guarded creature.</summary>
        void RefreshGuardBenefit(uint creature);

        /// <summary>Takes back the Guard the guard shared with the creature.</summary>
        void ClearGuardBenefit(uint creature);
    }
}
