using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Observes every damage and heal effect the engine applies, so the combat recorder sees exact HP and temporary-HP
/// changes from all sources. <see cref="CombatRecorderEffectHooks"/> installs the hooks the first time a recording
/// starts; the sink only forwards to <see cref="ICombatRecordDamageEffectHooksService"/>, which holds the bodies.
/// </summary>
public sealed unsafe class CombatRecorderEffectHooksSink : ICombatRecorderEffectHooksSink
{
    private readonly ICombatRecordDamageEffectHooksService _hooks;

    public CombatRecorderEffectHooksSink(ICombatRecordDamageEffectHooksService hooks)
    {
        _hooks = hooks;
    }

    public int ApplyDamage(void* effectListHandler, void* pObject, void* pEffect, int bLoadingGame, nint original)
        => _hooks.ApplyDamage(effectListHandler, pObject, pEffect, bLoadingGame, original);

    public int ApplyHeal(void* effectListHandler, void* pObject, void* pEffect, int bLoadingGame, nint original)
        => _hooks.ApplyHeal(effectListHandler, pObject, pEffect, bLoadingGame, original);
}
