using System;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Composition.GameServices;
using SWLOR.Game.Server.Composition;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    /// <summary>
    /// Guarded (Steel Shoulder): shares part of the guard's Guard with a party member in range. The Guarded links, the guard's
    /// Guarding status and the recent hits on a guarded ally live in <see cref="ICombatGuardTrackingService"/>.
    /// </summary>
    public sealed class GuardedStatusEffect : StatusEffectBase, IGuardedHitStatusEffect, IGuardedStatusEffect
    {
        private const string GuardShareGroup = "IronGuard:GuardedShare";
        private const float GuardShareRefreshSeconds = 1.5f;

        private readonly int _guardSharePercent;
        private readonly float _rangeMeters;

        public override string Name => "Guarded";
        public override EffectIconType Icon => EffectIconType.GuardedStatusEffect;
        public override StatusEffectCategory Categories => StatusEffectCategory.Buff;
        public override float Frequency => 1f;
        public override bool PersistsOnLogout => false;
        public override bool SendsApplicationMessage => false;

        public GuardedStatusEffect()
            : this(50, 5.0f)
        {
        }

        public GuardedStatusEffect(int guardSharePercent, float rangeMeters)
        {
            _guardSharePercent = guardSharePercent;
            _rangeMeters = rangeMeters;
        }

        public override string CanApply(uint creature)
        {
            if (!GetIsObjectValid(Source))
                return "Guarding source is invalid.";

            if (Source == creature)
                return "You cannot guard yourself with Steel Shoulder.";

            if (!Party.IsInParty(Source, creature))
                return "Target must be in your party.";

            var hasWard = StatusEffect.HasStatusEffect(creature, typeof(WardBondStatusEffect));
            var hasGuarded = StatusEffect.HasStatusEffect(creature, typeof(GuardedStatusEffect));
            if (!hasWard && !hasGuarded)
                return string.Empty;

            if (!hasWard && StatusEffect.HasStatusEffect(creature, typeof(GuardedStatusEffect), Source))
                return string.Empty;

            return "Only one ward or guard link can protect a target.";
        }

        protected override void Apply(uint creature, int durationTicks)
        {
            CombatGuardTracking.TrackGuardedTarget(Source, creature);
            RefreshGuardBenefit(creature);
            SendGuardingMessages(creature);
        }

        protected override void Remove(uint creature)
        {
            ClearGuardBenefit(creature);
            CombatGuardTracking.UntrackGuardedTarget(Source, creature);
        }

        protected override void Tick(uint creature)
        {
            if (!IsRelationshipValid(creature))
            {
                ClearGuardBenefit(creature);
                IsFlaggedForRemoval = true;
                return;
            }

            if (IsSourceInBenefitRange(creature))
            {
                RefreshGuardBenefit(creature);
            }
            else
            {
                ClearGuardBenefit(creature);
            }
        }

        protected override void OnDamageTaken(uint defender, uint attacker, int damage, CombatDamageType damageType)
        {
            if (!IsProtectionActive(defender) || damage <= 0)
                return;

            if (GetIsObjectValid(attacker) && GetIsReactionTypeHostile(attacker, Source))
            {
                EnmityChange.ModifyEnmity(Source, attacker, Math.Max(1, damage));
                CombatGuardTracking.NoteGuardedAllyHit(Source, attacker);
            }

            var damageBonus = Stat.GetStatAdjustment(Source, StatType.GuardedAllyHitNextSkillAbilityDamageBonus);
            var window = Stat.GetStatAdjustment(Source, StatType.GuardedAllyHitNextSkillAbilityWindowSeconds);
            GameServices.CombatAttackTiming.GrantNextSkillAbilityBonuses(Source, SkillType.Katar, damageBonus, 0, window);
            GameServices.CombatDamageTakenEffects.ApplyLowHPGuardEffectFromProtectedTarget(Source, defender, damage);
        }

        public void OnGuardedHitEffect(uint defender, uint attacker, int preventedDamage)
        {
            if (!IsProtectionActive(defender))
                return;

            GameServices.CombatGuardedHitEffects.TrackGuardedHit(Source);
        }

        private void RefreshGuardBenefit(uint creature)
        {
            var guard = GetShareableGuard(Source);
            var sharedGuard = Math.Max(0, guard * _guardSharePercent / 100);

            if (sharedGuard <= 0)
            {
                ClearGuardBenefit(creature);
                return;
            }

            TemporaryStatModifier.Replace(
                creature,
                StatType.Guard,
                sharedGuard,
                GuardShareRefreshSeconds,
                GuardShareGroup);
        }

        private static int GetShareableGuard(uint source)
        {
            return Math.Max(
                0,
                Stat.GetStatAdjustment(source, StatType.Guard) -
                TemporaryStatModifier.GetStatAdjustment(source, StatType.Guard, GuardShareGroup));
        }

        private static void ClearGuardBenefit(uint creature)
        {
            TemporaryStatModifier.Consume(creature, StatType.Guard, GuardShareGroup);
        }

        private bool IsProtectionActive(uint creature)
        {
            return IsRelationshipValid(creature) && IsSourceInBenefitRange(creature);
        }

        private bool IsRelationshipValid(uint creature)
        {
            return GetIsObjectValid(Source) &&
                   GetIsObjectValid(creature) &&
                   Source != creature &&
                   !GetIsDead(Source) &&
                   !GetIsDead(creature) &&
                   Party.IsInParty(Source, creature);
        }

        private bool IsSourceInBenefitRange(uint creature)
        {
            return GetArea(Source) == GetArea(creature) &&
                   GetDistanceBetween(Source, creature) <= _rangeMeters;
        }

        private static void SendGuardingMessages(uint guarded)
        {
            var source = CombatGuardTracking.GetGuardingSource(guarded);
            if (!GetIsObjectValid(source))
                return;

            if (GetIsPC(guarded))
            {
                var sourceName = PlayerName.GetColoredDisplayName(guarded, source);
                SendMessageToPC(guarded, ColorToken.Combat($"{sourceName} is guarding you."));
            }

            if (GetIsPC(source))
            {
                var guardedName = PlayerName.GetColoredDisplayName(source, guarded);
                SendMessageToPC(source, ColorToken.Combat($"You are guarding {guardedName}."));
            }
        }

        /// <summary>True while the guard holds at least one Guarded link; Guarding asks it each tick.</summary>
        public static bool HasGuardedTarget(uint source)
        {
            return CombatGuardTracking.HasGuardedTarget(source);
        }

        public static bool IsGuardedBySource(uint target, uint source)
        {
            return GetIsObjectValid(target) &&
                   GetIsObjectValid(source) &&
                   StatusEffect.HasStatusEffect(target, typeof(GuardedStatusEffect), source);
        }

        bool IGuardedStatusEffect.IsProtectionActive(uint creature) => IsProtectionActive(creature);

        void IGuardedStatusEffect.RefreshGuardBenefit(uint creature) => RefreshGuardBenefit(creature);

        void IGuardedStatusEffect.ClearGuardBenefit(uint creature) => ClearGuardBenefit(creature);
    }
}
