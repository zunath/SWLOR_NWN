using NWN.Native.API;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The combat round of the attack action: runs the pending combat round action (an attack, an equip or unequip, a pause) or
    /// builds the next one, and changes the target when the current one is no longer active. Moved from
    /// <c>NativeSinks/OnAIActionAttackObjectSink</c>. The attack action sink reaches it.
    /// </summary>
    public interface ICombatAttackRoundService
    {
        /// <summary>Processes the pending action of an unpaused round, or recomputes the round, and retargets when the target is gone.</summary>
        int ProcessUnpausedCombatRound(CNWSCreature pCreature, CNWSObjectActionNode pNode, uint oidAttackTarget,
            bool bTargetActive, in AttackSwing swing);
    }
}
