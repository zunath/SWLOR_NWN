using SWLOR.Game.Server.Domain.Space;

namespace SWLOR.Game.Server.Composition
{
    public static partial class GameServices
    {
        /// <summary>The ship lists shown in ship management (the static class <c>PlayerShipAccess</c> until it was converted).</summary>
        public static IPlayerShipAccessService PlayerShipAccess => FacadeAccessor.Resolve<IPlayerShipAccessService>();

        /// <summary>Ships, ship modules, space objects, docking and the ship combat tick (the static class <c>Space</c> until it was converted).</summary>
        public static ISpaceService Space => FacadeAccessor.Resolve<ISpaceService>();
    }
}
