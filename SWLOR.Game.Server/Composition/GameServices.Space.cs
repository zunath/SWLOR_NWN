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

        /// <summary>The login handler that takes a pilot out of space and the entry into space mode: ground effects removed, the stand-in seated, the ship's appearance, module feats and hot bar, a part of space.</summary>
        public static ISpaceEntryService SpaceEntry => FacadeAccessor.Resolve<ISpaceEntryService>();

        /// <summary>A pilot leaving space: sent back inside the ship, space mode left and the ship left in space as a creature, a part of space.</summary>
        public static ISpaceExitService SpaceExit => FacadeAccessor.Resolve<ISpaceExitService>();

        /// <summary>The pilot's seated stand-in in the ship's interior and the character's own appearance put back on leaving space mode, a part of space.</summary>
        public static ISpacePilotAppearanceService SpacePilotAppearance => FacadeAccessor.Resolve<ISpacePilotAppearanceService>();

        /// <summary>The ship target a creature has selected: set, read and cleared, picked by clicking a ship or a space object, a part of space.</summary>
        public static ISpaceTargetService SpaceTarget => FacadeAccessor.Resolve<ISpaceTargetService>();

        /// <summary>The recast timers and slot artwork of a pilot's fitted ship modules on the hot bar, a part of space.</summary>
        public static ISpaceModuleRecastService SpaceModuleRecast => FacadeAccessor.Resolve<ISpaceModuleRecastService>();

        /// <summary>What examining a ship or a ship module item shows: the module's description and the perks it requires, a part of space.</summary>
        public static ISpaceExamineService SpaceExamine => FacadeAccessor.Resolve<ISpaceExamineService>();
    }
}
