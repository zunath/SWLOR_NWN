using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The ready attack of the attack action: works out the skills and hand cycle of the swing, holds the swing back during the
    /// attack delay and starts and runs the combat round. Moved from <c>NativeSinks/OnAIActionAttackObjectSink</c>. The attack
    /// action part reaches it.
    /// </summary>
    public interface ICombatAttackReadyService
    {
        /// <summary>
        /// Resolves the attack after the attack action part has checked the target: the delay gate, then the combat round. For an
        /// active target the caller has already approached it, so the creature is in range with a clear line. When
        /// <paramref name="bTargetActive"/> is false (a dead or unseen target), no approach ran, and the combat round finishes any
        /// pending action, then picks a new combat target or ends the attack.
        /// </summary>
        int ResolveReadyAttack(CNWSCreature pCreature, CNWSObjectActionNode pNode, uint oidAttackTarget,
            bool bTargetActive, SkillType attackSkillType, bool usesRangedWeapon);
    }
}
