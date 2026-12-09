using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NWN.Native.API;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using AppearanceType = SWLOR.NWN.API.NWScript.Enum.AppearanceType;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using ItemAppearanceType = SWLOR.NWN.API.NWScript.Enum.Item.ItemAppearanceType;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// The armor appearance service and static tables across hot reloads (MaintainabilityRefactorHotReload.md). The scenario spans
    /// generations of the build, so it keeps its state on the module and runs in phases, one per generation like
    /// <see cref="HotReloadPlayersEngineTests"/>: the first run leaves a headless player online wearing armor with a neck and a robe
    /// and a helmet; every later run, in the build it ran in, checks that
    /// <list type="bullet">
    /// <item>the container's <see cref="IItemAppearanceRefreshService"/> is this build's <see cref="ItemAppearanceRefreshService"/> and
    /// the three holders (the wardrobe, power glove and twin pistol equipment services) hold that same instance;</item>
    /// <item><see cref="ArmorAppearanceCatalog"/> and <see cref="ArmorPartAppearance"/> belong to this build and answer as they did
    /// before (their tables are rebuilt with each build);</item>
    /// <item>the worn armor and helmet kept their look (every part, every dye, the neck projection the engine serializes), and this
    /// build's refresh through the service leaves them unchanged.</item>
    /// </list>
    /// Reload is off in the normal engine sweep, so there the scenario skips; it runs with <c>scripts/run-hot-reload-check.sh
    /// --engine-filter HotReloadPlayers --reloads 2</c>.
    /// </summary>
    public sealed class HotReloadItemAppearanceEngineTests
    {
        private const string Prefix = "SWLOR_HRA_";
        private const int ReloadsToVerify = 2;
        private const string HelmetResref = "advent_helmet";

        // One per loaded build: a run whose token differs from the module's is the first run of a new generation.
        private static readonly string GenerationToken = Guid.NewGuid().ToString("N");

        [EngineTest("The armor appearance service is bound again in each build and a worn armor and helmet keep their look after a hot reload",
            Category = "HotReloadPlayers", TimeoutSeconds = 120f)]
        public async Task ArmorAndHelmetKeepTheirLook(EngineTestContext ctx)
        {
            if (Environment.GetEnvironmentVariable("SWLOR_HOT_RELOAD")?.Trim().ToLowerInvariant() is not ("true" or "1" or "yes"))
                ctx.Skip("Hot reload is off; run scripts/run-hot-reload-check.sh --engine-filter HotReloadPlayers --reloads 2.");

            var module = GetModule();
            if (GetLocalInt(module, Prefix + "PREPARED") == 0)
            {
                await PrepareAsync(ctx);
                ctx.SetResultDetail($"prepared {GetLocalObject(module, Prefix + "BODY")} ({GetLocalString(module, Prefix + "LOOK")}): reload the server {ReloadsToVerify} times to verify");
                return;
            }

            if (GetLocalString(module, Prefix + "TOKEN") == GenerationToken)
                ctx.Skip("No reload since the last phase of this scenario ran.");

            VerifyBinding(ctx);
            VerifyTables(ctx);
            await VerifyLookAsync(ctx);
            var verified = GetLocalInt(module, Prefix + "VERIFIED") + 1;
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", verified);
            ctx.SetResultDetail($"verified after reload {verified} of {ReloadsToVerify}: service bound once to this build and held by the 3 holders, tables answer as before, armor and helmet unchanged ({GetLocalString(module, Prefix + "LOOK")})");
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
            var chest = GetItemInSlot(InventorySlot.Chest, body);
            ctx.Assert(GetIsObjectValid(chest), "the player wears armor");
            await ctx.EquipItemAsync(body, HelmetResref, InventorySlot.Head);
            var helmet = GetItemInSlot(InventorySlot.Head, body);
            ctx.Assert(GetIsObjectValid(helmet), "the player wears a helmet");

            await ctx.ExecuteInCreatureContextAsync(body, () =>
            {
                var definition = ArmorAppearanceCatalog.Definitions[GetAppearanceType(body)];
                var neck = NeckAppearance.GetAvailableStyles(body, definition.Neck).FirstOrDefault(style => style > 0);
                var robe = RobeAppearance.GetAvailableStyles(body, definition.Robe).FirstOrDefault(style => style > 1);
                ItemAppearanceRefreshService.Set(chest, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.Neck, neck);
                ItemAppearanceRefreshService.Set(chest, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.Robe, robe);
                ItemAppearanceRefreshService.Set(chest, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.Torso, 2);
                ItemAppearanceRefreshService.Set(chest, ItemAppearanceType.ArmorColor, (int)AppearanceArmorColor.Cloth1, 40);
                ItemAppearanceRefreshService.Set(helmet, ItemAppearanceType.SimpleModel, -1, 45);
                ItemAppearanceRefreshService.Set(helmet, ItemAppearanceType.ArmorColor, (int)AppearanceArmorColor.Cloth1, 5);
                EquippedItemAppearance.Refresh(body, chest);
                EquippedItemAppearance.Refresh(body, helmet);
            });
            await ctx.DelaySecondsAsync(1f);

            ctx.Untrack(body);
            fixture.KeepAcrossReloads();
            SetLocalInt(module, EngineTest.KeepArenaVariable, 1);
            SetLocalObject(module, Prefix + "BODY", body);
            SetLocalInt(module, Prefix + "CLIENT", (int)fixture.ClientId);
            SetLocalInt(module, Prefix + "WAS_PLAYER", fixture.WasPlayer);
            SetLocalString(module, Prefix + "LOOK", ReadLook(body));
            SetLocalString(module, Prefix + "TABLES", ReadTables(body));
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", 0);
            SetLocalInt(module, Prefix + "PREPARED", 1);
        }

        /// <summary>The service this build's container builds, and the three holders that take it by constructor.</summary>
        private static void VerifyBinding(EngineTestContext ctx)
        {
            var service = GameServices.ItemAppearanceRefresh;
            ctx.AssertEqual(typeof(ItemAppearanceRefreshService), service.GetType(), "the container builds this build's service class");
            ctx.AssertEqual(typeof(GameServices).Assembly, service.GetType().Assembly, "the service class is of this build's assembly");
            ctx.Assert(service is IEquippedItemAppearance, "the service answers Items' port");

            foreach (var (name, holder) in new (string, object)[]
                     {
                         ("WardrobeService", GameServices.Wardrobe),
                         ("PowerGloveEquipmentService", GameServices.PowerGloveEquipment),
                         ("TwinPistolEquipmentService", GameServices.TwinPistolEquipment)
                     })
            {
                var field = holder.GetType().GetField("_equippedItemAppearance", BindingFlags.Instance | BindingFlags.NonPublic);
                ctx.Assert(field != null, $"{name} keeps the port in a field");
                ctx.Assert(ReferenceEquals(field!.GetValue(holder), service), $"{name} holds this build's service instance");
            }
        }

        /// <summary>The static tables are this build's and answer as the build before's did.</summary>
        private static void VerifyTables(EngineTestContext ctx)
        {
            var body = GetLocalObject(GetModule(), Prefix + "BODY");
            ctx.AssertEqual(typeof(GameServices).Assembly, typeof(ArmorAppearanceCatalog).Assembly, "the armor catalog is of this build's assembly");
            ctx.AssertEqual(typeof(GameServices).Assembly, typeof(ArmorPartAppearanceService).Assembly, "the armor part table is of this build's assembly");
            ctx.AssertEqual(GetLocalString(GetModule(), Prefix + "TABLES"), ReadTables(body), "the catalog and the part table answer as before the reload");
        }

        private static async Task VerifyLookAsync(EngineTestContext ctx)
        {
            var module = GetModule();
            var body = GetLocalObject(module, Prefix + "BODY");
            ctx.Assert(GetIsObjectValid(body) && GetIsPC(body), "the kept player is still online");
            var expected = GetLocalString(module, Prefix + "LOOK");
            ctx.AssertEqual(expected, ReadLook(body), "the worn armor and helmet kept their look across the reload");

            var chest = GetItemInSlot(InventorySlot.Chest, body);
            var helmet = GetItemInSlot(InventorySlot.Head, body);
            await ctx.ExecuteInCreatureContextAsync(body, () =>
            {
                GameServices.ItemAppearanceRefresh.Refresh(body, chest);
                GameServices.ItemAppearanceRefresh.Refresh(body, helmet);
            });
            await ctx.DelaySecondsAsync(1f);
            ctx.AssertEqual(expected, ReadLook(body), "this build's refresh through the service leaves the look unchanged");
        }

        private static string ReadLook(uint body)
        {
            var chest = GetItemInSlot(InventorySlot.Chest, body);
            var helmet = GetItemInSlot(InventorySlot.Head, body);
            var parts = string.Join(",", Enumerable.Range(0, (int)AppearanceArmor.Num)
                .Select(part => GetItemAppearance(chest, ItemAppearanceType.ArmorModel, part)));
            var colors = string.Join(",", Enumerable.Range(0, 120)
                .Select(index => GetItemAppearance(chest, ItemAppearanceType.ArmorColor, index)));
            var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(chest).AsNWSItem();
            var neckProjection = NeckModelRenderer.GetItemProjection(native);
            return $"parts=[{parts}] colors=[{colors}] neckProjection={neckProjection} helmetModel={GetItemAppearance(helmet, ItemAppearanceType.SimpleModel, -1)} " +
                   $"helmetCloth1={GetItemAppearance(helmet, ItemAppearanceType.ArmorColor, (int)AppearanceArmorColor.Cloth1)}";
        }

        private static string ReadTables(uint body)
        {
            var definition = ArmorAppearanceCatalog.Definitions[GetAppearanceType(body)];
            var bodyModel = NeckAppearance.GetBodyModel(body, true);
            var catalog = string.Join(",", ArmorAppearanceCatalog.Definitions.Keys.Select(key => (int)key).OrderBy(key => key)) +
                          $"|torso={ArmorAppearanceCatalog.GetStyles(definition, AppearanceArmor.Torso).Length}|neck={definition.Neck.Length}|robe={definition.Robe.Length}";
            var unrenderable = ArmorPartAppearanceService.IsRenderable(bodyModel, AppearanceArmor.Torso, 2, _ => 0, model => model.EndsWith("chest002"));
            return $"{catalog}|body={bodyModel}|torso2Renderable={unrenderable}";
        }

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
            foreach (var name in new[] { "CLIENT", "WAS_PLAYER", "VERIFIED", "PREPARED" })
                DeleteLocalInt(module, Prefix + name);
            foreach (var name in new[] { "TOKEN", "LOOK", "TABLES" })
                DeleteLocalString(module, Prefix + name);
            DeleteLocalInt(module, EngineTest.KeepArenaVariable);
        }
    }
}
