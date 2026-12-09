using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Feature;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using NumericsVector3 = System.Numerics.Vector3;
using ScriptVisualTransform = SWLOR.NWN.API.NWScript.Enum.ObjectVisualTransform;
using static SWLOR.Game.Server.Native.PairedRangedPresentation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Cosmetic pistol launches; never resolves damage, ammunition, traits or progression. Moved from
    /// <c>Native/PairedRangedPresentation</c> (the muzzle geometry, the constants and the offsets stay there, and are read
    /// bare through <c>using static</c>), as Readmes/MaintainabilityRefactorNativeHooks.md plans. The bodies are the originals:
    /// the twin pistol equipment service they reached through <c>GameServices</c> is injected, and the three anchor tables,
    /// which were static fields, are this instance's own, so each build has tables of its own as each build's assembly had
    /// its own statics. The handlers and the reload hook keep their events and positions on the instance.
    /// </summary>
    public class CombatPairedRangedPresentationService : ICombatPairedRangedPresentationService
    {
        private const long ReplicationWarmupMilliseconds = 250;
        // Clients apply a moved anchor late and draw a bolt sent in the same frame from its previous
        // spot, such as where the actor stood earlier. Free anchors therefore wait at the hand they
        // serve (even slots at the main muzzle, odd slots at the companion muzzle) before they fire.
        private const float ParkToleranceMeters = .05f;
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<uint, (uint[] Sources, long[] BusyUntil, long ReadyAt, uint Area)> Anchors = new();
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<uint, (NumericsVector3 Position, float Facing)> LastPoses = new();
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly Dictionary<uint, int> LaunchCounts = new();

        private readonly ITwinPistolEquipmentService _twinPistolEquipment;

        public CombatPairedRangedPresentationService(ITwinPistolEquipmentService twinPistolEquipment)
        {
            _twinPistolEquipment = twinPistolEquipment;
        }

        /// <summary>Warm invisible client-known anchors when a valid pair is equipped.</summary>
        public void Prepare(uint actor)
        {
            if (!GetIsObjectValid(actor) || GetObjectType(actor) != ObjectType.Creature ||
                GetIsDead(actor) || !_twinPistolEquipment.IsActivePair(actor)) return;
            var area = GetArea(actor);
            if (!GetIsObjectValid(area)) return;
            if (Anchors.TryGetValue(actor, out var existing) && existing.Area == area &&
                Array.TrueForAll(existing.Sources, GetIsObjectValid)) return;
            Release(actor);
            var sources = new uint[SourceAnchorCount];
            var position = GetPosition(actor);
            var facing = GetFacing(actor);
            var scale = VisualScale(actor);
            for (var index = 0; index < sources.Length; index++)
            {
                sources[index] = CreateObject(ObjectType.Placeable, MuzzleBlueprint,
                    Location(area, ResolveSlotMuzzle(position, facing, index, scale), 0f), false, MuzzleTag);
                if (GetIsObjectValid(sources[index])) continue;
                DestroyAnchors(sources);
                return;
            }
            Anchors[actor] = (sources, new long[SourceAnchorCount],
                Clock.TickCount64 + ReplicationWarmupMilliseconds, area);
            LastPoses[actor] = (position, facing);
        }

        /// <summary>Bolts presented for the actor since its pool was prepared.</summary>
        public int GetLaunchCount(uint actor) => LaunchCounts.GetValueOrDefault(actor);

        /// <summary>
        /// While a hot reload quiesces the old build: every actor's muzzle anchors are destroyed, NPCs' as well as players' (whose
        /// logout step does the same), because the pools are this build's memory and the new build cannot find them to reuse or remove.
        /// </summary>
        [ReloadHook(ReloadHookPhase.Quiesce)]
        public void ReleaseAllForReload(IReadOnlyList<uint> players)
        {
            foreach (var actor in Anchors.Keys.ToList())
                Release(actor);
        }

        public void Release(uint actor)
        {
            LastPoses.Remove(actor);
            LaunchCounts.Remove(actor);
            if (!Anchors.Remove(actor, out var pool)) return;
            DestroyAnchors(pool.Sources);
        }

        /// <summary>Moves every free source to the muzzle its slot serves, ahead of the shots that use it.</summary>
        public void Park(uint actor)
        {
            if (!Anchors.TryGetValue(actor, out var pool) || pool.Area != GetArea(actor)) return;
            var now = Clock.TickCount64;
            var position = GetPosition(actor);
            var facing = GetFacing(actor);
            var scale = VisualScale(actor);
            for (var slot = 0; slot < pool.Sources.Length; slot++)
                if (pool.BusyUntil[slot] <= now)
                    MoveIfNeeded(pool.Sources[slot], ResolveSlotMuzzle(position, facing, slot, scale));
        }

        private static void MoveIfNeeded(uint anchor, NumericsVector3 point)
        {
            if (GetIsObjectValid(anchor) && NumericsVector3.Distance(GetPosition(anchor), point) > ParkToleranceMeters)
                ObjectPlugin.SetPosition(anchor, point);
        }

        private static float VisualScale(uint actor)
        {
            var scale = GetObjectVisualTransform(actor, ScriptVisualTransform.Scale);
            if (!float.IsFinite(scale) || scale <= 0f) scale = 1f;
            if (float.TryParse(Get2DAString("appearance", "HEIGHT", (int)GetAppearanceType(actor)),
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                    out var height) && height > 0f)
                scale *= height / 2f;
            return scale;
        }

        /// <summary>Parks an actor's anchors once it has held the same position and facing for one check.</summary>
        private void ParkSettledActors()
        {
            foreach (var actor in new List<uint>(Anchors.Keys))
            {
                if (!GetIsObjectValid(actor)) continue;
                var position = GetPosition(actor);
                var facing = GetFacing(actor);
                if (LastPoses.TryGetValue(actor, out var last) &&
                    NumericsVector3.Distance(last.Position, position) < ParkToleranceMeters &&
                    MathF.Abs(last.Facing - facing) < 2f)
                    Park(actor);
                LastPoses[actor] = (position, facing);
            }
        }

        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void StartParking() =>
            Scheduler.ScheduleRepeating(ParkSettledActors, TimeSpan.FromMilliseconds(500));

        public void OnCompanionLaunch(uint actor, uint target, bool hit) => OnLaunch(actor, target, hit, true);

        /// <summary>Active abilities supply both visual hands; ordinary attacks retain their native main projectile.</summary>
        public void OnAbilityWeaponLaunch(uint actor, uint target, uint weapon, bool hit)
        {
            var activePair = _twinPistolEquipment.IsActivePair(actor);
            var main = GetItemInSlot(InventorySlot.RightHand, actor);
            var companion = GetItemInSlot(InventorySlot.LeftHand, actor);
            if (ShouldPresentAbilityWeapon(activePair, weapon, main, companion))
                OnLaunch(actor, target, hit, weapon == companion);
        }

        private void OnLaunch(uint actor, uint target, bool hit, bool companion)
        {
            if (!GetIsObjectValid(actor) || !GetIsObjectValid(target) || GetArea(actor) != GetArea(target)) return;
            Prepare(actor);
            if (!Anchors.TryGetValue(actor, out var pool)) return;
            var main = GetItemInSlot(InventorySlot.RightHand, actor);
            var offhand = GetItemInSlot(InventorySlot.LeftHand, actor);
            var muzzle = ResolveMuzzle(GetPosition(actor), GetFacing(actor), companion, VisualScale(actor));
            var destination = GetPosition(target) + NumericsVector3.UnitZ;
            var remaining = pool.ReadyAt - Clock.TickCount64;
            if (remaining > 0)
            {
                // Newly created invisible objects must reach the client before a MIRV can
                // refer to them. Normal equip/enter warmup completes before the first shot.
                AssignCommand(GetModule(), () => DelayCommand(remaining / 1000f, () =>
                {
                    if (Anchors.TryGetValue(actor, out var current) && ReferenceEquals(current.Sources, pool.Sources) &&
                        current.ReadyAt == pool.ReadyAt) Launch(actor, target, hit, companion, muzzle, destination, main, offhand);
                }));
                return;
            }
            Launch(actor, target, hit, companion, muzzle, destination, main, offhand);
        }

        private void Launch(uint actor, uint target, bool hit, bool companionHand, NumericsVector3 muzzle,
            NumericsVector3 destination, uint main, uint companion)
        {
            if (!GetIsObjectValid(actor) || !GetIsObjectValid(target) ||
                !Anchors.TryGetValue(actor, out var pool) || pool.Area != GetArea(actor) ||
                GetArea(actor) != GetArea(target) || GetIsDead(actor) || GetCurrentHitPoints(actor) <= 0 ||
                !_twinPistolEquipment.IsActivePair(actor) ||
                GetItemInSlot(InventorySlot.RightHand, actor) != main ||
                GetItemInSlot(InventorySlot.LeftHand, actor) != companion) return;
            // Lease sources for hits too. Moving a shared source in the same frame can retarget
            // the other hand's MIRV or a previous target of the same volley before clients see it.
            var slot = LeaseProjectileAnchor(pool.BusyUntil, Clock.TickCount64,
                NumericsVector3.Distance(muzzle, destination), companionHand);
            if (slot < 0) return;
            var source = pool.Sources[slot];
            if (!GetIsObjectValid(source)) return;
            MoveIfNeeded(source, muzzle);
            // The reference-backed MIRV route uses the anchor as its visual creator, and the engine's
            // miss variant picks a point beside the target. Combat credit and impact timing belong to
            // the separate attack resolver.
            AssignCommand(source, () => ApplyEffectToObject(DurationType.Instant,
                EffectVisualEffect(VisualEffect.Mirv_StarWars_Bolt2, !hit), target));
            LaunchCounts[actor] = GetLaunchCount(actor) + 1;
            AssignCommand(actor, () => PlaySound(PistolAnimationService.PistolShotSound));
        }

        private static void DestroyAnchors(IEnumerable<uint> anchors)
        {
            foreach (var anchor in anchors)
                if (anchor != 0 && GetIsObjectValid(anchor)) DestroyObject(anchor);
        }

        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public void OnAreaEnter() => Prepare(GetEnteringObject());

        [PlayerSession(PlayerReload.Quiesce,
            "The muzzle anchors are tracked only in the old build, so they are destroyed as at logout instead of being left in the world.",
            Step = nameof(ReleaseFor))]
        [NWNEventHandler(ScriptName.OnAreaExit)]
        [NWNEventHandler(ScriptName.OnModuleExit)]
        public void OnExit() => ReleaseFor(GetExitingObject());

        /// <summary>
        /// The work of <see cref="OnExit"/> for <paramref name="actor"/>: the logout's handler, and a hot reload's quiescence step for a player who stays online.
        /// </summary>
        public void ReleaseFor(uint actor) => Release(actor);

        [NWNEventHandler(ScriptName.OnCreatureDeathAfter)]
        public void OnCreatureDeath() => Release(OBJECT_SELF);

        [NWNEventHandler(ScriptName.OnModuleDeath)]
        public void OnPlayerDeath() => Release(GetLastPlayerDied());

        [NWNEventHandler(ScriptName.OnModuleHeartbeat)]
        public void RemoveAbandonedAnchors()
        {
            foreach (var actor in new List<uint>(Anchors.Keys))
                if (!GetIsObjectValid(actor) || GetIsDead(actor) ||
                    GetArea(actor) != Anchors[actor].Area || !_twinPistolEquipment.IsActivePair(actor))
                    Release(actor);
        }
    }
}
