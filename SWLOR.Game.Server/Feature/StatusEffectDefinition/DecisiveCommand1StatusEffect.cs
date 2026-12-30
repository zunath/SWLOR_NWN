using System.Collections.Generic;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    public sealed class DecisiveCommand1StatusEffect : SocialScalingStatusEffectBase
    {
        public override string Name => "Decisive Command";
        public override EffectIconType Icon => EffectIconType.DecisiveCommand1StatusEffect;
        public override bool PersistsOnLogout => false;
        public override float Frequency => 3f;
        public override StatusEffectSourceType SourceType => StatusEffectSourceType.Command;

        protected override void Apply(uint creature, int durationTicks)
        {
            StatGroup.Stats[StatType.DamageDealtPercentAdjustment] = ScaleBySourceSocial(12, 15);
            StatGroup.Stats[StatType.PhysicalAndForceAbilityHitChancePercentAdjustment] = ScaleBySourceSocial(6, 8);
            StatGroup.Stats[StatType.SpaceAccuracyPercentAdjustment] = ScaleBySourceSocial(6, 8);
            StatGroup.Stats[StatType.CriticalRatePercentAdjustment] = ScaleBySourceSocial(6, 8);
        }

        protected override void Tick(uint creature)
        {
            // Fleet Action (space) gives the same status to party ships: a ship regains capacitor, which pays for
            // Piloting abilities, and the crew members aboard regain nothing (space spends no STM).
            if (Space.IsShipInSpace(creature) && Space.GetShipStatus(creature) is { } shipStatus)
            {
                SpaceAbilityCapacitor.Restore(creature, shipStatus, 1);
                return;
            }

            if (Space.IsAtCrewStation(creature))
                return;

            Stat.RestoreStamina(creature, 1);
        }
    }
}
