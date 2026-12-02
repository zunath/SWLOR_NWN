using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// The appearance fit port across hot reloads (MaintainabilityRefactorHotReload.md). The scenario spans generations of the
    /// build, so it keeps its state on the module and runs in phases, one per generation like <see cref="HotReloadPlayersEngineTests"/>:
    /// the first run leaves a headless player online wearing a power glove pair and records the fit transforms of the pair and of a
    /// pistol held in its place; every later run, in the build it ran in, checks that
    /// <list type="bullet">
    /// <item>the <see cref="IAppearanceFits"/> the three holders (the tint map apply, power glove equipment and performance animation
    /// services) take is one <see cref="AppearanceFits"/> instance of this build's assembly, built with this build's container;</item>
    /// <item>the worn pair still shows the transforms it had, a refresh through this build's tint map apply service (which runs the
    /// power glove, horn and weapon hand fits through the port) leaves them unchanged, and a pistol swapped in takes the same
    /// weapon hand move as before the reload.</item>
    /// </list>
    /// Reload is off in the normal engine sweep, so there the scenario skips; it runs with <c>scripts/run-hot-reload-check.sh
    /// --engine-filter HotReloadPlayers --reloads 2</c>.
    /// </summary>
    public sealed class HotReloadAppearanceFitsEngineTests
    {
        private const string Prefix = "SWLOR_HRG_";
        private const int ReloadsToVerify = 2;
        private const ObjectVisualTransformDataScopeType FitScope =
            (ObjectVisualTransformDataScopeType)ObjectVisualTransformDataScopeItemType.ItemPart2;

        // One per loaded build: a run whose token differs from the module's is the first run of a new generation.
        private static readonly string GenerationToken = Guid.NewGuid().ToString("N");

        [EngineTest("The appearance fit port is bound again in each build and a worn power glove pair and a held pistol keep their fit after a hot reload",
            Category = "HotReloadPlayers", TimeoutSeconds = 180f)]
        public async Task GlovePairAndPistolKeepTheirFit(EngineTestContext ctx)
        {
            if (Environment.GetEnvironmentVariable("SWLOR_HOT_RELOAD")?.Trim().ToLowerInvariant() is not ("true" or "1" or "yes"))
                ctx.Skip("Hot reload is off; run scripts/run-hot-reload-check.sh --engine-filter HotReloadPlayers --reloads 2.");

            var module = GetModule();
            if (GetLocalInt(module, Prefix + "PREPARED") == 0)
            {
                await PrepareAsync(ctx);
                ctx.SetResultDetail($"prepared {GetLocalObject(module, Prefix + "BODY")} (pair {GetLocalString(module, Prefix + "PAIR")}; pistol {GetLocalString(module, Prefix + "PISTOL")}): reload the server {ReloadsToVerify} times to verify");
                return;
            }

            if (GetLocalString(module, Prefix + "TOKEN") == GenerationToken)
                ctx.Skip("No reload since the last phase of this scenario ran.");

            VerifyBinding(ctx);
            var body = GetLocalObject(module, Prefix + "BODY");
            ctx.Assert(GetIsObjectValid(body) && GetIsPC(body), "the kept player is still online");
            var expectedPair = GetLocalString(module, Prefix + "PAIR");
            var expectedPistol = GetLocalString(module, Prefix + "PISTOL");
            ctx.AssertEqual(expectedPair, ReadPair(body), "the worn pair kept its fit transforms across the reload");

            await ctx.ExecuteInCreatureContextAsync(body, () => GameServices.TintMapApply.ApplyCurrentColors(body));
            await ctx.WaitFrameAsync();
            ctx.AssertEqual(expectedPair, ReadPair(body), "this build's colour refresh (the three fits through the port) leaves the pair unchanged");

            var pistol = await SwapToPistolAsync(ctx, body);
            ctx.AssertEqual(expectedPistol, ReadPistol(pistol), "a pistol held after the reload takes the same weapon hand move");
            await SwapToPairAsync(ctx, body);
            ctx.AssertEqual(expectedPair, ReadPair(body), "the pair seated again after the swap shows the same fit transforms");

            var verified = GetLocalInt(module, Prefix + "VERIFIED") + 1;
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", verified);
            ctx.SetResultDetail($"verified after reload {verified} of {ReloadsToVerify}: fit port bound once to this build and held by the 3 holders, pair {expectedPair}, pistol {expectedPistol}");
            if (verified >= ReloadsToVerify)
                Release(ctx);

            await ctx.WaitFrameAsync();
        }

        private static async Task PrepareAsync(EngineTestContext ctx)
        {
            var module = GetModule();
            var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var body = fixture.Creature;
            await ctx.WaitFrameAsync();

            await SwapToPairAsync(ctx, body);
            var pair = ReadPair(body);
            var pistol = await SwapToPistolAsync(ctx, body);
            var pistolState = ReadPistol(pistol);
            await SwapToPairAsync(ctx, body);
            ctx.AssertEqual(pair, ReadPair(body), "the pair keeps its fit transforms after a pistol was held in its place");

            ctx.Untrack(body);
            fixture.KeepAcrossReloads();
            SetLocalInt(module, EngineTest.KeepArenaVariable, 1);
            SetLocalObject(module, Prefix + "BODY", body);
            SetLocalInt(module, Prefix + "CLIENT", (int)fixture.ClientId);
            SetLocalInt(module, Prefix + "WAS_PLAYER", fixture.WasPlayer);
            SetLocalString(module, Prefix + "PAIR", pair);
            SetLocalString(module, Prefix + "PISTOL", pistolState);
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", 0);
            SetLocalInt(module, Prefix + "PREPARED", 1);
        }

        /// <summary>The port instance this build's container builds, held by the three services that take it by constructor.</summary>
        private static void VerifyBinding(EngineTestContext ctx)
        {
            object? shared = null;
            foreach (var (name, holder) in new (string, object)[]
                     {
                         ("TintMapApplyService", GameServices.TintMapApply),
                         ("PowerGloveEquipmentService", GameServices.PowerGloveEquipment),
                         ("PerformanceAnimationService", GameServices.PerformanceAnimation)
                     })
            {
                var field = holder.GetType().GetField("_fits", BindingFlags.Instance | BindingFlags.NonPublic);
                ctx.Assert(field != null, $"{name} keeps the port in a field");
                var fits = field!.GetValue(holder);
                ctx.Assert(fits is IAppearanceFits, $"{name} holds the fit port");
                ctx.AssertEqual(typeof(AppearanceFits), fits!.GetType(), $"{name} holds the fit content class");
                ctx.AssertEqual(typeof(GameServices).Assembly, fits.GetType().Assembly, $"{name} holds this build's fit content");
                shared ??= fits;
                ctx.Assert(ReferenceEquals(shared, fits), $"{name} holds the one instance the other holders hold");
            }
        }

        private static async Task SwapToPairAsync(EngineTestContext ctx, uint body)
        {
            var right = GetItemInSlot(InventorySlot.RightHand, body);
            if (GetIsObjectValid(right) && GetBaseItemType(right) == BaseItem.PowerGlove)
            {
                await ctx.WaitUntilAsync(() => PowerGloveEquipment.IsActivePair(body), 6f, "the worn pair to be active");
                return;
            }

            if (GetIsObjectValid(right))
            {
                await ctx.ExecuteInCreatureContextAsync(body, () => ActionUnequipItem(right));
                await ctx.WaitUntilAsync(() => GetItemInSlot(InventorySlot.RightHand, body) != right, 6f, "the held item to leave the hand");
            }

            var glove = GetLocalObject(GetModule(), Prefix + "GLOVE");
            if (GetIsObjectValid(glove) && GetItemPossessor(glove) == body)
                await PowerGlovePairEngineTests.EquipExisting(ctx, body, glove, InventorySlot.RightHand);
            else
            {
                glove = await PowerGlovePairEngineTests.EquipMain(ctx, body);
                SetLocalObject(GetModule(), Prefix + "GLOVE", glove);
            }

            await PowerGlovePairEngineTests.WaitForPair(ctx, body, glove);
            await ctx.ExecuteInCreatureContextAsync(body, () => GameServices.TintMapApply.ApplyCurrentColors(body));
            await ctx.WaitFrameAsync();
        }

        private static async Task<uint> SwapToPistolAsync(EngineTestContext ctx, uint body)
        {
            var glove = GetItemInSlot(InventorySlot.RightHand, body);
            if (GetIsObjectValid(glove) && GetBaseItemType(glove) == BaseItem.PowerGlove)
            {
                var companion = GetItemInSlot(InventorySlot.LeftHand, body);
                await ctx.ExecuteInCreatureContextAsync(body, () => ActionUnequipItem(glove));
                await PowerGlovePairEngineTests.WaitForRemovedPair(ctx, body, glove, companion);
            }

            var pistol = GetLocalObject(GetModule(), Prefix + "PISTOL_ITEM");
            if (GetIsObjectValid(pistol) && GetItemPossessor(pistol) == body)
                await PowerGlovePairEngineTests.EquipExisting(ctx, body, pistol, InventorySlot.RightHand);
            else
            {
                pistol = await ctx.EquipItemAsync(body, "b_pistol", InventorySlot.RightHand);
                SetLocalObject(GetModule(), Prefix + "PISTOL_ITEM", pistol);
            }

            await ctx.ExecuteInCreatureContextAsync(body, () => GameServices.TintMapApply.ApplyCurrentColors(body));
            await ctx.WaitFrameAsync();
            var held = GetItemInSlot(InventorySlot.RightHand, body);
            ctx.AssertEqual(pistol, held, "the pistol is held in the main hand");
            return held;
        }

        private static string ReadPair(uint body)
        {
            var main = GetItemInSlot(InventorySlot.RightHand, body);
            var companion = GetItemInSlot(InventorySlot.LeftHand, body);
            return $"main[{ReadItem(main)}] companion[{ReadItem(companion)}]";
        }

        private static string ReadPistol(uint pistol) => $"pistol[{ReadItem(pistol)}]";

        private static string ReadItem(uint item) => string.Join(" ", new[]
            {
                ObjectVisualTransformDataScopeType.Base, FitScope
            }.SelectMany(scope => new[]
            {
                ObjectVisualTransform.Scale, ObjectVisualTransform.TranslateX, ObjectVisualTransform.TranslateY,
                ObjectVisualTransform.TranslateZ, ObjectVisualTransform.RotateX, ObjectVisualTransform.RotateY, ObjectVisualTransform.RotateZ
            }.Select(transform => GetObjectVisualTransform(item, transform, nScope: scope).ToString("0.0000"))));

        /// <summary>The last phase: takes the player offline and lets the runner destroy the arena again.</summary>
        private static void Release(EngineTestContext ctx)
        {
            var module = GetModule();
            var body = GetLocalObject(module, Prefix + "BODY");
            using (PlayerAbilityFixture.Reattach(body, (uint)GetLocalInt(module, Prefix + "CLIENT"), GetLocalInt(module, Prefix + "WAS_PLAYER")))
            {
            }

            ctx.Track(body);
            DeleteLocalObject(module, Prefix + "BODY");
            DeleteLocalObject(module, Prefix + "GLOVE");
            DeleteLocalObject(module, Prefix + "PISTOL_ITEM");
            foreach (var name in new[] { "CLIENT", "WAS_PLAYER", "VERIFIED", "PREPARED" })
                DeleteLocalInt(module, Prefix + name);
            foreach (var name in new[] { "TOKEN", "PAIR", "PISTOL" })
                DeleteLocalString(module, Prefix + name);
            DeleteLocalInt(module, EngineTest.KeepArenaVariable);
        }
    }
}
