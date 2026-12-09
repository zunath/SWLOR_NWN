using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.World;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// A pilot leaving space (a part of <c>Space</c>): the pilot sent back inside the ship at login, space mode left (the ship
    /// left in space as a creature, the character's appearance, movement, enmity, module feats and hot bar put back, the stand-in
    /// destroyed) and the ship clone itself. The pilot registries, the space mode check and the ship catalog come from the stay part
    /// (<c>ISpaceService</c>); the current target from the target part, the module recasts from the recast part and the pilot's
    /// appearance from the appearance part.
    /// </summary>
    public class SpaceExitService : ISpaceExitService
    {
        private readonly IAbilityAuraService _abilityAura;
        private readonly ISpacePilotAppearanceService _appearance;
        private readonly ICreatureStatService _creatureStat;
        private readonly IDBService _db;
        private readonly IEnmityChangeService _enmityChange;
        private readonly ISpaceService _space;
        private readonly ISpaceTargetService _target;
        private readonly ISpaceModuleRecastService _recast;

        public SpaceExitService(
            IAbilityAuraService abilityAura,
            ICreatureStatService creatureStat,
            IDBService db,
            IEnmityChangeService enmityChange,
            ISpaceService space,
            ISpacePilotAppearanceService appearance,
            ISpaceTargetService target,
            ISpaceModuleRecastService recast)
        {
            _abilityAura = abilityAura;
            _creatureStat = creatureStat;
            _db = db;
            _enmityChange = enmityChange;
            _space = space;
            _appearance = appearance;
            _target = target;
            _recast = recast;
        }

        /// <summary>
        /// When a player enters the module, if they were piloting a ship, send them to the instance.
        /// Note that if the server rebooted since they logged off, the normal persistent locations script
        /// will take over and send them to the last dock they were at.
        /// A player who is no longer piloting (for example, their ship was destroyed) or whose ship
        /// interior is gone keeps their normal location instead.
        /// </summary>
        public void WarpPlayerInsideShip(uint player)
        {
            var wasPiloting = _space.IsPlayerInSpaceMode(player);
            ExitSpaceMode(player);
            _abilityAura.ReapplyPlayerAuraAOE(player);

            if (!PilotReturnLocation.TryTake(player, wasPiloting, out var location))
                return;

            AssignCommand(player, () => ClearAllActions());
            AssignCommand(player, () => ActionJumpToLocation(location));
        }

        /// <summary>
        /// Makes the player exit space mode which reverts the player's appearance, loads the character's hot bar, etc.
        /// </summary>
        /// <param name="player">The player exiting space mode.</param>
        public void ExitSpaceMode(uint player)
        {
            if (!_space.IsPlayerInSpaceMode(player))
                return;

            CloneShip(player);

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var shipId = dbPlayer.ActiveShipId;
            var dbShip = _db.Get<PlayerShip>(shipId);

            _target.ClearCurrentTarget(player);
            _appearance.RestoreCharacterAppearance(player, dbPlayer);
            _creatureStat.ApplyCreatureMovementRate(player);
            _enmityChange.RemoveCreatureEnmity(player);

            _recast.ClearShipModuleRecasts(player, dbPlayer);
            // Save the ship's hot bar and unassign the active ship Id.
            dbShip.PlayerHotBars[playerId] = CreaturePlugin.SerializeQuickbar(player);
            dbPlayer.ActiveShipId = Guid.Empty.ToString();

            // Remove all module feats from the player.
            foreach (var (feat, _) in _space.ShipModuleFeats)
            {
                CreaturePlugin.RemoveFeat(player, feat);
            }

            // Load the player's hot bar.
            if (string.IsNullOrWhiteSpace(dbPlayer.SerializedHotBar) ||
                !CreaturePlugin.DeserializeQuickbar(player, dbPlayer.SerializedHotBar))
            {
                // Deserialization failed. Clear out the player's hot bar and start fresh.
                for (var slot = 0; slot <= 35; slot++)
                {
                    PlayerPlugin.SetQuickBarSlot(player, slot, PlayerQuickBarSlot.Empty(QuickBarSlotType.Empty));
                }

                dbPlayer.SerializedHotBar = CreaturePlugin.SerializeQuickbar(player);
            }

            _db.Set(dbPlayer);
            _db.Set(dbShip);

            // Destroy the NPC clone.
            _appearance.DestroyPilotClone(player);

            if (_space.PlayersInSpace.Contains(player))
                _space.PlayersInSpace.Remove(player);

            ExecuteScript("space_exit", player);
        }

        public void CloneShip(uint player)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var shipId = dbPlayer.ActiveShipId;
            var dbShip = _db.Get<PlayerShip>(shipId);
            var dbProperty = _db.Get<WorldProperty>(dbShip.PropertyId);
            var shipDetail = _space.GetShipDetailByItemTag(dbShip.Status.ItemTag);

            // The existence of a current location on a ship property indicates it is currently in space.
            // Spawn an NPC representing the ship at the location of the player.
            if (dbProperty.Positions.ContainsKey(PropertyLocationType.CurrentPosition))
            {
                if (_space.ShipClones.ContainsKey(shipId) &&
                    !GetIsObjectValid(_space.ShipClones[shipId]))
                {
                    var location = GetLocation(player);
                    var position = GetPositionFromLocation(location);
                    dbProperty.Positions[PropertyLocationType.CurrentPosition] = new PropertyLocation
                    {
                        AreaResref = GetResRef(GetAreaFromLocation(location)),
                        X = position.X,
                        Y = position.Y,
                        Z = position.Z,
                        Orientation = GetFacingFromLocation(location)
                    };
                    _db.Set(dbProperty);

                    var clone = CreateObject(ObjectType.Creature, "player_starship", location);
                    SetCreatureAppearanceType(clone, shipDetail.Appearance);
                    SetName(clone, dbProperty.CustomName);

                    _space.ShipClones[dbShip.Id] = clone;
                }
            }
            // Otherwise the assumption is the ship is docked. A clone isn't needed and the ship should be removed
            // from the cache.
            else
            {
                _space.ShipClones.Remove(dbShip.Id);
            }
        }
    }
}
