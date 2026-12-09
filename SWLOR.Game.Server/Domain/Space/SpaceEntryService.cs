using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Space
{
    /// <summary>
    /// A pilot entering space (a part of <c>Space</c>): the ship's module feat names, descriptions and artwork put back at login,
    /// the pilot taken out of space at login, and space mode itself (ground effects removed, the seated stand-in, the ship's
    /// appearance, the module feats and the ship's hot bar, the unpiloted ship clone replaced). The pilot registries, the space
    /// mode check, the ship catalog and the slot feats come from the stay part (<c>ISpaceService</c>); the module recasts from the
    /// recast part, the stand-in from the appearance part and leaving space from the exit part.
    /// </summary>
    public class SpaceEntryService : ISpaceEntryService
    {
        private readonly ISpacePilotAppearanceService _appearance;
        private readonly ICreatureStatService _creatureStat;
        private readonly IDBService _db;
        private readonly ISpaceExitService _exit;
        private readonly ISpaceService _space;
        private readonly ISpaceModuleRecastService _recast;
        private readonly IStatusEffectService _statusEffect;

        public SpaceEntryService(
            ICreatureStatService creatureStat,
            IDBService db,
            IStatusEffectService statusEffect,
            ISpaceService space,
            ISpacePilotAppearanceService appearance,
            ISpaceExitService exit,
            ISpaceModuleRecastService recast)
        {
            _creatureStat = creatureStat;
            _db = db;
            _statusEffect = statusEffect;
            _space = space;
            _appearance = appearance;
            _exit = exit;
            _recast = recast;
        }

        [PlayerSession(PlayerReload.LoginOnly,
            "Takes a pilot out of space at login; the players in space and the ship clones are carried.")]
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public void EnterServer()
        {
            var player = GetEnteringObject();
            ReloadPlayerTlkStrings();
            _exit.WarpPlayerInsideShip(player);
        }

        /// <summary>
        /// When a player enters the game, reapply any custom TLK strings related to ship module feats.
        /// </summary>
        private void ReloadPlayerTlkStrings()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player) || GetIsDM(player)) return;
            if (!_space.IsPlayerInSpaceMode(player)) return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var dbPlayerShip = _db.Get<PlayerShip>(dbPlayer.ActiveShipId);

            foreach (var (slot, shipModule) in dbPlayerShip.Status.HighPowerModules)
            {
                var shipModuleDetail = _space.GetShipModuleDetailByItemTag(shipModule.ItemTag);
                var feat = _space.HighSlotToFeat(slot);
                ApplyShipModuleFeat(player, shipModuleDetail, feat);
            }
            foreach (var (slot, shipModule) in dbPlayerShip.Status.LowPowerModules)
                ApplyShipModuleFeat(player, _space.GetShipModuleDetailByItemTag(shipModule.ItemTag), _space.LowSlotToFeat(slot));
            _recast.RestoreShipModuleRecasts(player);
        }

        /// <summary>
        /// Makes the player enter space mode which changes the player's appearance, loads the ship's hot bar, etc.
        /// </summary>
        /// <param name="player">The player entering space mode.</param>
        /// <param name="shipId">The Id of the ship to enter space with.</param>
        /// <param name="pilotLocation">The interior location where the Pilot clone should remain.</param>
        public void EnterSpaceMode(uint player, string shipId, Location pilotLocation)
        {
            // Ground effects must be removed when entering space mode.
            // Otherwise players could buff on the ground, then get those same bonuses while in space.
            _statusEffect.RemoveAllStatusEffects(player, includeCraftingStyles: true);
            for (var effect = GetFirstEffect(player); GetIsEffectValid(effect); effect = GetNextEffect(player))
            {
                RemoveEffect(player, effect);
            }

            _appearance.ClonePlayerAndSit(player, pilotLocation);

            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var dbPlayerShip = _db.Get<PlayerShip>(shipId);
            var shipDetail = _space.GetShipDetailByItemTag(dbPlayerShip.Status.ItemTag);

            // Snapshot the character's appearance at the moment it gets overwritten so exiting
            // space restores exactly what they looked like, even if the value captured at
            // character initialization is stale or corrupted.
            var currentAppearance = GetAppearanceType(player);
            if (currentAppearance != AppearanceType.Invalid && !_space.IsShipAppearance(currentAppearance))
            {
                dbPlayer.OriginalAppearanceType = currentAppearance;
            }

            // Update player appearance to match that of the ship.
            SetCreatureAppearanceType(player, shipDetail.Appearance);
            _creatureStat.ApplyCreatureMovementRate(player);

            // Set active ship Id and serialize the player's hot bar.
            dbPlayer.SerializedHotBar = CreaturePlugin.SerializeQuickbar(player);
            dbPlayer.ActiveShipId = shipId;

            foreach(var (slot, shipModule) in dbPlayerShip.Status.HighPowerModules)
            {
                var feat = _space.HighSlotToFeat(slot);
                var shipModuleDetail = _space.GetShipModuleDetailByItemTag(shipModule.ItemTag);

                // Passive modules shouldn't be converted to feats.
                if (shipModuleDetail.Type == ShipModuleType.Passive) continue;

                // Convert current ship module to feat.
                CreaturePlugin.AddFeat(player, feat);

                // Rename the feat to match the configured name on the ship module.
                ApplyShipModuleFeat(player, shipModuleDetail, feat);
            }

            foreach (var (slot, shipModule) in dbPlayerShip.Status.LowPowerModules)
            {
                var feat = _space.LowSlotToFeat(slot);
                var shipModuleDetail = _space.GetShipModuleDetailByItemTag(shipModule.ItemTag);

                // Passive modules shouldn't be converted to feats.
                if (shipModuleDetail.Type == ShipModuleType.Passive) continue;

                // Convert current ship module to feat.
                CreaturePlugin.AddFeat(player, feat);

                // Rename the feat to match the configured name on the ship module.
                ApplyShipModuleFeat(player, shipModuleDetail, feat);
            }

            // Load the player's ship hot bar.
            if (!dbPlayerShip.PlayerHotBars.ContainsKey(playerId) ||
                !CreaturePlugin.DeserializeQuickbar(player, dbPlayerShip.PlayerHotBars[playerId]))
            {
                const int MaxSlots = 35;

                // Deserialization failed. Clear out the player's hot bar and start fresh.
                for (var slot = 0; slot <= MaxSlots; slot++)
                {
                    PlayerPlugin.SetQuickBarSlot(player, slot, PlayerQuickBarSlot.Empty(QuickBarSlotType.Empty));
                }

                var currentSlot = 0;
                foreach (var (slot, shipModule) in dbPlayerShip.Status.HighPowerModules)
                {
                    var feat = _space.HighSlotToFeat(slot);
                    var shipModuleDetail = _space.GetShipModuleDetailByItemTag(shipModule.ItemTag);
                    if (shipModuleDetail.Type != ShipModuleType.Passive)
                    {
                        PlayerPlugin.SetQuickBarSlot(player, currentSlot, PlayerQuickBarSlot.UseFeat(feat));

                        currentSlot++;
                    }
                }
                foreach (var (slot, shipModule) in dbPlayerShip.Status.LowPowerModules)
                {
                    var feat = _space.LowSlotToFeat(slot);
                    var shipModuleDetail = _space.GetShipModuleDetailByItemTag(shipModule.ItemTag);
                    if (shipModuleDetail.Type != ShipModuleType.Passive)
                    {
                        PlayerPlugin.SetQuickBarSlot(player, currentSlot, PlayerQuickBarSlot.UseFeat(feat));

                        currentSlot++;
                    }
                }

                dbPlayerShip.PlayerHotBars[playerId] = CreaturePlugin.SerializeQuickbar(player);
            }

            _db.Set(dbPlayer);
            _db.Set(dbPlayerShip);

            // Replace the unpiloted NPC with the player and mark the controls occupied
            // immediately; DestroyObject may leave the NPC valid until the frame ends.
            if (_space.ShipClones.TryGetValue(dbPlayerShip.Id, out var clone) && GetIsObjectValid(clone))
            {
                DestroyObject(clone);
            }
            _space.ShipClones[dbPlayerShip.Id] = OBJECT_INVALID;

            if(!_space.PlayersInSpace.Contains(player))
                _space.PlayersInSpace.Add(player);

            _recast.RestoreShipModuleRecasts(player);
            ExecuteScript("space_enter", player);
        }

        /// <summary>
        /// Applies the custom TLKs related to a ship module feat.
        /// Also applies an override of the ship module onto the ship feat's texture.
        /// </summary>
        /// <param name="player">The player who will receive the overrides.</param>
        /// <param name="shipModuleDetail">The ship module detail whose name, description, and graphic will be loaded.</param>
        /// <param name="feat">The ship module feat</param>
        private void ApplyShipModuleFeat(uint player, ShipModuleDetail shipModuleDetail, FeatType feat)
        {
            if (!GetIsObjectValid(player)) return;
            if (!_space.ShipModuleFeats.ContainsKey(feat)) return;

            var shipModuleFeat = _space.ShipModuleFeats[feat];

            PlayerPlugin.SetTlkOverride(player, shipModuleFeat.NameTlkId, shipModuleFeat.SlotName + ":" + shipModuleDetail.Name);
            PlayerPlugin.SetTlkOverride(player, shipModuleFeat.DescriptionTlkId, shipModuleDetail.Description);

            SetTextureOverride(shipModuleFeat.TextureName, shipModuleDetail.Texture, player);
        }
    }
}
