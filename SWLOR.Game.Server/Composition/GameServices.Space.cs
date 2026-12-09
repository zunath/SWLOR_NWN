using SWLOR.Game.Server.Domain.Space;

namespace SWLOR.Game.Server.Composition
{
    public static partial class GameServices
    {
        /// <summary>The ship lists shown in ship management (the static class <c>PlayerShipAccess</c> until it was converted).</summary>
        public static IPlayerShipAccessService PlayerShipAccess => FacadeAccessor.Resolve<IPlayerShipAccessService>();

        /// <summary>Ships, ship modules, space objects, docking and the ship combat tick (the static class <c>Space</c> until it was converted).</summary>
        public static ISpaceService Space => FacadeAccessor.Resolve<ISpaceService>();

        /// <summary>The combat stats of a ship the weapon modules roll with: chance to hit, attack, defense and the attack stat, a part of space.</summary>
        public static ISpaceCombatStatService SpaceCombatStat => FacadeAccessor.Resolve<ISpaceCombatStatService>();

        /// <summary>The landing points by planet: the dock waypoints and the player starports' docks, a part of space.</summary>
        public static ISpaceLandingPointService SpaceLandingPoint => FacadeAccessor.Resolve<ISpaceLandingPointService>();

        /// <summary>The damage a ship takes from a weapon module, to the shields and hull or the hull alone, a part of space.</summary>
        public static ISpaceDamageService SpaceDamage => FacadeAccessor.Resolve<ISpaceDamageService>();

        /// <summary>The activation of a fitted ship module from its feat: the checks, the fire step, the recast and the capacitor, a part of space.</summary>
        public static ISpaceModuleActivationService SpaceModuleActivation => FacadeAccessor.Resolve<ISpaceModuleActivationService>();

        /// <summary>The NPC ships' combat AI that runs every second, a part of space.</summary>
        public static ISpaceNpcAIService SpaceNpcAI => FacadeAccessor.Resolve<ISpaceNpcAIService>();

        /// <summary>The launch from the ship computer, the pending launch until arrival, the ship clone left at logout and the emergency exit, a part of space.</summary>
        public static ISpaceLaunchService SpaceLaunch => FacadeAccessor.Resolve<ISpaceLaunchService>();

        /// <summary>A ship's destruction: the lost modules, the tow back to the dock and the pilot and crew killed, a part of space.</summary>
        public static ISpaceDeathService SpaceDeath => FacadeAccessor.Resolve<ISpaceDeathService>();
    }
}
