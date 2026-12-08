using System.Collections.Generic;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The effects a player keeps for a session and the restore of the login ghost and the crafting styles after a revive: the logic that
    /// used to be static in <c>PlayerTemporaryEffects</c>, moved here unchanged. The login and space exit handlers run on the container's
    /// instance; static callers reach it through <c>GameServices.PlayerTemporaryEffects</c>. <see cref="ApplyCutsceneGhostToPlayer"/>
    /// reads no service and stays static, so the craft session world calls it without taking this service.
    /// </summary>
    public class PlayerTemporaryEffectsService : IPlayerTemporaryEffectsService
    {
        private const string GhostRestorePendingVariable = "GHOST_RESTORE_PENDING";

        private readonly ICraftStyleRestore _craftStyleEffects;
        private readonly ICreatureStatService _creatureStat;
        private readonly IDBService _db;
        private readonly IHeadScaleAppearance _headScaleAppearance;

        public PlayerTemporaryEffectsService(
            ICraftStyleRestore craftStyleEffects,
            ICreatureStatService creatureStat,
            IDBService db,
            IHeadScaleAppearance headScaleAppearance)
        {
            _craftStyleEffects = craftStyleEffects;
            _creatureStat = creatureStat;
            _db = db;
            _headScaleAppearance = headScaleAppearance;
        }

        [PlayerSession(PlayerReload.LoginOnly,
            "The ghost, scale and movement effects stay in the engine; a rerun would free a player held by a craft, a call or a refinery.")]
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public void ApplyTemporaryEffects()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player) || GetIsDM(player) || GetIsDMPossessed(player))
                return;

            ApplyCutsceneGhostToPlayer(player);
            ApplyHeight(player);
            ApplyHeadScale(player);
            RemoveStaleActivityImmobility(player);
            ReapplySpeed(player);
        }

        /// <summary>Lets other creatures walk through the player; the engine ignores it on an already ghosted player.</summary>
        public static void ApplyCutsceneGhostToPlayer(uint player)
        {
            var effect = SupernaturalEffect(EffectCutsceneGhost());
            ApplyEffectToObject(DurationType.Permanent, effect, player);
        }

        private void ApplyHeight(uint player)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);

            SetObjectVisualTransform(player, ObjectVisualTransform.Scale, dbPlayer.AppearanceScale);
        }

        private void ApplyHeadScale(uint player)
        {
            var playerId = GetObjectUUID(player);
            var dbPlayer = _db.Get<Player>(playerId);
            var headScale = dbPlayer.HeadAppearanceScale <= 0f ? 1.0f : dbPlayer.HeadAppearanceScale;

            _headScaleAppearance.SetHeadScale(player, headScale);
        }

        private static void RemoveStaleActivityImmobility(uint player)
        {
            RemoveEffectByTag(player, PlayerActivityEffectTag.CraftingImmobilize);
            RemoveEffectByTag(player, PlayerActivityEffectTag.HoloComImmobilize);
            RemoveEffectByTag(player, PlayerActivityEffectTag.RefiningImmobilize);

            for (var effect = GetFirstEffect(player); GetIsEffectValid(effect); effect = GetNextEffect(player))
            {
                if (GetEffectType(effect) == EffectTypeScript.CutsceneImmobilize &&
                    string.IsNullOrWhiteSpace(GetEffectTag(effect)))
                {
                    RemoveEffect(player, effect);
                }
            }
        }

        private void ReapplySpeed(uint player)
        {
            _creatureStat.ApplyCreatureMovementRate(player);
        }

        /// <summary>
        /// Death strips every effect; restores the login ghost and the crafting styles the player selected once the revive settles.
        /// Every revive (respawn, subdual, Resuscitation, a DM raise) calls this.
        /// </summary>
        public void RestoreGhostAfterRevive(uint creature)
        {
            // Marked until the restore runs, so a hot reload that drops the closure can run it (RestoreGhostForReload).
            SetLocalBool(creature, GhostRestorePendingVariable, true);
            DelayCommand(0.1f, () => RestoreGhostNow(creature));
        }

        private void RestoreGhostNow(uint creature)
        {
            DeleteLocalBool(creature, GhostRestorePendingVariable);
            if (ShouldHaveGhost(creature) && !GetIsDead(creature))
            {
                ApplyCutsceneGhostToPlayer(creature);
                _craftStyleEffects.Restore(creature);
            }
        }

        /// <summary>Entering space mode strips every effect, so the login ghost returns on leaving it.</summary>
        [NWNEventHandler(ScriptName.OnSpaceExit)]
        public void RestoreGhostOnSpaceExit()
        {
            // A pilot killed with their ship leaves space mode dead; their revive restores the ghost.
            var player = OBJECT_SELF;
            if (ShouldHaveGhost(player) && !GetIsDead(player))
                ApplyCutsceneGhostToPlayer(player);
        }

        /// <summary>
        /// When a hot reload has activated a new build: a player revived just before the reload gets the ghost and crafting styles the
        /// revive's restore (a closure the reload dropped) would have given back. The revive marks the player until the restore runs.
        /// </summary>
        [ReloadHook(ReloadHookPhase.Resume)]
        public void RestoreGhostForReload(IReadOnlyList<uint> players)
        {
            foreach (var player in players)
            {
                if (GetLocalBool(player, GhostRestorePendingVariable))
                    RestoreGhostNow(player);
            }
        }

        private static bool ShouldHaveGhost(uint creature)
        {
            return GetIsObjectValid(creature) && GetIsPC(creature) && !GetIsDM(creature) && !GetIsDMPossessed(creature);
        }
    }
}
