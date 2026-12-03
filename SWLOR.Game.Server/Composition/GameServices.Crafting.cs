using SWLOR.Game.Server.Domain.Crafting;

namespace SWLOR.Game.Server.Composition
{
    public static partial class GameServices
    {
        /// <summary>Which minigame a craft runs (the facade <c>SWLOR.Game.Server.Domain.Crafting.Minigame.CraftMinigameRouting</c> until it was removed).</summary>
        public static ICraftMinigameRoutingService CraftMinigameRouting => FacadeAccessor.Resolve<ICraftMinigameRoutingService>();

        /// <summary>The quick craft batches (the facade <c>SWLOR.Game.Server.Domain.Crafting.Minigame.CraftQuickCraft</c> until it was removed).</summary>
        public static ICraftQuickCraftService CraftQuickCraft => FacadeAccessor.Resolve<ICraftQuickCraftService>();

        /// <summary>The research experiment minigame (the facade <c>SWLOR.Game.Server.Domain.Crafting.Research.CraftResearchExperiment</c> until it was removed).</summary>
        public static ICraftResearchExperimentService CraftResearchExperiment => FacadeAccessor.Resolve<ICraftResearchExperimentService>();

        /// <summary>Starting, finishing and settling a craft (the facade <c>SWLOR.Game.Server.Domain.Crafting.Minigame.CraftSessions</c> until it was removed).</summary>
        public static ICraftSessionsService CraftSessions => FacadeAccessor.Resolve<ICraftSessionsService>();

        /// <summary>The Circuit styles a crafter owns and has active (the static class <c>CircuitStyles</c> until it was converted).</summary>
        public static ICircuitStylesService CircuitStyles => FacadeAccessor.Resolve<ICircuitStylesService>();

        /// <summary>What an enhancement item gives a crafted item and costs the craft (the static class <c>CraftEnhancementReader</c> until it was converted).</summary>
        public static ICraftEnhancementReaderService CraftEnhancementReader => FacadeAccessor.Resolve<ICraftEnhancementReaderService>();

        /// <summary>The base XP of a craft (the static class <c>CraftMinigameXp</c> until it was converted).</summary>
        public static ICraftMinigameXpService CraftMinigameXp => FacadeAccessor.Resolve<ICraftMinigameXpService>();

        /// <summary>The skill ranks that unlock gathering, research and droid assembly (the static class <c>CraftRankMilestones</c> until it was converted).</summary>
        public static ICraftRankMilestonesService CraftRankMilestones => FacadeAccessor.Resolve<ICraftRankMilestonesService>();

        /// <summary>The Plasma Forge styles a crafter owns and has active (the static class <c>ForgeStyles</c> until it was converted).</summary>
        public static IForgeStylesService ForgeStyles => FacadeAccessor.Resolve<IForgeStylesService>();

        /// <summary>The Gathering styles a gatherer owns and has active (the static class <c>GatheringStyles</c> until it was converted).</summary>
        public static IGatheringStylesService GatheringStyles => FacadeAccessor.Resolve<IGatheringStylesService>();

        /// <summary>Applying the selected crafting styles (the facade <c>SWLOR.Game.Server.Domain.Crafting.CraftStyleEffects</c> until it was removed).</summary>
        public static ICraftStyleEffectsService CraftStyleEffects => FacadeAccessor.Resolve<ICraftStyleEffectsService>();

        /// <summary>Recipes, blueprints, enhancements and the crafting devices (the facade <c>Service.Craft</c> until it was removed).</summary>
        public static ICraftService Craft => FacadeAccessor.Resolve<ICraftService>();

        /// <summary>The item properties an enhancement builds and how a crafted property merges.</summary>
        public static ICraftEnhancementPropertyService CraftEnhancementProperty => FacadeAccessor.Resolve<ICraftEnhancementPropertyService>();

        /// <summary>The crafting devices and the crafting handlers of the property and login scripts.</summary>
        public static ICraftDeviceService CraftDevice => FacadeAccessor.Resolve<ICraftDeviceService>();

        /// <summary>The harvest nodes engine world (the facade <c>Service.Prospecting</c> until it was removed).</summary>
        public static IProspectingService Prospecting => FacadeAccessor.Resolve<IProspectingService>();

        /// <summary>The Prospecting sessions (the facade <c>SWLOR.Game.Server.Domain.Crafting.ProspectingSessions</c> until it was removed).</summary>
        public static IProspectingSessionsService ProspectingSessions => FacadeAccessor.Resolve<IProspectingSessionsService>();

        /// <summary>The scavenge sites engine world (the facade <c>Service.Scavenge</c> until it was removed).</summary>
        public static IScavengeService Scavenge => FacadeAccessor.Resolve<IScavengeService>();

        /// <summary>The scavenge visits (the facade <c>SWLOR.Game.Server.Domain.Crafting.ScavengeSessions</c> until it was removed).</summary>
        public static IScavengeSessionsService ScavengeSessions => FacadeAccessor.Resolve<IScavengeSessionsService>();

        /// <summary>The register of the slicing attempts in progress (the facade <c>Service.Slicing</c> until it was removed).</summary>
        public static ISlicingService Slicing => FacadeAccessor.Resolve<ISlicingService>();

        /// <summary>Starting, playing and ending slicing attempts (the facade <c>SWLOR.Game.Server.Domain.Crafting.SlicingSession</c> until it was removed).</summary>
        public static ISlicingSessionService SlicingSession => FacadeAccessor.Resolve<ISlicingSessionService>();
    }
}
