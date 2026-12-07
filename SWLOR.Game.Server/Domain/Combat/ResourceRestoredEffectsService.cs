using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The riders restoring FP or Stamina grants: part 8 of the stat split (<c>Readmes/MaintainabilityRefactorStatSplit.md</c>),
    /// moved from <c>CombatResourcesService</c> unchanged except that the stat reader is an argument. The pools in
    /// <c>StatService</c> pass themselves to Character's <see cref="IResourceRestoredListener"/>, the relay
    /// <see cref="IStatRestoreListenersService"/>, which calls this service once <see cref="RegisterResourceRestoredListener"/>
    /// has registered it at boot; so it takes only the status effects and the relay, and no service above it.
    /// </summary>
    public class ResourceRestoredEffectsService : IResourceRestoredEffectsService
    {
        private readonly IStatusEffectApplicationService _statusEffect;
        private readonly IStatRestoreListenersService _restoreListeners;

        public ResourceRestoredEffectsService(IStatusEffectApplicationService statusEffect, IStatRestoreListenersService restoreListeners)
        {
            _statusEffect = statusEffect;
            _restoreListeners = restoreListeners;
        }

        /// <summary>
        /// Gives the stat restore relay this service as a listener of FP and Stamina restores. The relay's list holds service
        /// instances, so a hot reload reruns this handler and the new build's relay is filled before any restore.
        /// </summary>
        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void RegisterResourceRestoredListener()
        {
            _restoreListeners.RegisterResourceRestoredListener(this);
        }

        public void ApplyFPRestoredEffects(uint creature, IStatService statReader)
        {
            var forceAttack = statReader.GetStatAdjustment(creature, StatType.RestoredFPForceAttackPercentAdjustment);
            var duration = statReader.GetStatAdjustment(creature, StatType.RestoredFPForceAttackDurationSeconds);
            if (forceAttack == 0 || duration <= 0)
                return;

            _statusEffect.ApplyStatusEffect(
                creature,
                creature,
                _statusEffect.CreateForceLensForceAttack(forceAttack),
                duration);
        }

        public void ApplyStaminaRestoredEffects(uint creature, IStatService statReader)
        {
            var attack = statReader.GetStatAdjustment(creature, StatType.RestoredStaminaAttackPercentAdjustment);
            var duration = statReader.GetStatAdjustment(creature, StatType.RestoredStaminaAttackDurationSeconds);
            if (attack == 0 || duration <= 0)
                return;

            _statusEffect.ApplyStatusEffect(
                creature,
                creature,
                _statusEffect.CreateForceLensAttack(attack),
                duration);
        }
    }
}
