using System;
using System.Reflection;
using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.DroidService;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;
using SWLOR.Game.Server.Domain.Companions;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// A droid the player dismisses puts its controller on cooldown. A droid the server puts away does not.
    /// </summary>
    public static class DroidDismissalCooldownEngineTests
    {
        [EngineTest("Entering space puts the droid away without a controller cooldown", Category = "DroidCooldown", TimeoutSeconds = 60f)]
        public static async Task SpaceEntryLeavesNoCooldown(EngineTestContext ctx)
        {
            using var player = await PlayerAbilityFixture.CreateAsync(ctx, 4f);
            var owner = player.Creature;
            var droid = await Spawn(ctx, owner);

            await ctx.ExecuteInCreatureContextAsync(owner, () => ExecuteScript(ScriptName.OnSpaceEnter, owner));
            await ctx.WaitUntilAsync(() => !GetIsObjectValid(droid), 5f, "the droid to be put away on space entry");

            ctx.Assert(!GetIsObjectValid(Droid.GetDroid(owner)), "The player has no active droid after entering space");
            ctx.Assert(!IsOnCooldown(owner), "Entering space does not put the droid controller on cooldown");
        }

        [EngineTest("Logging out after the restart warning leaves no controller cooldown", Category = "DroidCooldown", TimeoutSeconds = 60f)]
        public static async Task LogoutAfterRestartWarningLeavesNoCooldown(EngineTestContext ctx)
        {
            using var player = await PlayerAbilityFixture.CreateAsync(ctx, 4f);
            var owner = player.Creature;
            var droid = await Spawn(ctx, owner);

            var savedWarning = GetRestartWarning();
            var now = DateTime.UtcNow;
            ServerRestart.RecordReminder(now, now.AddMinutes(30));
            try
            {
                await ctx.ExecuteInCreatureContextAsync(owner, () => DroidDespawn.DespawnForLogout(owner));
                await ctx.WaitUntilAsync(() => !GetIsObjectValid(droid), 5f, "the droid to be put away on logout");
            }
            finally
            {
                SetRestartWarning(savedWarning);
            }

            ctx.Assert(!IsOnCooldown(owner), "Logging out after the restart warning does not put the droid controller on cooldown");
        }

        [EngineTest("A planned restart booting the player leaves no controller cooldown", Category = "DroidCooldown", TimeoutSeconds = 60f)]
        public static async Task PlannedRestartLeavesNoCooldown(EngineTestContext ctx)
        {
            using var player = await PlayerAbilityFixture.CreateAsync(ctx, 4f);
            var owner = player.Creature;
            var droid = await Spawn(ctx, owner);

            SetRestarting(true);
            try
            {
                await ctx.ExecuteInCreatureContextAsync(owner, () => DroidDespawn.DespawnForLogout(owner));
                await ctx.WaitUntilAsync(() => !GetIsObjectValid(droid), 5f, "the droid to be put away by the restart");
            }
            finally
            {
                SetRestarting(false);
            }

            ctx.Assert(!IsOnCooldown(owner), "A planned restart does not put the droid controller on cooldown");
        }

        [EngineTest("A plain logout puts the controller on cooldown", Category = "DroidCooldown", TimeoutSeconds = 60f)]
        public static async Task PlainLogoutAppliesCooldown(EngineTestContext ctx)
        {
            using var player = await PlayerAbilityFixture.CreateAsync(ctx, 4f);
            var owner = player.Creature;
            var droid = await Spawn(ctx, owner);

            // Start from no warning (the real reminder may have armed one), then send a reminder hours before the restart, which is not the warning.
            var savedWarning = GetRestartWarning();
            SetRestartWarning(DateTime.MinValue);
            var now = DateTime.UtcNow;
            ServerRestart.RecordReminder(now, now.AddHours(5));
            try
            {
                await ctx.ExecuteInCreatureContextAsync(owner, () => DroidDespawn.DespawnForLogout(owner));
                await ctx.WaitUntilAsync(() => !GetIsObjectValid(droid), 5f, "the droid to be put away on logout");
            }
            finally
            {
                SetRestartWarning(savedWarning);
            }

            ctx.Assert(IsOnCooldown(owner), "Relogging away from a restart puts the droid controller on cooldown");
        }

        [EngineTest("Dismissing the droid from the party puts the controller on cooldown", Category = "DroidCooldown", TimeoutSeconds = 60f)]
        public static async Task PlayerDismissalAppliesCooldown(EngineTestContext ctx)
        {
            using var player = await PlayerAbilityFixture.CreateAsync(ctx, 4f);
            var owner = player.Creature;
            var droid = await Spawn(ctx, owner);

            await ctx.ExecuteInCreatureContextAsync(owner, () => RemoveHenchman(owner, droid));
            await ctx.WaitUntilAsync(() => !GetIsObjectValid(droid), 5f, "the droid to be dismissed");

            ctx.Assert(IsOnCooldown(owner), "A dismissal the player chose puts the droid controller on cooldown");
        }

        private static bool IsOnCooldown(uint owner) => Recast.IsOnRecastDelay(owner, RecastGroup.DroidController).Item1;

        private static void SetRestarting(bool restarting) =>
            typeof(ServerRestart)
                .GetProperty(nameof(ServerRestart.IsRestarting), BindingFlags.Static | BindingFlags.Public)!
                .GetSetMethod(true)!
                .Invoke(null, new object[] { restarting });

        private static FieldInfo RestartWarningField =>
            typeof(ServerRestart).GetField("_warnedRestartUtc", BindingFlags.Static | BindingFlags.NonPublic)!;

        private static DateTime GetRestartWarning() => (DateTime)RestartWarningField.GetValue(null)!;

        private static void SetRestartWarning(DateTime warnedRestartUtc) => RestartWarningField.SetValue(null, warnedRestartUtc);

        private static async Task<uint> Spawn(EngineTestContext ctx, uint owner)
        {
            ctx.Assert(!IsOnCooldown(owner), "The fixture starts with the droid controller off cooldown");

            var controller = OBJECT_INVALID;
            var droid = OBJECT_INVALID;
            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                controller = CreateItemOnObject(DroidService.DroidControlItemResref, owner);
                ctx.Assert(GetIsObjectValid(controller), "The controller exists");
                foreach (var stat in new[] { DroidStatSubType.MGT, DroidStatSubType.PER, DroidStatSubType.VIT,
                             DroidStatSubType.WIL, DroidStatSubType.AGI, DroidStatSubType.SOC })
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DroidStat, (int)stat, 20), controller);
                AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.HP, 200), controller);
            });
            await ctx.WaitFrameAsync();

            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                DroidSpawn.SpawnDroid(owner, controller);
                droid = Droid.GetDroid(owner);
                ctx.Track(droid);
            });
            ctx.Assert(GetIsObjectValid(droid), "The droid spawned");
            await ctx.DelaySecondsAsync(0.5f);
            return droid;
        }
    }
}
