using SWLOR.Game.Server.Feature.AbilityDefinition.HeavyVibroblade;

namespace SWLOR.Game.Server.Composition
{
    public static partial class GameServices
    {
        /// <summary>The hit point cost of the Heavy Vibroblade abilities. Temporary: the unconverted Heavy Vibroblade ability base reaches the content singleton here until it is converted.</summary>
        public static HeavyVibrobladeHitPointCost HeavyVibrobladeHitPointCost => FacadeAccessor.Resolve<HeavyVibrobladeHitPointCost>();
    }
}
