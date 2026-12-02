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
        /// <summary>Resolves the attack once the creature is in range with a clear line: the delay gate, then the combat round.</summary>
        int ResolveReadyAttack(CNWSCreature pCreature, CNWSObjectActionNode pNode, uint oidAttackTarget,
            bool bTargetActive, SkillType attackSkillType, bool usesRangedWeapon);
    }
}
