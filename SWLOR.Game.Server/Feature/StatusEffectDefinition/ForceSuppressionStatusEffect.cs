using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    public sealed class ForceSuppressionStatusEffect : StatusEffectBase
    {
        public override string Name => "Force Suppression";
        public override EffectIconType Icon => EffectIconType.ForceSuppressionStatusEffect;
        public override StatusEffectCategory Categories => StatusEffectCategory.Debuff;
        public override StatusEffectCleanseType CleanseTypes => StatusEffectCleanseType.Purify | StatusEffectCleanseType.SoothePet;
        public override ResistanceType ResistanceType => ResistanceType.Disruption;

        public ForceSuppressionStatusEffect()
        {
            StatGroup.Stats[StatType.AttackPercentAdjustment] = -10;
            // Force Attack % is separate from Attack %, so this is the full 25% Force Attack reduction.
            StatGroup.Stats[StatType.ForceAttackPercentAdjustment] = -25;
        }
    }
}
