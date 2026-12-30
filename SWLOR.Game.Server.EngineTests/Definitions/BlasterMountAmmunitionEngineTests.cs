using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using RacialType = SWLOR.NWN.API.NWScript.Enum.RacialType;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// The engine spends any ranged weapon whose base item it does not feed ammunition to, one per shot, so the
    /// astromech blaster mount (a stack of one) was gone after its first auto-attack. The mount must keep firing
    /// and stay in hand.
    /// </summary>
    public static class BlasterMountAmmunitionEngineTests
    {
        private const string ActorResref = "nw_bandit001";
        private const string BlasterMountResref = "am_w_blst_01";
        private const int TemporaryHP = 1000;
        private const float TargetNorth = 8f;
        private const int HitsRequired = 3;

        [EngineTest("An auto-attacking blaster mount keeps firing and stays in hand", Category = "BlasterMountAmmunition", TimeoutSeconds = 90f)]
        public static async Task AutoAttackingBlasterMountIsNeverSpent(EngineTestContext ctx)
        {
            var arena = await QuietArena.CreateAsync(ctx);
            var attacker = arena.Spawn(ActorResref, 0f, 90f);
            var target = arena.Spawn(ActorResref, TargetNorth, 270f);
            ctx.MakeHostile(attacker);
            foreach (var creature in new[] { attacker, target })
            {
                SetAILevel(creature, AILevel.VeryLow);
                ApplyEffectToObject(DurationType.Temporary, EffectTemporaryHitpoints(TemporaryHP), creature, 3600f);
                ApplyEffectToObject(DurationType.Temporary, EffectCutsceneImmobilize(), creature, 3600f);
            }

            // The mount is limited to the astromech race.
            CreaturePlugin.SetRacialType(attacker, RacialType.Astromech);
            await ctx.WaitFrameAsync();
            var mount = await ctx.EquipItemAsync(attacker, BlasterMountResref, InventorySlot.RightHand);

            AssignCommand(attacker, () => { ClearAllActions(); ActionAttack(target); });

            // Each drop in the target's hit points is one shot that landed. The first shot was the one that spent
            // the mount, so several shots in a row prove it keeps firing.
            var hits = 0;
            var lastHitPoints = GetCurrentHitPoints(target);
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (hits < HitsRequired)
            {
                ctx.Assert(GetIsObjectValid(mount) && GetItemInSlot(InventorySlot.RightHand, attacker) == mount,
                    $"the blaster mount left the attacker's hand after {hits} hit(s): " +
                    $"mount valid {GetIsObjectValid(mount)}, right hand '{GetResRef(GetItemInSlot(InventorySlot.RightHand, attacker))}'");
                ctx.Assert(GetItemStackSize(mount) == 1, $"the blaster mount's stack changed to {GetItemStackSize(mount)}");

                var hitPoints = GetCurrentHitPoints(target);
                if (hitPoints < lastHitPoints)
                    hits++;
                lastHitPoints = hitPoints;

                if (DateTime.UtcNow >= deadline)
                    ctx.Fail($"Timed out after 60s with {hits} of {HitsRequired} hits; attacker action {GetCurrentAction(attacker)}, " +
                             $"distance {GetDistanceBetween(attacker, target):0.00}m");
                await ctx.DelaySecondsAsync(0.25f);
            }
        }
    }
}
