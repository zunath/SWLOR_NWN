using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.StatusEffectDefinition
{
    /// <summary>
    /// Shield Wall's damage reduction. A Shield Wall channel (<see cref="ShieldWallChannelStatusEffect"/>)
    /// grants it to the channeler and party members inside its radius and takes it away when they leave
    /// the radius or the channel ends.
    /// </summary>
    public sealed class ShieldWallStatusEffect : StatusEffectBase, IRemoveWhenSourceExits
    {
        private readonly int _damageReductionPercent;

        public override string Name => "Shield Wall";
        public override EffectIconType Icon => EffectIconType.ShieldWallStatusEffect;
        public override bool PersistsOnLogout => false;

        /// <summary>
        /// False when a channel covers a creature it already announced, so stepping back into the
        /// radius does not repeat the application notice.
        /// </summary>
        public bool AnnouncesApplication { get; init; } = true;
        public override bool SendsApplicationMessage => AnnouncesApplication;

        public int DamageReductionPercent => _damageReductionPercent;

        public ShieldWallStatusEffect() : this(20)
        {
        }

        public ShieldWallStatusEffect(int damageReductionPercent)
        {
            _damageReductionPercent = damageReductionPercent;
            StatGroup.Stats[StatType.DamageTakenPercentAdjustment] = -_damageReductionPercent;
        }

        public override IStatusEffect Clone()
        {
            return new ShieldWallStatusEffect(_damageReductionPercent);
        }
    }
}
