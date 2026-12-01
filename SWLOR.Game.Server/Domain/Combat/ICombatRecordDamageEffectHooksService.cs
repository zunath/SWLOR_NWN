namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The body of the native damage and heal effect hooks of the combat recorder: it observes every damage and heal effect
    /// the engine applies, so the recorder sees exact HP and temporary-HP changes from all sources. The hook sink
    /// (<c>CombatRecorderEffectHooksSink</c>) only forwards here, and each member calls <c>original</c>, the engine function the
    /// hook wraps, exactly where the engine's own work belongs.
    /// </summary>
    public unsafe interface ICombatRecordDamageEffectHooksService
    {
        /// <summary><c>CNWSEffectListHandler::OnApplyDamage</c>.</summary>
        int ApplyDamage(void* effectListHandler, void* pObject, void* pEffect, int bLoadingGame, nint original);

        /// <summary><c>CNWSEffectListHandler::OnApplyHeal</c>.</summary>
        int ApplyHeal(void* effectListHandler, void* pObject, void* pEffect, int bLoadingGame, nint original);
    }
}
