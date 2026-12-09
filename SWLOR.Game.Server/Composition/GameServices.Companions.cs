using SWLOR.Game.Server.Domain.Companions;

namespace SWLOR.Game.Server.Composition
{
    public static partial class GameServices
    {
        /// <summary>How many beasts a player may own (the static class <c>BeastStableCapacity</c> until it was converted).</summary>
        public static IBeastStableCapacityService BeastStableCapacity => FacadeAccessor.Resolve<IBeastStableCapacityService>();

        /// <summary>Beast defense and resistance purities and their bonuses (the static class <c>BeastResistanceCalculator</c> until it was converted).</summary>
        public static IBeastResistanceCalculatorService BeastResistanceCalculator => FacadeAccessor.Resolve<IBeastResistanceCalculatorService>();

        /// <summary>The droid instruction ranks, slots and active instructions (the static class <c>DroidInstructions</c> until it was converted).</summary>
        public static IDroidInstructionsService DroidInstructions => FacadeAccessor.Resolve<IDroidInstructionsService>();

        /// <summary>Beast companions: the catalog, taming and XP, with the spawn, event and incubation parts below (the static class <c>BeastMastery</c> until it was removed).</summary>
        public static IBeastMasteryService BeastMastery => FacadeAccessor.Resolve<IBeastMasteryService>();
        /// <summary>Calling a beast and the companion slot check, a part of beast mastery.</summary>
        public static IBeastSpawnService BeastSpawn => FacadeAccessor.Resolve<IBeastSpawnService>();
        /// <summary>The beast event handlers, the acquire check and the stables terminal, a part of beast mastery.</summary>
        public static IBeastEventService BeastEvent => FacadeAccessor.Resolve<IBeastEventService>();
        /// <summary>Incubators, mutations, eggs, DNA extraction and the incubator property cleanup, a part of beast mastery.</summary>
        public static IBeastIncubationService BeastIncubation => FacadeAccessor.Resolve<IBeastIncubationService>();

        /// <summary>The help text of the DM command /spawnegg (static on the DM spawn chat commands until it moved).</summary>
        public static IBeastEggHelpService BeastEggHelp => FacadeAccessor.Resolve<IBeastEggHelpService>();

        /// <summary>Player droids: the controller data, with the spawn, restore, inventory, event and despawn parts below (the static class <c>Droid</c> until it was converted).</summary>
        public static IDroidService Droid => FacadeAccessor.Resolve<IDroidService>();

        /// <summary>The droid event handlers, the droid assembly terminal and the appearance edit, a part of droids.</summary>
        public static IDroidEventService DroidEvent => FacadeAccessor.Resolve<IDroidEventService>();

        /// <summary>Despawning a droid when its owner leaves, enters space or removes it, and its death, a part of droids.</summary>
        public static IDroidDespawnService DroidDespawn => FacadeAccessor.Resolve<IDroidDespawnService>();

        /// <summary>Summoning a droid: its stats, skin properties, perks, AI profile and event scripts, a part of droids.</summary>
        public static IDroidSpawnService DroidSpawn => FacadeAccessor.Resolve<IDroidSpawnService>();

        /// <summary>Restoring a summoned droid's saved equipment, inventory and appearance, and the closing steps of a summon, a part of droids.</summary>
        public static IDroidRestoreService DroidRestore => FacadeAccessor.Resolve<IDroidRestoreService>();

        /// <summary>A droid's items: acquiring and losing them, the helmet model on equip and unequip and the saved item snapshot, a part of droids.</summary>
        public static IDroidInventoryService DroidInventory => FacadeAccessor.Resolve<IDroidInventoryService>();

        /// <summary>The droid equipment diagnostics log (the static class <c>DroidEquipmentDiagnostics</c> until it was removed).</summary>
        public static IDroidEquipmentDiagnosticsService DroidEquipmentDiagnostics => FacadeAccessor.Resolve<IDroidEquipmentDiagnosticsService>();

        /// <summary>The incubation field notes that document how to produce a mutated beast (the static class <c>IncubationFieldNote</c> until it was removed).</summary>
        public static IIncubationFieldNoteService IncubationFieldNote => FacadeAccessor.Resolve<IIncubationFieldNoteService>();

        /// <summary>The ProgFX coatings (stoneskin, barkskin, Shadow Shield) drawn on tint-map materials.</summary>
        public static IProgFxCoatService ProgFxCoat => FacadeAccessor.Resolve<IProgFxCoatService>();

        /// <summary>The redraw of a worn item for the client and the copy of a saved outfit or helmet onto it, for callers that cannot take it through a constructor.</summary>
        public static IItemAppearanceRefreshService ItemAppearanceRefresh => FacadeAccessor.Resolve<IItemAppearanceRefreshService>();

        /// <summary>The former static <c>EquippedItemAppearance</c>, folded into <see cref="IItemAppearanceRefreshService"/> (a temporary alias: content calls it statically; it goes when content takes the service by constructor). Its static <c>Set</c> is <c>ItemAppearanceRefreshService.Set</c>.</summary>
        public static IItemAppearanceRefreshService EquippedItemAppearance => FacadeAccessor.Resolve<IItemAppearanceRefreshService>();

        /// <summary>Rendering a worn helmet through the head and the creature's own head size (the static class <c>HelmetModelRenderer</c> until it was converted).</summary>
        public static IHelmetModelRendererService HelmetModelRenderer => FacadeAccessor.Resolve<IHelmetModelRendererService>();

        /// <summary>The neck models of a modular body (the static class <c>NeckModelRenderer</c> until it was converted).</summary>
        public static INeckModelRendererService NeckModelRenderer => FacadeAccessor.Resolve<INeckModelRendererService>();

        /// <summary>The shoulder models of a modular body (the static class <c>ShoulderModelRenderer</c> until it was converted).</summary>
        public static IShoulderModelRendererService ShoulderModelRenderer => FacadeAccessor.Resolve<IShoulderModelRendererService>();

        /// <summary>The armor part skins of a robe body (the static class <c>PartSkinModelRenderer</c> until it was converted).</summary>
        public static IPartSkinModelRendererService PartSkinModelRenderer => FacadeAccessor.Resolve<IPartSkinModelRendererService>();

        /// <summary>The neck models a modular body can show (the static class <c>NeckAppearance</c> until it was converted).</summary>
        public static INeckAppearanceService NeckAppearance => FacadeAccessor.Resolve<INeckAppearanceService>();

        /// <summary>The armor parts a modular body can show (the static class <c>ArmorPartAppearance</c> until it was converted).</summary>
        public static IArmorPartAppearanceService ArmorPartAppearance => FacadeAccessor.Resolve<IArmorPartAppearanceService>();

        /// <summary>The robe styles a modular body can show (the static class <c>RobeAppearance</c> until it was converted).</summary>
        public static IRobeAppearanceService RobeAppearance => FacadeAccessor.Resolve<IRobeAppearanceService>();

        /// <summary>The tint map materials of a model (the static class <c>TintMapMaterialRegistry</c> until it was converted).</summary>
        public static ITintMapMaterialRegistryService TintMapMaterialRegistry => FacadeAccessor.Resolve<ITintMapMaterialRegistryService>();

        /// <summary>Which tint map materials a creature or an item shows (the static class <c>TintMapModelResolver</c> until it was converted).</summary>
        public static ITintMapModelResolverService TintMapModelResolver => FacadeAccessor.Resolve<ITintMapModelResolverService>();

        /// <summary>The saved and effective colour of a material layer (the static class <c>TintMapColorResolver</c> until it was converted).</summary>
        public static ITintMapColorResolverService TintMapColorResolver => FacadeAccessor.Resolve<ITintMapColorResolverService>();

        /// <summary>The colours the tint map writes to the engine's material uniforms for a creature, its worn items and a dropped item.</summary>
        public static ITintMapApplyService TintMapApply => FacadeAccessor.Resolve<ITintMapApplyService>();

        /// <summary>The carry of an item's custom colours across a model change.</summary>
        public static ITintMapCarryService TintMapCarry => FacadeAccessor.Resolve<ITintMapCarryService>();

        /// <summary>The colours of a creature's own layers (skin, hair, tattoos) and the player record that keeps them.</summary>
        public static ITintMapCreatureColorService TintMapCreatureColor => FacadeAccessor.Resolve<ITintMapCreatureColorService>();

        /// <summary>Setting and resetting the colours of an item's materials.</summary>
        public static ITintMapItemColorService TintMapItemColor => FacadeAccessor.Resolve<ITintMapItemColorService>();

        /// <summary>The queued tint refreshes after a spawn, an area entry or an equipment change.</summary>
        public static ITintMapService TintMap => FacadeAccessor.Resolve<ITintMapService>();
    }
}
