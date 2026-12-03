using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Replaces the engine's attack action: the creature's auto-attack decision, movement, reach and attack cycle.
/// <see cref="Native.OnAIActionAttackObject"/> installs the hook and keeps the constants and the engine geometry the parts read;
/// the action itself is <see cref="ICombatAttackActionService"/>. The engine function is never called.
/// </summary>
public sealed unsafe class OnAIActionAttackObjectSink : IOnAIActionAttackObjectSink
{
    private readonly ICombatAttackActionService _action;

    public OnAIActionAttackObjectSink(ICombatAttackActionService action)
    {
        _action = action;
    }

    public int AttackObject(void* creature, void* node)
        => _action.AttackObject(creature, node);
}
