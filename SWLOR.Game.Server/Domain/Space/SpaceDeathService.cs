using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.World;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using Random = SWLOR.Game.Server.Domain.Foundation.Random;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// A ship's destruction (a part of <c>Space</c>): the pilot's pending launch is forgotten; a pilot in space explodes, may drop
    /// each fitted module and loses them all, the ship is left at 1 hull and towed back to its last dock, the pilot leaves space
    /// mode (appearance, movement, enmity, module feats, hot bar, module recasts) and everyone aboard the ship's interior dies. The
    /// pilot registries and the module catalog come from the stay part (<c>ISpaceService</c>); the current target from the target part,
    /// the module recasts from the recast part, the pilot's appearance from the appearance part and the pending launches from the
    /// launch part.
    /// </summary>
    public class SpaceDeathService : ISpaceDeathService
    {
        private readonly ICreatureStatService _creatureStat;
        private readonly IDBService _db;
        private readonly IEnmityChangeService _enmityChange;
        private readonly ISpaceLaunchService _launch;
        private readonly ISpacePilotAppearanceService _appearance;
        private readonly IPropertyService _property;
        private readonly ISpaceService _space;
        private readonly ISpaceTargetService _target;
        private readonly ISpaceModuleRecastService _recast;

        public SpaceDeathService(
            ICreatureStatService creatureStat,
            IDBService db,
            IEnmityChangeService enmityChange,
            IPropertyService property,
            ISpaceService space,
            ISpaceLaunchService launch,
            ISpacePilotAppearanceService appearance,
            ISpaceTargetService target,
            ISpaceModuleRecastService recast)
        {
            _creatureStat = creatureStat;
            _db = db;
            _enmityChange = enmityChange;
            _property = property;
            _space = space;
            _launch = launch;
            _appearance = appearance;
            _target = target;
            _recast = recast;
        }

        /// <summary>
        /// Applies death to a creature.
        /// If this is a PC:
        ///     - The ship modules will either drop or be destroyed.
        ///     - The ship will require repairs
        ///     - The pilot will be killed (inflicting default death system penalties)
        ///     - Everyone inside the ship instance will be killed (inflicting default death system penalties)
        ///     - The ship will relocate back to the last dock it was at
        /// If this is an NPC, they will be killed and explode in spectacular fashion.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleDeath)]
        public void ApplyDeath()
        {
            ApplyDeath(GetLastPlayerDied());
        }

        /// <summary>Applies the existing ship destruction and pilot cleanup to the specified creature.</summary>
        public void ApplyDeath(uint creature)
        {
            _launch.ForgetPendingLaunch(creature);
            if (!_space.IsPlayerInSpaceMode(creature))
                return;

            ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Fnf_Fireball), creature);

            // When a player dies, they have a chance to drop every module installed on their ship.
            if (GetIsPC(creature))
            {
                const int ChanceToDropModule = 65;
                var deathLocation = GetLocation(creature);
                var playerId = GetObjectUUID(creature);
                var dbPlayer = _db.Get<Player>(playerId);
                var dbPlayerShip = _db.Get<PlayerShip>(dbPlayer.ActiveShipId);
                var dbProperty = _db.Get<WorldProperty>(dbPlayerShip.PropertyId);

                // Give a chance to drop each installed module.
                foreach (var (_, shipModule) in dbPlayerShip.Status.HighPowerModules)
                {
                    if (Random.D100(1) <= ChanceToDropModule)
                    {
                        var deserialized = ObjectPlugin.Deserialize(shipModule.SerializedItem);
                        CopyObject(deserialized, deathLocation);
                        DestroyObject(deserialized);
                    }

                    var moduleDetails = _space.GetShipModuleDetailByItemTag(shipModule.ItemTag);
                    moduleDetails.ModuleUnequippedAction?.Invoke(dbPlayerShip.Status, shipModule.ModuleBonus);

                }

                foreach (var (_, shipModule) in dbPlayerShip.Status.LowPowerModules)
                {
                    if (Random.D100(1) <= ChanceToDropModule)
                    {
                        var deserialized = ObjectPlugin.Deserialize(shipModule.SerializedItem);
                        CopyObject(deserialized, deathLocation);
                        DestroyObject(deserialized);
                    }

                    var moduleDetails = _space.GetShipModuleDetailByItemTag(shipModule.ItemTag);
                    moduleDetails.ModuleUnequippedAction?.Invoke(dbPlayerShip.Status, shipModule.ModuleBonus);
                }

                // Player always loses all modules regardless if they actually dropped.
                dbPlayerShip.Status.HighPowerModules.Clear();
                dbPlayerShip.Status.LowPowerModules.Clear();
                dbPlayerShip.PlayerHotBars.Clear();
                dbPlayerShip.Status.Hull = 1;
                dbPlayerShip.Status.Shield = 0;

                // Exit space mode
                _target.ClearCurrentTarget(creature);
                _appearance.RestoreCharacterAppearance(creature, dbPlayer);
                _creatureStat.ApplyCreatureMovementRate(creature);
                _enmityChange.RemoveCreatureEnmity(creature);

                // Remove all module feats from the player.
                foreach (var (feat, _) in _space.ShipModuleFeats)
                {
                    CreaturePlugin.RemoveFeat(creature, feat);
                }

                // Load the player's hot bar.
                if (string.IsNullOrWhiteSpace(dbPlayer.SerializedHotBar) ||
                    !CreaturePlugin.DeserializeQuickbar(creature, dbPlayer.SerializedHotBar))
                {
                    // Deserialization failed. Clear out the player's hot bar and start fresh.
                    for (var slot = 0; slot <= 35; slot++)
                    {
                        PlayerPlugin.SetQuickBarSlot(creature, slot, PlayerQuickBarSlot.Empty(QuickBarSlotType.Empty));
                    }

                    dbPlayer.SerializedHotBar = CreaturePlugin.SerializeQuickbar(creature);
                }

                _space.ShipClones.Remove(dbPlayer.ActiveShipId);
                PilotReturnLocation.Clear(creature);
                _recast.ClearShipModuleRecasts(creature, dbPlayer);
                dbPlayer.ActiveShipId = Guid.Empty.ToString();

                // Removing the current position of the ship will automatically send it back to the last dock it was at.
                if (dbProperty.Positions.ContainsKey(PropertyLocationType.CurrentPosition))
                {
                    dbProperty.Positions.Remove(PropertyLocationType.CurrentPosition);
                }

                // Update the changes
                _db.Set(dbProperty);
                _db.Set(dbPlayerShip);
                _db.Set(dbPlayer);

                // The pilot is no longer in space mode; stop tracking them and refresh space-dependent UI.
                _space.PlayersInSpace.Remove(creature);
                ExecuteScript("space_exit", creature);

                // Murder everyone inside the ship's instance.
                if (_property.TryGetLoadedInstance(dbPlayerShip.PropertyId, out var instance))
                {
                    foreach (var player in instance.Players)
                    {
                        ApplyEffectToObject(DurationType.Instant, EffectVisualEffect(VisualEffect.Fnf_Fireball), player);
                        ApplyEffectToObject(DurationType.Instant, EffectDeath(), player);

                        FloatingTextStringOnCreature(ColorToken.Red("The ship has exploded!"), player, false);
                    }
                }

                _appearance.DestroyPilotClone(creature);
            }
        }
    }
}
