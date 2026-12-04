using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Service.EdictService;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.PropertyService;
using SWLOR.Game.Server.Service.StatusEffectService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service
{
    public class Death
    {
        private const string DefaultRespawnWaypointTag = "DTH_DEFAULT_RESPAWN_POINT";
        private const string DebtWaivedVariable = "DEATH_DEBT_WAIVED";

        /// <summary>
        /// When a player starts dying, instantly kill them.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleDying)]
        public static void OnPlayerDying()
        {
            var player = GetLastPlayerDying();
            if (Combat.TryPreventFatalDamageAndGrantTemporaryHP(player, 0, restoreToOneHP: true))
                return;

            ApplyEffectToObject(DurationType.Instant, EffectDeath(), player);
        }

        /// <summary>
        /// Handles resetting a player's standard faction reputations and displaying the respawn pop-up menu.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleDeath)]
        public static void OnPlayerDeath()
        {
            var player = GetLastPlayerDied();
            NamedAnimation.ClearOnDeath(player);
            Feature.UsePerkFeat.ClearQueuedAbility(player);

            // A destroyed ship ejects its pilot alive in an escape pod, so there is nothing to revive or respawn.
            if (Space.ApplyDeath(player))
                return;

            var hostile = GetLastHostileActor(player);
            Feature.AbilityDefinition.ReviveRules.RecordPlayerDeath(player, hostile);

            SetStandardFactionReputation(StandardFaction.Commoner, 100, player);
            SetStandardFactionReputation(StandardFaction.Merchant, 100, player);
            SetStandardFactionReputation(StandardFaction.Defender, 100, player);

            var factionMember = GetFirstFactionMember(hostile, false);
            while (GetIsObjectValid(factionMember))
            {
                ClearPersonalReputation(player, factionMember);
                factionMember = GetNextFactionMember(hostile, false);
            }

            // A duel, and the protection after a third party voids one, turns a fall into a subdual whoever landed the
            // blow and whatever either player's settings are.
            var isDuelFall = Duels.TakeFall(player, hostile);
            var isSubdual = isDuelFall || IsSubdualDeath(hostile);
            // A subdual charges no XP debt, so Requiem is claimed only by a death that can.
            if (isSubdual)
                DeleteLocalInt(player, DebtWaivedVariable);
            else
                RecordDeathDebtWaiver(player);
            StatusEffect.ClearStatusEffectsOnDeath(player);

            // A defeat or a subdual collects a city bounty on the identity the player shows. A duel never pays one.
            CityBounties.ClaimOnFall(player, hostile, isDuelFall);

            // Only a subdual revives on the spot. Every other death, a lethal kill by another
            // player included, leaves the player dead with the respawn panel.
            if (isDuelFall)
            {
                ApplySubdual(player, PvpCombat.GetControllingPlayer(hostile));
            }
            else if (isSubdual)
            {
                ApplySubdual(player, hostile);
            }
            else
            {
                const string RespawnMessage = "You have died. Wait for another player to revive you or respawn to go to your registered medical center.";
                PopUpDeathGUIPanel(player, true, true, 0, RespawnMessage);

                WriteAudit(player);
            }
        }

        private static bool IsSubdualDeath(uint hostile)
        {
            var hostileIsPlayer = GetIsPC(hostile);
            var hostileIsDM = GetIsDM(hostile) || GetIsDMPossessed(hostile);
            var dbHostilePlayer = hostileIsPlayer && !hostileIsDM
                ? DB.Get<Player>(GetObjectUUID(hostile))
                : null;

            return IsSubdualDeath(hostileIsPlayer, hostileIsDM, dbHostilePlayer);
        }

        /// <summary>
        /// Whether a player's death is a subdual: the killer is a player, not a DM, whose subdual
        /// mode is on. A subdued player is revived where they fell; any other death, including a
        /// lethal kill by another player, shows the respawn panel.
        /// </summary>
        /// <param name="hostileIsPlayer">Whether the killer is player-controlled.</param>
        /// <param name="hostileIsDM">Whether the killer is a DM or a DM-possessed creature.</param>
        /// <param name="dbHostilePlayer">The killer's player record. May be null.</param>
        /// <returns>true if the death is a subdual, false if the player stays dead.</returns>
        public static bool IsSubdualDeath(bool hostileIsPlayer, bool hostileIsDM, Player dbHostilePlayer)
        {
            return hostileIsPlayer &&
                   !hostileIsDM &&
                   dbHostilePlayer?.Settings?.IsSubdualModeEnabled == true;
        }

        /// <summary>
        /// Status effects are cleared when a player dies, so a death-debt waiver is claimed here and
        /// used when the debt would be charged at respawn. Every death replaces the previous claim.
        /// </summary>
        private static void RecordDeathDebtWaiver(uint player)
        {
            DeleteLocalInt(player, DebtWaivedVariable);
            foreach (var effect in StatusEffect.GetCreatureStatusEffects(player).GetAllEffects()
                         .OfType<IDeathDebtWaiverStatusEffect>().ToList())
            {
                if (!effect.TryConsumeDeathDebtWaiver())
                    continue;

                SetLocalInt(player, DebtWaivedVariable, 1);
                return;
            }
        }

        /// <summary>
        /// Stands a fallen player back up as subdued: knocked down and penalized, but alive.
        /// </summary>
        /// <param name="player">The player who fell.</param>
        /// <param name="subduer">The player credited with the blow, or OBJECT_INVALID when no player is.</param>
        private static void ApplySubdual(uint player, uint subduer)
        {
            var hasSubduer = GetIsObjectValid(subduer);
            if (CombatRecorder.IsRecording)
                CombatRecorder.RecordSubdual(player, subduer);
            SendMessageToPC(player, "You have been subdued.");
            Messaging.SendMessageNearbyToPlayers(
                player,
                receiver => hasSubduer
                    ? $"{PlayerName.GetDisplayName(receiver, player)} has been subdued by {PlayerName.GetDisplayName(receiver, subduer)}."
                    : $"{PlayerName.GetDisplayName(receiver, player)} has been subdued.");
            ApplyEffectToObject(DurationType.Instant, EffectResurrection(), player);
            Feature.PlayerTemporaryEffects.RestoreGhostAfterRevive(player);
            DelayCommand(0.1f, () => Ability.ReapplyAuraEffectsForCreature(player));
            StatusEffect.ApplyStatusEffect(player, player, typeof(KnockdownStatusEffect), 60f);
            StatusEffect.ApplyStatusEffect(player, player, typeof(SubdualPenaltyStatusEffect), 300f);
        }

        /// <summary>
        /// Handles setting player's HP, FP, and STM to half of maximum,
        /// applies penalties for death, and teleports him or her to their home point.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleRespawn)]
        public static void OnPlayerRespawn()
        {
            var player = GetLastRespawnButtonPresser();
            var maxHP = GetMaxHitPoints(player);

            var amount = maxHP / 2;
            ApplyEffectToObject(DurationType.Instant, EffectResurrection(), player);
            Feature.PlayerTemporaryEffects.RestoreGhostAfterRevive(player);
            if (CombatRecorder.IsRecording)
                CombatRecorder.RecordRespawn(player);
            using (CombatRecorder.BeginRespawnAttribution())
                ApplyEffectToObject(DurationType.Instant, EffectHeal(amount), player);

            SendToHomePoint(player);
            var xpLost = ApplyPenalties(player);

            WriteAudit(player, xpLost);
        }

        /// <summary>
        /// Handles setting a player's respawn point if they don't have one set already.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public static void InitializeRespawnPoint()
        {
            var player = GetEnteringObject();

            if (!GetIsPC(player) || GetIsDM(player)) return;

            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId) ?? new Player(playerId);

            // Already have a respawn point, no need to set the default one.
            if (HasRespawnArea(dbPlayer)) return;

            var waypoint = GetWaypointByTag(DefaultRespawnWaypointTag);
            var position = GetPosition(waypoint);
            var areaResref = GetResRef(GetArea(waypoint));
            var facing = GetFacing(waypoint);

            dbPlayer.RespawnLocationX = position.X;
            dbPlayer.RespawnLocationY = position.Y;
            dbPlayer.RespawnLocationZ = position.Z;
            dbPlayer.RespawnAreaResref = areaResref;
            dbPlayer.RespawnLocationOrientation = facing;

            DB.Set(dbPlayer);
        }

        /// <summary>
        /// Write an audit entry with details of this death.
        /// </summary>
        /// <param name="player">The player who died</param>
        private static void WriteAudit(uint player)
        {
            var name = PlayerName.GetAuditName(player);
            var area = GetArea(player);
            var areaName = GetName(area);
            var areaTag = GetTag(area);
            var areaResref = GetResRef(area);
            var hostile = GetLastHostileActor(player);
            var hostileName = PlayerName.GetAuditName(hostile);

            var log = $"DEATH: {name} - {areaName} - {areaTag} - {areaResref} Killed by: {hostileName}";
            Log.Write(LogGroup.Death, log);
        }


        /// <summary>
        /// Teleports player to his or her last home point.
        /// </summary>
        /// <param name="player">The player to teleport</param>
        private static void SendToHomePoint(uint player)
        {
            var playerId = GetObjectUUID(player);
            var destination = GetRespawnLocation(DB.Get<Player>(playerId));

            // Jump immediately rather than queueing an action: resurrection and the death
            // state clear the action queue, which left players respawning where they died.
            AssignCommand(player, () =>
            {
                ClearAllActions(true);
                JumpToLocation(destination);
            });
        }

        /// <summary>
        /// Returns where a player respawns: the entrance of their registered player-city Medical Center while its
        /// instance is loaded, otherwise their registered medical center, or the default respawn
        /// point (DTH_DEFAULT_RESPAWN_POINT) when no medical center is saved, its area no longer exists,
        /// or the saved point is not on walkable ground. Never returns the place the player died.
        /// </summary>
        /// <param name="dbPlayer">The player's record. May be null.</param>
        /// <returns>The location to respawn at.</returns>
        public static Location GetRespawnLocation(Player dbPlayer)
        {
            if (!string.IsNullOrWhiteSpace(dbPlayer?.RespawnPropertyId) &&
                Station.IsStationInterior(dbPlayer.RespawnPropertyId) &&
                Property.TryGetLoadedInstance(dbPlayer.RespawnPropertyId, out var medicalCenter))
            {
                var entrance = Property.GetEntrancePosition(medicalCenter.LayoutType);
                return Location(medicalCenter.Area, Vector3(entrance.X, entrance.Y, entrance.Z), entrance.W);
            }

            if (HasRespawnArea(dbPlayer))
            {
                var area = Area.GetAreaByResref(dbPlayer.RespawnAreaResref);
                if (GetIsObjectValid(area))
                {
                    var position = Vector3(
                        dbPlayer.RespawnLocationX,
                        dbPlayer.RespawnLocationY,
                        dbPlayer.RespawnLocationZ);
                    var location = Location(area, position, dbPlayer.RespawnLocationOrientation);

                    if (IsWalkable(location))
                        return location;
                }
            }

            return GetLocation(GetWaypointByTag(DefaultRespawnWaypointTag));
        }

        /// <summary>
        /// Whether a player record names a respawn area at all.
        /// </summary>
        /// <param name="dbPlayer">The player's record. May be null.</param>
        /// <returns>true if a respawn area resref is saved, false otherwise.</returns>
        public static bool HasRespawnArea(Player dbPlayer)
        {
            return !string.IsNullOrWhiteSpace(dbPlayer?.RespawnAreaResref);
        }

        private static bool IsWalkable(Location location)
        {
            var material = GetSurfaceMaterial(location);
            return material > 0 &&
                   int.TryParse(Get2DAString("surfacemat", "Walk", material), out var walkable) &&
                   walkable == 1;
        }

        /// <summary>
        /// Applies death penalties for a player.
        /// </summary>
        /// <param name="player">The player who we're applying penalties to</param>
        /// <param name="alsoSave">A change to the player record saved in the same write as the debt, such as retiring the
        /// marker that says the debt is owed, so a restart can neither lose the debt nor charge it twice.</param>
        /// <returns>The player's total XP debt after the penalty.</returns>
        public static int ApplyPenalties(uint player, Action<Player> alsoSave = null)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = DB.Get<Player>(playerId);
            if (GetLocalInt(player, DebtWaivedVariable) == 1)
            {
                DeleteLocalInt(player, DebtWaivedVariable);
                SendMessageToPC(player, "Requiem spares you any XP debt.");
                if (alsoSave != null)
                {
                    alsoSave(dbPlayer);
                    DB.Set(dbPlayer);
                }

                return dbPlayer.XPDebt;
            }

            int multiplier;

            // 300+
            if (dbPlayer.TotalSPAcquired >= 300)
                multiplier = 45;
            // 200 - 299
            else if (dbPlayer.TotalSPAcquired >= 200)
                multiplier = 35;
            // 50 - 199
            else if (dbPlayer.TotalSPAcquired >= 50)
                multiplier = 25;
            // 0 - 49
            else
                multiplier = 15;

            var social = GetAbilityScore(player, AbilityType.Social);
            var newDebt = dbPlayer.TotalSPAcquired * multiplier;
            var reductionBonus = 0f;
            // -5% per Medical Center level, halved while a situation has the Center rationing
            reductionBonus += EdictBonusRules.GetMedicalCenterReduction(
                Property.GetEffectiveUpgradeLevel(dbPlayer.CitizenPropertyId, PropertyUpgradeType.MedicalCenterLevel),
                EdictEffects.IsMedicalCenterHalved(dbPlayer));

            if (social > 10)
            {
                reductionBonus += (social - 10) * 0.03f; // -3% per SOC
            }

            if (reductionBonus > 0.8f)
                reductionBonus = 0.8f;

            newDebt -= (int)(newDebt * reductionBonus);

            dbPlayer.XPDebt += newDebt;

            const int MaxDebt = 9999999;
            if (dbPlayer.XPDebt > MaxDebt)
                dbPlayer.XPDebt = MaxDebt;

            alsoSave?.Invoke(dbPlayer);
            DB.Set(dbPlayer);

            SendMessageToPC(player, $"{newDebt} XP added to your debt. (Total: {dbPlayer.XPDebt} XP)");

            return dbPlayer.XPDebt;
        }

        /// <summary>
        /// Writes an audit entry to the Death audit group.
        /// </summary>
        /// <param name="player">The player who respawned</param>
        /// <param name="xpLost">The amount of XP lost</param>
        private static void WriteAudit(uint player, int xpLost)
        {
            var name = PlayerName.GetAuditName(player);
            var log = $"RESPAWN - {name} - {xpLost} XP lost";

            Log.Write(LogGroup.Death, log);
        }
    }
}
