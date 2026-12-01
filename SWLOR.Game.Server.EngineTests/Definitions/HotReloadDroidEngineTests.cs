using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    /// <summary>
    /// What the droid event, despawn, spawn, restore and inventory parts keep and rebuild across hot reloads (MaintainabilityRefactorCharacterCompanionsSplit.md, "What a hot
    /// reload must recheck"). The scenario spans generations of the build, so it keeps its state on the module and runs in phases, one per
    /// generation like <see cref="HotReloadPlayersEngineTests"/>: the first run summons a droid for a kept owner; every run, in the build it ran in,
    /// checks that
    /// <list type="bullet">
    /// <item>exactly one <see cref="DroidEventService"/> handler is registered for each of the thirteen events it listens to, and exactly one
    /// <see cref="DroidDespawnService"/> handler for each of the four it listens to, each bound to this build's instance;</item>
    /// <item>the droid summoned before the reload is still the owner's droid, and the code of this build acts on it: after the first reload the
    /// droid is killed and the death handler of this build clears the summon, then a new droid is summoned; after the second reload that droid is
    /// dismissed and the despawn code of this build removes it and keeps the saved record;</item>
    /// <item>a droid summoned in this build is spawned by this build's <see cref="DroidSpawnService"/> and restored by its
    /// <see cref="DroidRestoreService"/>: both are types of the same build as the event part whose handlers are checked, and the droid comes back
    /// with the equipped ring and the carried item saved on its controller;</item>
    /// <item>exactly one <see cref="DroidInventoryService"/> handler is registered for each of the six inventory events (acquire, lose, equip,
    /// unequip, and the two that save a finished equipment change), each bound to this build's instance; the droid summoned before the reload still
    /// wears and carries its saved items, and an item given to it after the reload is stored, saved and made undroppable by this build's part,
    /// then taken back, made droppable and removed from the saved record by the same part.</item>
    /// </list>
    /// Reload is off in the normal engine sweep, so there the scenario skips; it runs with <c>scripts/run-hot-reload-check.sh
    /// --engine-filter HotReloadPlayers --reloads 2</c>.
    /// </summary>
    public sealed class HotReloadDroidEngineTests
    {
        private const string Prefix = "SWLOR_HRD_";
        private const int ReloadsToVerify = 2;
        private const string SavedName = "HotReloadDroidRecord";
        private const string DroidObjectVariable = "ACTIVE_DROID";
        private const string EquippedName = "Reload Equipped Ring";
        private const string CarriedName = "Reload Carried Ring";

        // One per loaded build: a run whose token differs from the module's is the first run of a new generation.
        private static readonly string GenerationToken = Guid.NewGuid().ToString("N");

        private static readonly string[] EventScripts =
        {
            ScriptName.OnDroidAssociateUsed, ScriptName.OnAppearanceEdit, ScriptName.OnDroidAttacked, ScriptName.OnDroidBlocked,
            ScriptName.OnDroidConversation, ScriptName.OnDroidDamaged, ScriptName.OnDroidDisturbed, ScriptName.OnDroidHeartbeat,
            ScriptName.OnDroidRest, ScriptName.OnDroidRoundEnd, ScriptName.OnDroidSpawn, ScriptName.OnDroidSpellCast,
            ScriptName.OnDroidUserDefined
        };

        private static readonly string[] DespawnScripts =
        {
            ScriptName.OnModuleExit, ScriptName.OnSpaceEnter, ScriptName.OnAssociateRemoveBefore, ScriptName.OnDroidDeath
        };

        private static readonly string[] InventoryScripts =
        {
            ScriptName.OnModuleAcquire, ScriptName.OnModuleUnacquire, ScriptName.OnSWLORItemEquipValidBefore,
            ScriptName.OnItemUnequipBefore, ScriptName.OnItemEquipValidateAfter, ScriptName.OnItemUnequipAfter
        };

        public HotReloadDroidEngineTests(IDroidService droids, IDroidEventService droidEvents, IDroidDespawnService droidDespawns,
            IDroidSpawnService droidSpawns, IDroidRestoreService droidRestores, IDroidInventoryService droidInventories)
        {
            Droids = droids;
            DroidEvents = droidEvents;
            DroidDespawns = droidDespawns;
            DroidSpawns = droidSpawns;
            DroidRestores = droidRestores;
            DroidInventories = droidInventories;
        }

        private IDroidService Droids { get; }
        private IDroidEventService DroidEvents { get; }
        private IDroidDespawnService DroidDespawns { get; }
        private IDroidSpawnService DroidSpawns { get; }
        private IDroidRestoreService DroidRestores { get; }
        private IDroidInventoryService DroidInventories { get; }

        [EngineTest("A droid summoned before a hot reload still dies and despawns through the parts of the new build", Category = "HotReloadPlayers", TimeoutSeconds = 240f)]
        public async Task DroidSurvivesReloads(EngineTestContext ctx)
        {
            if (Environment.GetEnvironmentVariable("SWLOR_HOT_RELOAD")?.Trim().ToLowerInvariant() is not ("true" or "1" or "yes"))
                ctx.Skip("Hot reload is off; run scripts/run-hot-reload-check.sh --engine-filter HotReloadPlayers --reloads 2.");

            var module = GetModule();
            if (GetLocalInt(module, Prefix + "PREPARED") == 0)
            {
                await PrepareAsync(ctx);
                ctx.SetResultDetail($"prepared owner {GetLocalObject(module, Prefix + "OWNER")} with droid {GetLocalObject(module, Prefix + "DROID")}: reload the server {ReloadsToVerify} times to verify");
                return;
            }

            if (GetLocalString(module, Prefix + "TOKEN") == GenerationToken)
                ctx.Skip("No reload since the last phase of this scenario ran.");

            // Any failure past this point must not leave the kept player, arena and module state behind for later runs; a skip above keeps them.
            try
            {
                var owner = GetLocalObject(module, Prefix + "OWNER");
                var controller = GetLocalObject(module, Prefix + "CONTROLLER");
                var droid = GetLocalObject(module, Prefix + "DROID");
                ctx.Assert(GetIsObjectValid(owner), "the kept owner still exists");
                ctx.Assert(GetIsObjectValid(controller), "the kept controller still exists");
                AssertHandlers(ctx);
                AssertParts(ctx);
                ctx.Assert(GetIsObjectValid(droid) && Droids.IsDroid(droid), "the droid summoned before the reload still exists");
                ctx.AssertEqual(droid, Droids.GetDroid(owner), "the droid summoned before the reload is still the owner's droid");
                ctx.AssertEqual(controller, Droids.GetControllerItem(droid), "the droid still reads its controller");
                await VerifyInventory(ctx, owner, controller, droid);

                var verified = GetLocalInt(module, Prefix + "VERIFIED") + 1;
                if (verified < ReloadsToVerify)
                {
                    await VerifyDeath(ctx, owner, controller, droid);
                    droid = await SpawnAsync(ctx, owner, controller);
                    ctx.Untrack(droid);
                    SetLocalObject(module, Prefix + "DROID", droid);
                }
                else
                {
                    await VerifyDismissal(ctx, owner, controller, droid);
                }

                SetLocalString(module, Prefix + "TOKEN", GenerationToken);
                SetLocalInt(module, Prefix + "VERIFIED", verified);
                ctx.SetResultDetail($"verified after reload {verified} of {ReloadsToVerify}");
                if (verified >= ReloadsToVerify)
                    Release(ctx);
            }
            catch
            {
                Release(ctx);
                throw;
            }

            await ctx.WaitFrameAsync();
        }

        private async Task PrepareAsync(EngineTestContext ctx)
        {
            var module = GetModule();
            var fixture = await PlayerAbilityFixture.CreateAsync(ctx);
            var owner = fixture.Creature;
            var controller = OBJECT_INVALID;
            var droid = OBJECT_INVALID;
            try
            {
                controller = await CreateController(ctx, owner);
                await SeedSavedItems(ctx, owner, controller);
                droid = await SpawnAsync(ctx, owner, controller);
                AssertHandlers(ctx);
            }
            catch
            {
                // A failed prepare keeps nothing across reloads: the player goes offline here, the context still tracks the player and
                // the droid and cleans them up, and the arena is not retained.
                fixture.Dispose();
                throw;
            }

            // Only a prepare that succeeded keeps the player, the droid and the arena for the next generation.
            ctx.Untrack(owner);
            ctx.Untrack(droid);
            fixture.KeepAcrossReloads();
            SetLocalInt(module, EngineTest.KeepArenaVariable, 1);

            SetLocalObject(module, Prefix + "OWNER", owner);
            SetLocalObject(module, Prefix + "CONTROLLER", controller);
            SetLocalObject(module, Prefix + "DROID", droid);
            SetLocalInt(module, Prefix + "CLIENT", (int)fixture.ClientId);
            SetLocalInt(module, Prefix + "WAS_PLAYER", fixture.WasPlayer);
            SetLocalString(module, Prefix + "TOKEN", GenerationToken);
            SetLocalInt(module, Prefix + "VERIFIED", 0);
            SetLocalInt(module, Prefix + "PREPARED", 1);
        }

        private void AssertHandlers(EngineTestContext ctx)
        {
            foreach (var script in EventScripts)
                AssertOneHandler(ctx, script, nameof(DroidEventService), DroidEvents);
            foreach (var script in DespawnScripts)
                AssertOneHandler(ctx, script, nameof(DroidDespawnService), DroidDespawns);
            foreach (var script in InventoryScripts)
                AssertOneHandler(ctx, script, nameof(DroidInventoryService), DroidInventories);
        }

        /// <summary>The spawn and restore parts are types of this build, the one whose event handlers are registered and bound.</summary>
        private void AssertParts(EngineTestContext ctx)
        {
            ctx.Assert(DroidSpawns.GetType().Assembly == DroidEvents.GetType().Assembly, "the spawn part is a type of this build");
            ctx.Assert(DroidRestores.GetType().Assembly == DroidEvents.GetType().Assembly, "the restore part is a type of this build");
            ctx.Assert(DroidInventories.GetType().Assembly == DroidEvents.GetType().Assembly, "the inventory part is a type of this build");
        }

        private static void AssertOneHandler(EngineTestContext ctx, string script, string service, object instance)
        {
            var own = ServerManager.Scripts.GetActionScripts(script)
                .Where(entry => entry.Name.Contains(service))
                .ToList();
            ctx.AssertEqual(1, own.Count, $"exactly one {service} handler is registered for {script}");
            ctx.Assert(ReferenceEquals(own[0].Action.Target, instance), $"the {script} handler of {service} is bound to this build's instance");
        }

        /// <summary>
        /// The droid summoned before the reload still wears its saved ring and carries the other, and an item given to it now goes through the
        /// handlers of this build: the acquire handler stores it (undroppable, saved on the controller) and the lose handler releases it again.
        /// </summary>
        private async Task VerifyInventory(EngineTestContext ctx, uint owner, uint controller, uint droid)
        {
            ctx.AssertEqual(EquippedName, GetName(GetItemInSlot(InventorySlot.RightRing, droid)), "the droid still wears its saved ring");
            ctx.AssertEqual(1, CountItems(droid, CarriedName), "the droid still carries its saved item once");
            var carriedBefore = Droids.LoadConstructedDroid(controller).Inventory.Count;
            var gift = OBJECT_INVALID;
            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                gift = CreateItemOnObject("sardine_ball", owner);
                ctx.Assert(GetIsObjectValid(gift), "the gift fixture exists");
                ctx.Assert(ItemPlugin.MoveTo(gift, droid), "the gift reaches the droid");
            });
            await ctx.WaitUntilAsync(() => !GetDroppableFlag(gift), 5f, "the inventory part of this build to store the gift");
            ctx.AssertEqual(carriedBefore + 1, Droids.LoadConstructedDroid(controller).Inventory.Count, "the inventory part of this build saved the gift on the controller");
            await ctx.ExecuteInCreatureContextAsync(droid, () => ctx.Assert(ItemPlugin.MoveTo(gift, owner), "the gift goes back to the owner"));
            await ctx.WaitUntilAsync(() => GetDroppableFlag(gift), 5f, "the inventory part of this build to release the gift");
            ctx.AssertEqual(carriedBefore, Droids.LoadConstructedDroid(controller).Inventory.Count, "the inventory part of this build removed the gift from the saved record");
            ctx.AssertEqual(EquippedName, GetName(GetItemInSlot(InventorySlot.RightRing, droid)), "the saved equipment is unchanged by the gift");
            DestroyObject(gift);
            await ctx.WaitFrameAsync();
        }

        /// <summary>The death handler of this build clears the summon of a droid summoned before the reload, and the saved record stays.</summary>
        private async Task VerifyDeath(EngineTestContext ctx, uint owner, uint controller, uint droid)
        {
            await ctx.ExecuteInCreatureContextAsync(droid, () => ApplyEffectToObject(DurationType.Instant, EffectDeath(), droid));
            await ctx.WaitUntilAsync(() => !GetIsObjectValid(Droids.GetDroid(owner)), 5f, "the death handler of this build to clear the droid's summon");
            ctx.Assert(!GetIsObjectValid(GetLocalObject(owner, DroidObjectVariable)), "the owner no longer holds the dead droid");
            ctx.Assert(!GetIsObjectValid(GetLocalObject(droid, "ACTIVE_DROID_ITEM")), "the dead droid no longer links to its controller");
            ctx.AssertEqual(SavedName, Droids.LoadConstructedDroid(controller).Name, "the controller keeps the droid's saved record");
            if (GetIsObjectValid(droid))
                DestroyObject(droid);
            await ctx.WaitFrameAsync();
        }

        /// <summary>The despawn code of this build removes a droid summoned before the reload and keeps the saved record.</summary>
        private async Task VerifyDismissal(EngineTestContext ctx, uint owner, uint controller, uint droid)
        {
            await ctx.ExecuteInCreatureContextAsync(owner, DroidDespawns.RemoveAssociate);
            await ctx.WaitUntilAsync(() => !GetIsObjectValid(droid), 5f, "the despawn code of this build to dismiss the droid");
            ctx.Assert(!GetIsObjectValid(Droids.GetDroid(owner)), "the owner no longer has a droid");
            ctx.Assert(!GetIsObjectValid(Droids.GetControllerItem(droid)), "the dismissed droid no longer links to its controller");
            ctx.AssertEqual(SavedName, Droids.LoadConstructedDroid(controller).Name, "the controller keeps the droid's saved record");
        }

        private async Task<uint> SpawnAsync(EngineTestContext ctx, uint owner, uint controller)
        {
            var droid = OBJECT_INVALID;
            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                DroidSpawns.SpawnDroid(owner, controller);
                droid = Droids.GetDroid(owner);
                ctx.Assert(GetIsObjectValid(droid), "the droid spawned");
                ctx.Track(droid);
                ctx.AssertEqual(EquippedName, GetName(GetItemInSlot(InventorySlot.RightRing, droid)), "the restore part equipped the saved ring");
                ctx.AssertEqual(1, CountItems(droid, CarriedName), "the restore part gave the droid its saved carried item");
                ctx.AssertEqual(0, CountItems(droid, EquippedName), "the equipped ring is not also carried");
                ctx.AssertEqual(SavedName, Droids.LoadConstructedDroid(controller).Name, "the restore part kept the saved record");
            });
            await ctx.DelaySecondsAsync(0.5f);
            return droid;
        }

        private static int CountItems(uint droid, string name)
        {
            var count = 0;
            for (var item = GetFirstItemInInventory(droid); GetIsObjectValid(item); item = GetNextItemInInventory(droid))
                if (GetName(item) == name)
                    count++;
            return count;
        }

        /// <summary>Saves the distinctive record name, an equipped ring and a carried ring on the controller, so every summon has something to restore.</summary>
        private async Task SeedSavedItems(EngineTestContext ctx, uint owner, uint controller)
        {
            var saved = Droids.LoadConstructedDroid(controller);
            saved.Name = SavedName;
            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                var equipped = CreateItemOnObject("advent_ring", owner);
                ctx.Assert(GetIsObjectValid(equipped), "the equipped ring fixture exists");
                PrepareRing(equipped);
                SetName(equipped, EquippedName);
                saved.EquippedItems[InventorySlot.RightRing] = ObjectPlugin.Serialize(equipped);
                DestroyObject(equipped);
                var carried = CreateItemOnObject("advent_ring", owner);
                ctx.Assert(GetIsObjectValid(carried), "the carried ring fixture exists");
                PrepareRing(carried);
                SetName(carried, CarriedName);
                saved.Inventory["reload-carried"] = ObjectPlugin.Serialize(carried);
                DestroyObject(carried);
                Droids.SaveConstructedDroid(controller, saved);
            });
            await ctx.WaitFrameAsync();
        }

        /// <summary>Clears the ring's properties and limits it to droids, so a droid can wear it.</summary>
        private static void PrepareRing(uint ring)
        {
            var properties = new List<SWLOR.NWN.API.Engine.ItemProperty>();
            for (var property = GetFirstItemProperty(ring); GetIsItemPropertyValid(property); property = GetNextItemProperty(ring))
                properties.Add(property);
            foreach (var property in properties)
                RemoveItemProperty(ring, property);
            AddItemProperty(DurationType.Permanent, ItemPropertyLimitUseByRace(RacialType.Droid), ring);
        }

        private static async Task<uint> CreateController(EngineTestContext ctx, uint owner)
        {
            var controller = OBJECT_INVALID;
            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                controller = CreateItemOnObject(DroidService.DroidControlItemResref, owner);
                ctx.Assert(GetIsObjectValid(controller), "the controller exists");
                foreach (var stat in new[] { DroidStatSubType.MGT, DroidStatSubType.PER, DroidStatSubType.VIT,
                             DroidStatSubType.WIL, DroidStatSubType.AGI, DroidStatSubType.SOC })
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DroidStat, (int)stat, 20), controller);
                AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.HP, 200), controller);
            });
            await ctx.WaitFrameAsync();
            return controller;
        }

        /// <summary>The last phase, or a failed one: takes the kept owner offline and lets the runner destroy the arena and what the context tracks.</summary>
        private void Release(EngineTestContext ctx)
        {
            var module = GetModule();
            var owner = GetLocalObject(module, Prefix + "OWNER");
            using (PlayerAbilityFixture.Reattach(owner, (uint)GetLocalInt(module, Prefix + "CLIENT"), GetLocalInt(module, Prefix + "WAS_PLAYER")))
            {
            }

            ctx.Track(owner);
            var droid = GetLocalObject(module, Prefix + "DROID");
            if (GetIsObjectValid(droid))
            {
                ctx.Untrack(droid);
                ctx.Track(droid);
            }

            foreach (var name in new[] { "OWNER", "CONTROLLER", "DROID" })
                DeleteLocalObject(module, Prefix + name);
            DeleteLocalString(module, Prefix + "TOKEN");
            foreach (var name in new[] { "CLIENT", "WAS_PLAYER", "VERIFIED", "PREPARED" })
                DeleteLocalInt(module, Prefix + name);
            DeleteLocalInt(module, EngineTest.KeepArenaVariable);
        }
    }
}
