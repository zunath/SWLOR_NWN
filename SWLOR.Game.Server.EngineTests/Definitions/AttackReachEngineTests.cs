using System.Collections.Generic;
using System.Threading.Tasks;
using NWN.Native.API;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.NWN.API.NWScript.Enum;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using SWLOR.Game.Server.Composition;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// The native attack action's "can't reach target" branch runs when an attacker that is out of
    /// range has not moved since its last attempt to close in. A rooted attacker records that
    /// position on its first attempt, then waits behind the move it queued, so the branch runs
    /// when the attacker is ordered to attack again. A mobile attacker chasing its target must
    /// never take the branch.
    /// </summary>
    public static class AttackReachEngineTests
    {
        private const string ActorResref = "nw_bandit001";
        private const string VibroknifeResref = "nw_wswdg001";
        private const string RifleResref = "b_rifle";
        private const int TemporaryHP = 1000;
        // Within melee reach behind the attacker, off its path to the target.
        private const float MeleeDecoyNorth = -1.2f;
        private const float MeleeTargetNorth = 12f;
        // Beyond any ranged weapon's maximum attack range.
        private const float RangedTargetNorth = 100f;

        [EngineTest("A rooted melee attacker ordered again at a target it cannot reach switches to an enemy within reach", Category = "AttackReach", TimeoutSeconds = 60f)]
        public static async Task RootedMeleeAttackerSwitchesToReachableEnemy(EngineTestContext ctx)
        {
            var arena = await QuietArena.CreateAsync(ctx);
            var attacker = arena.Spawn(ActorResref, 0f, 90f);
            var decoy = arena.Spawn(ActorResref, MeleeDecoyNorth, 270f);
            var target = arena.Spawn(ActorResref, MeleeTargetNorth, 270f);
            Prepare(ctx, attacker, decoy, target);

            await ctx.WaitFrameAsync();
            await ctx.EquipItemAsync(attacker, VibroknifeResref, InventorySlot.RightHand);
            await SeeDecoyAsync(ctx, attacker, target, decoy);

            await OrderAttackAgainAsync(ctx, attacker, target, decoy);
            await WaitOrFailAsync(ctx,
                () => GetAttackTarget(attacker) == decoy,
                10f,
                "the rooted attacker to give up on the target it cannot reach and attack the enemy beside it",
                () => Describe(attacker, target, decoy));
        }

        [EngineTest("A rooted ranged attacker ordered again at a target it cannot reach alternates its reposition side", Category = "AttackReach", TimeoutSeconds = 60f)]
        public static async Task RootedRangedAttackerAlternatesRepositionSide(EngineTestContext ctx)
        {
            var arena = await QuietArena.CreateAsync(ctx);
            var attacker = arena.Spawn(ActorResref, 0f, 90f);
            var target = arena.Spawn(ActorResref, RangedTargetNorth, 270f);
            Prepare(ctx, attacker, target);

            await ctx.WaitFrameAsync();
            await ctx.EquipItemAsync(attacker, RifleResref, InventorySlot.RightHand);

            await OrderAttackAgainAsync(ctx, attacker, target, OBJECT_INVALID);
            await WaitOrFailAsync(ctx,
                () => TryGetRepositionDirection(attacker, out _),
                10f,
                "the rooted ranged attacker to pick a reposition side after failing to close in",
                () => Describe(attacker, target, OBJECT_INVALID));

            TryGetRepositionDirection(attacker, out var firstSide);
            AssignCommand(attacker, () => { ClearAllActions(); ActionAttack(target); });
            await WaitOrFailAsync(ctx,
                () => TryGetRepositionDirection(attacker, out var side) && side != firstSide,
                10f,
                "the rooted ranged attacker to try the other side when ordered again",
                () => Describe(attacker, target, OBJECT_INVALID));
        }

        [EngineTest("A mobile melee attacker chasing its target keeps that target", Category = "AttackReach", TimeoutSeconds = 60f)]
        public static async Task MobileMeleeAttackerKeepsItsTarget(EngineTestContext ctx)
        {
            var arena = await QuietArena.CreateAsync(ctx);
            var attacker = arena.Spawn(ActorResref, 0f, 90f);
            var decoy = arena.Spawn(ActorResref, MeleeDecoyNorth, 270f);
            var target = arena.Spawn(ActorResref, MeleeTargetNorth, 270f);
            Prepare(ctx, attacker, decoy, target);

            await ctx.WaitFrameAsync();
            await ctx.EquipItemAsync(attacker, VibroknifeResref, InventorySlot.RightHand);
            // With the decoy perceived, a wrong trip into the can't-reach branch would switch to it.
            await SeeDecoyAsync(ctx, attacker, target, decoy);
            Unroot(attacker);

            AssignCommand(attacker, () => { ClearAllActions(); ActionAttack(target); });
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (!(GetAttackTarget(attacker) == target && GameServices.CombatActivity.HasRecentAttackActivity(attacker, 3f)))
            {
                ctx.Assert(GetAttackTarget(attacker) != decoy,
                    $"the moving attacker switched away from the target it was closing in on. {Describe(attacker, target, decoy)}");
                if (DateTime.UtcNow >= deadline)
                    ctx.Fail($"Timed out after 30s waiting for the attacker to reach and swing at its target. {Describe(attacker, target, decoy)}");
                await ctx.DelaySecondsAsync(0.25f);
            }
        }

        /// <summary>
        /// Every creature is rooted, durable, and runs at the VeryLow AI level so heartbeat and
        /// combat-round AI never issue their own attacks. The attacker joins the Hostile faction,
        /// which makes the Defender-faction creatures its enemies.
        /// </summary>
        private static void Prepare(EngineTestContext ctx, uint attacker, params uint[] enemies)
        {
            ctx.MakeHostile(attacker);
            foreach (var creature in new List<uint>(enemies) { attacker })
            {
                SetAILevel(creature, AILevel.VeryLow);
                ApplyEffectToObject(DurationType.Temporary, EffectTemporaryHitpoints(TemporaryHP), creature, 3600f);
                ApplyEffectToObject(DurationType.Temporary, TagEffect(EffectCutsceneImmobilize(), RootTag), creature, 3600f);
            }
        }

        private const string RootTag = "ATTACK_REACH_ROOT";

        private static void Unroot(uint creature)
        {
            for (var effect = GetFirstEffect(creature); GetIsEffectValid(effect); effect = GetNextEffect(creature))
            {
                if (GetEffectTag(effect) == RootTag)
                    RemoveEffect(creature, effect);
            }
        }

        /// <summary>
        /// A new combat target is chosen from the enemies the attacker perceives, and perception only
        /// updates above the VeryLow AI level in an area without players. Raises the attacker's AI
        /// level until it sees the decoy, then lowers it again.
        /// </summary>
        private static async Task SeeDecoyAsync(EngineTestContext ctx, uint attacker, uint target, uint decoy)
        {
            SetAILevel(attacker, AILevel.High);
            await WaitOrFailAsync(ctx,
                () => GetObjectSeen(decoy, attacker),
                15f,
                "the attacker to see the enemy beside it",
                () => Describe(attacker, target, decoy));
            SetAILevel(attacker, AILevel.VeryLow);
        }

        /// <summary>
        /// Orders the attack, waits until the attacker has recorded where it tried to close in from,
        /// then orders the same attack again from that unchanged position.
        /// </summary>
        private static async Task OrderAttackAgainAsync(EngineTestContext ctx, uint attacker, uint target, uint decoy)
        {
            AssignCommand(attacker, () => { ClearAllActions(); ActionAttack(target); });
            await WaitOrFailAsync(ctx,
                () => HasRecordedAttackPosition(attacker),
                10f,
                "the attacker to record the position it tried to close in from",
                () => Describe(attacker, target, decoy));
            AssignCommand(attacker, () => { ClearAllActions(); ActionAttack(target); });
        }

        private static bool HasRecordedAttackPosition(uint attacker)
        {
            var last = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(attacker).m_vLastAttackPosition;
            return last.x != 0f || last.y != 0f || last.z != 0f;
        }

        private static bool TryGetRepositionDirection(uint attacker, out float direction)
        {
            // The side each ranged attacker circles to is kept by the container's attack movement part (the static
            // OnAIActionAttackObject field before the attack action was converted), read as CombatInternals reads its parts.
            var movement = (ICombatAttackMovementService)CompositionRoot.ServerHost.Provider.GetService(typeof(ICombatAttackMovementService));
            return movement.RangedRepositionDirections.TryGetValue(attacker, out direction);
        }

        private static string Describe(uint attacker, uint target, uint decoy)
        {
            var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(attacker);
            var position = native.m_vPosition;
            var lastAttempt = native.m_vLastAttackPosition;
            var attackTarget = GetAttackTarget(attacker);
            var targetLabel = !GetIsObjectValid(attackTarget) ? "none"
                : attackTarget == target ? "target"
                : attackTarget == decoy ? "decoy"
                : GetName(attackTarget);
            return $"attacker action {GetCurrentAction(attacker)}, attacking {targetLabel}, " +
                   $"distance to target {GetDistanceBetween(attacker, target):0.00}m, " +
                   $"position ({position.x:0.000}, {position.y:0.000}, {position.z:0.000}), " +
                   $"last attack position ({lastAttempt.x:0.000}, {lastAttempt.y:0.000}, {lastAttempt.z:0.000})";
        }

        private static async Task WaitOrFailAsync(EngineTestContext ctx, Func<bool> condition, float timeoutSeconds,
            string description, Func<string> describeState)
        {
            var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
            while (!condition())
            {
                if (DateTime.UtcNow >= deadline)
                    ctx.Fail($"Timed out after {timeoutSeconds}s waiting for {description}. {describeState()}");
                await ctx.DelaySecondsAsync(0.25f);
            }
        }
    }
}
