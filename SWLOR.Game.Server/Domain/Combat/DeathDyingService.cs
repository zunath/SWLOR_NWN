using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The moment a player starts dying: the handler and its one seam, moved out of <see cref="DeathService"/> unchanged so the death
    /// service stays at ten services once it takes the ghost restore. The call into the damage taken part sits behind a
    /// <c>protected virtual</c> method whose body is the original call.
    /// </summary>
    public class DeathDyingService : IDeathDyingService
    {
        private readonly ICombatDamageTakenService _damageTaken;

        public DeathDyingService(ICombatDamageTakenService damageTaken)
        {
            _damageTaken = damageTaken;
        }

        [NWNEventHandler(ScriptName.OnModuleDying)]
        public void OnPlayerDying()
        {
            var player = GetLastPlayerDying();
            if (TryPreventFatalDamageAndGrantTemporaryHP(player, 0, restoreToOneHP: true))
                return;

            ApplyEffectToObject(DurationType.Instant, EffectDeath(), player);
        }

        protected virtual bool TryPreventFatalDamageAndGrantTemporaryHP(uint defender, int damage, bool restoreToOneHP) =>
            _damageTaken.TryPreventFatalDamageAndGrantTemporaryHP(defender, damage, restoreToOneHP);
    }
}
