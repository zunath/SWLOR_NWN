using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The swing of the attack action: works out the skills, hand cycle and delays of a swing, and resolves it through the
    /// native attack, the dual-wield cycle or the paired ranged cycle. Moved from <c>NativeSinks/OnAIActionAttackObjectSink</c>.
    /// The attack action sink and the combat round part reach it.
    /// </summary>
    public interface ICombatAttackSwingService
    {
        /// <summary>The skills, hand cycle and delays one swing resolves with.</summary>
        AttackSwing CalculateAttackSwing(CNWSCreature pCreature, uint oidAttackTarget, SkillType attackSkillType,
            SkillType mainSkill, SkillType offSkill, bool isDualWieldCycle, bool isTwinPistolCycle);

        /// <summary>Resolves one swing: the attacks of the delay cycle, through the cycle the swing belongs to.</summary>
        void ResolveSwing(CNWSCreature pCreature, uint oidTarget, int nTimeAnimation, in AttackSwing swing);
    }
}
