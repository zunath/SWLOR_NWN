using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Presents timed melee rolls as consecutive native attack bursts. Only the synchronous client serializer sees the
/// projected fields; damage, charges and round state stay intact. The playbacks and both per-object update hooks, which
/// run per object per frame, live in <see cref="ICombatSwingAnimationService"/>; the pure rules live in
/// <c>WeaponAttackAnimation</c>.
/// </summary>
public sealed unsafe class WeaponAttackAnimationSink : IWeaponAttackAnimationSink
{
    private readonly ICombatSwingAnimationService _swingAnimation;

    public WeaponAttackAnimationSink(ICombatSwingAnimationService swingAnimation)
    {
        _swingAnimation = swingAnimation;
    }

    public uint ComputeUpdate(void* message, void* player, void* obj, void* last, int playerObject, nint original)
        => _swingAnimation.ComputeUpdate(message, player, obj, last, playerObject, original);

    public void WriteUpdate(void* message, void* player, void* obj, void* last, uint updates, uint appearance, nint original)
        => _swingAnimation.WriteUpdate(message, player, obj, last, updates, appearance, original);
}
