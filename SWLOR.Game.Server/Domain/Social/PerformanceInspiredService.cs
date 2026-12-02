using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Social;

namespace SWLOR.Game.Server.Domain.Social
{
    /// <summary>
    /// Puts an Inspired status effect on a creature: the logic that used to be static in
    /// <c>SWLOR.Game.Server.Domain.Social.PerformanceInspiredApplier</c>, moved here unchanged. The effect is rebuilt only when
    /// its composition changed; otherwise only its remaining time is refreshed, which is all a tick usually needs.
    /// </summary>
    public class PerformanceInspiredService : IPerformanceInspiredService
    {
        private readonly IStatusEffectService _statusEffect;
        private readonly IStatusEffectApplicationService _statusEffectApplication;
        private readonly IStatusEffectDurationService _statusEffectDuration;

        public PerformanceInspiredService(IStatusEffectService statusEffect, IStatusEffectApplicationService statusEffectApplication, IStatusEffectDurationService statusEffectDuration)
        {
            _statusEffect = statusEffect;
            _statusEffectApplication = statusEffectApplication;
            _statusEffectDuration = statusEffectDuration;
        }

        public bool Apply(uint creature, InspiredEffectData data, double remainingSeconds, bool bankedAgain)
        {
            var seconds = (float)Math.Max(1.0, remainingSeconds);
            var existing = GetInspiredEffect(creature);
            if (existing != null && existing.Data.Equals(data))
            {
                RefreshDuration(creature, seconds);
                if (bankedAgain)
                    existing.ResetRequiem();

                return false;
            }

            var effect = _statusEffectApplication.CreateInspired(data);
            if (existing != null)
                effect.CarryStateFrom(existing, bankedAgain);

            return ApplyEffect(creature, effect, seconds);
        }

        public bool IsInspired(uint creature)
        {
            return GetInspiredEffect(creature) != null;
        }

        public double GetRemainingSeconds(uint creature, DateTime nowUtc)
        {
            var existing = GetInspiredEffect(creature);
            return existing == null ? 0.0 : existing.GetRemainingDurationSeconds(nowUtc);
        }

        public void SetRemaining(uint creature, double remainingSeconds, bool bankedAgain = false)
        {
            RefreshDuration(creature, (float)Math.Max(1.0, remainingSeconds));
            if (bankedAgain)
                GetInspiredEffect(creature)?.ResetRequiem();
        }

        protected virtual IInspiredStatusEffect GetInspiredEffect(uint creature) =>
            _statusEffect.FindStatusEffect(creature, _statusEffect.GetStatusEffectType(StatusEffectKey.Inspired)) as IInspiredStatusEffect;

        protected virtual void RefreshDuration(uint creature, float seconds) =>
            _statusEffectDuration.RefreshStatusEffectDuration(creature, _statusEffect.GetStatusEffectType(StatusEffectKey.Inspired), creature, seconds);

        protected virtual bool ApplyEffect(uint creature, IInspiredStatusEffect effect, float seconds) =>
            _statusEffectApplication.ApplyStatusEffect(creature, creature, effect, seconds);
    }
}
