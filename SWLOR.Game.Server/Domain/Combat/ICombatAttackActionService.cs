namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The attack action: a creature's auto-attack decision, the check that its target can still be attacked, the approach into
    /// reach and, once in reach, the ready attack. Moved from <c>NativeSinks/OnAIActionAttackObjectSink</c>. The attack action sink
    /// forwards the engine's attack action to it.
    /// </summary>
    public unsafe interface ICombatAttackActionService
    {
        /// <summary>Runs one step of the creature's attack action node and returns the engine's action result.</summary>
        int AttackObject(void* creature, void* node);
    }
}
