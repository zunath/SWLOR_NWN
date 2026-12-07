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
    }
}
