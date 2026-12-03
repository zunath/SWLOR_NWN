using System.Collections.Generic;
using System.Linq;
using NWN.Native.API;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Native;
using static SWLOR.Game.Server.Native.WeaponAttackAnimation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Presents timed melee rolls as consecutive native attack bursts. Only the synchronous
    /// client serializer sees the projected fields; damage, charges and round state stay intact.
    /// Moved from <c>Native/WeaponAttackAnimation</c> (the playbacks, the timing and the heartbeat) and
    /// <c>NativeSinks/WeaponAttackAnimationSink</c> (the two per-object update hooks), as
    /// Readmes/MaintainabilityRefactorNativeHooks.md plans. The pure rules, the roll record and the packet projection stay in
    /// <c>Native/WeaponAttackAnimation</c> and are read bare through <c>using static</c>. The bodies are the originals; the
    /// playbacks, which were a static field, are this instance's own, so each build has playbacks of its own as each build's
    /// assembly had its own statics. The attack ready and swing parts, the off-hand cycle and the animation sink reach it.
    /// </summary>
    public unsafe class CombatSwingAnimationService : ICombatSwingAnimationService
    {
        internal readonly Dictionary<uint, Playback> _playbacks = new();

        internal sealed class Playback
        {
            public long Started;
            public int Duration;
            public int SwingLength;
            public byte EndAttack;
            public byte Group;
            public uint Target;
            public Roll[] Rolls;
            public int Variant;
            public bool Cancelled;
            // Even stages are swings; odd stages are ready transitions. A client must
            // receive the transition before the next swing, even if updates arrive late.
            public readonly Dictionary<uint, int> SentStages = new();
            public readonly Dictionary<uint, long> SentAt = new();
            public readonly HashSet<uint> RemappedObservers = new();
        }

        public static int CalculateSwingDuration(int cycleDuration, int handCount) =>
            Math.Min(SwingDuration,
                Math.Max(CombatRules.BaseAttackDelayMilliseconds, cycleDuration) / Math.Max(1, handCount) - TransitionDuration);

        public void Capture(CNWSCreature creature, int firstAttack, int cycleDuration, bool pendingOffHand = false)
        {
            var round = creature.m_pcCombatRound;
            var count = round.m_nCurrentAttack - firstAttack;
            if (creature.GetRangeWeaponEquipped() != 0 || count <= 0 || count > CombatRules.MaxAttacksPerSwing * 2)
            {
                if (_playbacks.TryGetValue(creature.m_idSelf, out var inactive)) inactive.Cancelled = true;
                return;
            }
            var rolls = Enumerable.Range(firstAttack, count).Select(i => Roll.Read(round.GetAttack(i))).ToArray();
            _playbacks.TryGetValue(creature.m_idSelf, out var previous);
            var visualRolls = SelectVisualRolls(rolls);
            if (pendingOffHand) visualRolls = new[] { visualRolls[0], null };
            var swingLength = CalculateSwingDuration(cycleDuration, visualRolls.Length);
            var playback = new Playback
            {
                Started = Clock.TickCount64,
                Duration = visualRolls.Length * (swingLength + TransitionDuration),
                SwingLength = swingLength,
                EndAttack = round.m_nCurrentAttack,
                Group = rolls[^1].Group,
                Target = rolls[^1].Target,
                Rolls = visualRolls,
                Variant = NextVariant(previous?.Variant ?? -1, System.Random.Shared.Next(previous == null ? 3 : 2))
            };
            if (previous != null) playback.RemappedObservers.UnionWith(previous.RemappedObservers);
            _playbacks[creature.m_idSelf] = playback;
        }

        public void Cancel(uint creature)
        {
            if (_playbacks.TryGetValue(creature, out var playback)) playback.Cancelled = true;
        }

        public void CompleteOffHand(CNWSCreature creature, int firstAttack)
        {
            if (!_playbacks.TryGetValue(creature.m_idSelf, out var playback) || playback.Cancelled) return;
            var round = creature.m_pcCombatRound;
            if (round.m_nCurrentAttack <= firstAttack) { playback.Cancelled = true; return; }
            playback.Rolls[1] = Roll.Read(round.GetAttack(firstAttack));
            playback.EndAttack = round.m_nCurrentAttack;
            playback.Group = round.GetAttack(round.m_nCurrentAttack - 1).m_nAttackGroup;
        }

        public bool IsPlaying(CNWSObject obj) =>
            TryGetPlayback(obj, out var playback) &&
            (Clock.TickCount64 - playback.Started < playback.Duration ||
             playback.SentStages.Any(sent => sent.Value < playback.Rolls.Length * 2 - 1));

        internal bool TryGetPlayback(CNWSObject obj, out Playback playback)
        {
            if (!_playbacks.TryGetValue(obj.m_idSelf, out playback) || playback.Cancelled)
                return false;
            // The engine returns to ready when its damage phase ends, before our second
            // visual hand. Permit that pose only while the original attack action remains
            // active. Movement, casting, cancellation and target changes still interrupt.
            if (obj.m_nAnimation != Attack &&
                !(obj.m_nAnimation is Ready or 0 && HasQueuedAttack(obj, playback.Target))) return false;
            var creature = obj.AsNWSCreature();
            var round = creature?.m_pcCombatRound;
            if (round == null || creature.m_oidAttackTarget != playback.Target ||
                round.m_nCurrentAttack != playback.EndAttack ||
                round.GetAttack(playback.EndAttack - 1).m_nAttackGroup != playback.Group)
                return false;
            return true;
        }

        internal int ObserverStage(Playback playback, uint playerId)
        {
            var now = Clock.TickCount64;
            if (!playback.SentStages.TryGetValue(playerId, out var sent))
                return now - playback.Started < playback.Duration ? 0 : playback.Rolls.Length * 2 - 1;
            var next = AdvanceStage(sent, now - playback.SentAt[playerId], playback.SwingLength, playback.Rolls.Length);
            // A second swing is only publishable once that hand has actually resolved.
            return next == 2 && playback.Rolls[1] == null ? sent : next;
        }

        public bool NeedsAnimationUpdate(CNWSObject obj, uint playerId) =>
            TryGetPlayback(obj, out var playback) &&
            (!playback.SentStages.TryGetValue(playerId, out var sent) || sent != ObserverStage(playback, playerId));

        [NWNEventHandler(ScriptName.OnModuleHeartbeat)]
        public void ClearInactive()
        {
            foreach (var pair in _playbacks.ToArray())
                if (Clock.TickCount64 - pair.Value.Started > 30000 || !GetIsObjectValid(pair.Key))
                    _playbacks.Remove(pair.Key);
        }

        public uint ComputeUpdate(void* message, void* player, void* obj, void* last, int playerObject, nint original)
        {
            var updates = ((delegate* unmanaged<void*, void*, void*, void*, int, uint>)original)(message, player, obj, last, playerObject);
            var profile = FrameProfiler.EnterManaged();
            try
            {
                var nativeObject = CNWSObject.FromPointer(obj);
                var playerId = CNWSPlayer.FromPointer(player).m_nPlayerID;
                if (NeedsAnimationUpdate(nativeObject, playerId))
                    updates |= AnimationUpdate;
                if (_playbacks.TryGetValue(nativeObject.m_idSelf, out var playback) &&
                    playback.RemappedObservers.Contains(playerId) && !TryGetPlayback(nativeObject, out _))
                    updates |= AnimationReplacementUpdate;
            }
            catch (Exception ex) { Log.WriteError(ex, "Could not refresh a weapon attack animation"); }
            finally { FrameProfiler.ExitManaged(FrameMetric.ObjectUpdateHook, profile); }
            return updates;
        }

        public void WriteUpdate(void* message, void* player, void* obj, void* last, uint updates, uint appearance, nint original)
        {
            var profile = FrameProfiler.EnterManaged();
            try { WriteObjectUpdate(message, player, obj, last, updates, appearance, original); }
            finally { FrameProfiler.ExitManaged(FrameMetric.ObjectUpdateHook, profile); }
        }

        private void WriteObjectUpdate(void* message, void* player, void* obj, void* last, uint updates, uint appearance, nint originalFunction)
        {
            var trampoline = (delegate* unmanaged<void*, void*, void*, void*, uint, uint, void>)originalFunction;
            // Packet serialization is engine work; keep it out of managed time.
            void original(void* message, void* player, void* obj, void* last, uint updates, uint appearance)
            {
                var native = FrameProfiler.Start();
                trampoline(message, player, obj, last, updates, appearance);
                FrameProfiler.ExcludeFromManaged(native);
            }

            // Keep exceptions inside managed code; the native call must run exactly once.
            Playback playback = null;
            var stage = 0;
            var playerId = CNWSPlayer.FromPointer(player).m_nPlayerID;
            var nativeObject = CNWSObject.FromPointer(obj);
            try
            {
                if ((updates & (AnimationUpdate | AnimationReplacementUpdate)) != 0 &&
                    TryGetPlayback(nativeObject, out var active))
                {
                    playback = active;
                    stage = ObserverStage(playback, playerId);
                }
            }
            catch (Exception ex)
            {
                playback = null;
                Log.WriteError(ex, "Could not prepare a weapon attack animation");
            }
            if (playback == null)
            {
                if (_playbacks.TryGetValue(nativeObject.m_idSelf, out var previous) &&
                    previous.RemappedObservers.Contains(playerId) && !TryGetPlayback(nativeObject, out _))
                    updates |= AnimationReplacementUpdate;
                original(message, player, obj, last, updates, appearance);
                if ((updates & AnimationReplacementUpdate) != 0) previous?.RemappedObservers.Remove(playerId);
                return;
            }
            // A native ready-pose update must not restart or shorten a swing already
            // playing on the client. Only emit an animation when its visual stage changes.
            if (playback.SentStages.TryGetValue(playerId, out var sentStage) && sentStage == stage)
                updates &= ~AnimationUpdate;
            if ((updates & (AnimationUpdate | AnimationReplacementUpdate)) == 0)
            {
                original(message, player, obj, last, updates, appearance);
                return;
            }
            var wrote = false;
            try
            {
                var creature = CNWSObject.FromPointer(obj).AsNWSCreature();
                var roll = stage % 2 == 0 ? playback.Rolls[stage / 2] : null;
                WithSwingVariant(creature, roll == null ? -1 : playback.Variant, () =>
                {
                    WithProjectedAttack(creature, roll, playback.SwingLength, () =>
                    {
                        wrote = true;
                        // Replacement names are serialized before the attack in this packet.
                        original(message, player, obj, last, updates | AnimationReplacementUpdate, appearance);
                    });
                });
                if ((updates & AnimationUpdate) != 0)
                {
                    playback.SentAt[playerId] = Clock.TickCount64;
                    playback.SentStages[playerId] = stage;
                }
                if (roll == null) playback.RemappedObservers.Remove(playerId);
                else playback.RemappedObservers.Add(playerId);
            }
            catch (Exception ex)
            {
                Log.WriteError(ex, "Could not write a weapon attack animation");
                if (!wrote) original(message, player, obj, last, updates, appearance);
            }
        }
    }
}
