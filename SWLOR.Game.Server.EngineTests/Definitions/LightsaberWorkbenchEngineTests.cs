using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Economy;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.EngineTests.Definitions
{
    public static class LightsaberWorkbenchEngineTests
    {
        [EngineTest("Workbench selection survives close and reset without removing inventory inputs", Category = "LightsaberWorkbench")]
        public static async Task SelectionDoesNotConsumeInputs(EngineTestContext ctx)
        {
            var owner = ctx.SpawnCreature("civilian");
            var recipient = ctx.SpawnCreature("civilian");
            uint selectedKit = OBJECT_INVALID;
            LightsaberWorkbenchViewModel selectedModel = null;
            await ctx.WaitFrameAsync();
            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                var kit = CreateKit(owner);
                var token = CreateItemOnObject("wpn_sub_token", owner);
                var model = Bind(owner);
                ctx.Assert((bool)Call(model, "SelectEnhancement", 0, kit), "An owned valid kit is selected");
                ctx.Assert(!(bool)Call(model, "SelectEnhancement", 1, kit), "One physical kit cannot fill two slots");
                Set(model, "_submissionItem", token);
                Set(model, "_submissionId", GetObjectUUID(token));
                ctx.Assert((bool)Call(model, "ValidateSelectedInputs"), "Both inputs are valid before construction");
                model.OnWindowClosed()();
                ctx.AssertEqual(owner, GetItemPossessor(kit), "Closing retains the kit");
                ctx.AssertEqual(owner, GetItemPossessor(token), "Closing retains the submission token");
                ctx.Assert((bool)Call(model, "SelectEnhancement", 0, kit), "Kit can be selected again");
                Call(model, "Initialize", new object[] { null });
                ctx.AssertEqual(owner, GetItemPossessor(kit), "Reset without close retains the kit");
                ctx.AssertEqual(owner, GetItemPossessor(token), "Reset without close retains the token");
                var restored = ObjectPlugin.Deserialize(ObjectPlugin.Serialize(owner));
                ctx.Track(restored);
                ctx.AssertEqual(ItemInventory.GetInventoryItemCount(owner), ItemInventory.GetInventoryItemCount(restored), "A character snapshot retains every selected input");
                Call(model, "SelectEnhancement", 0, kit);
                selectedKit = kit;
                selectedModel = model;
                ActionGiveItem(kit, recipient);
            });
            await ctx.WaitUntilAsync(() => GetItemPossessor(selectedKit) == recipient, 3f, "the selected kit to transfer to another creature");
            ctx.Assert(!(bool)Call(selectedModel, "ValidateSelectedInputs"), "Traded or moved inputs cannot be used");
        }

        [EngineTest("Workbench failed output transfer preserves inputs and successful retry consumes them once", Category = "LightsaberWorkbench")]
        public static async Task ConstructionConsumesOnlyAfterAcquisition(EngineTestContext ctx)
        {
            var owner = ctx.SpawnCreature("civilian");
            uint usedKit = OBJECT_INVALID;
            uint usedToken = OBJECT_INVALID;
            await ctx.WaitFrameAsync();
            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                var playerId = GetObjectUUID(owner);
                var player = new Player(playerId);
                player.Currencies[CurrencyType.KyberToken] = 1;
                DB.Set(player);
                try
                {
                    // Both production base item types cap stacks at one. Check that the real
                    // inputs survive failure and are destroyed only after successful construction.
                    var kit = CreateKit(owner);
                    var token = CreateItemOnObject("wpn_sub_token", owner);
                    usedKit = kit;
                    usedToken = token;
                    var model = Bind(owner);
                    ctx.Assert((bool)Call(model, "SelectEnhancement", 0, kit), "Construction selects a valid enhancement");
                    Set(model, "_submissionItem", token);
                    Set(model, "_submissionId", GetObjectUUID(token));
                    var repository = global::NWN.Native.API.NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(owner).AsNWSCreature().m_pcItemRepository;
                    var width = repository.m_nWidth;
                    var height = repository.m_nHeight;
                    var boundary = repository.m_nBoundary;
                    var scalable = repository.m_bScalable;
                    try
                    {
                        repository.m_nWidth = 0;
                        repository.m_nHeight = 0;
                        repository.m_nBoundary = 0;
                        repository.m_bScalable = 0;
                        Call(model, "ConstructSaber");
                        ctx.AssertEqual(1, Currency.GetCurrency(owner, CurrencyType.KyberToken), "A failed transfer keeps currency");
                        ctx.AssertEqual(owner, GetItemPossessor(kit), "A failed transfer keeps the enhancement");
                        ctx.AssertEqual(owner, GetItemPossessor(token), "A failed transfer keeps the submission token");
                        ctx.AssertEqual(1, GetItemStackSize(kit), "Failed transfer preserves the entire enhancement stack");
                        ctx.AssertEqual(1, GetItemStackSize(token), "Failed transfer preserves the entire token stack");
                    }
                    finally
                    {
                        repository.m_nWidth = width;
                        repository.m_nHeight = height;
                        repository.m_nBoundary = boundary;
                        repository.m_bScalable = scalable;
                    }
                    Call(model, "ConstructSaber");
                    ctx.AssertEqual(0, Currency.GetCurrency(owner, CurrencyType.KyberToken), "Successful retry consumes one Kyber Token");
                    ctx.AssertEqual(OBJECT_INVALID, ((uint[])Get(model, "_enhancementItems"))[0], "Consumed enhancement selection is cleared");
                    ctx.AssertEqual(OBJECT_INVALID, (uint)Get(model, "_submissionItem"), "Consumed submission selection is cleared");
                    var count = ItemInventory.GetInventoryItemCount(owner);
                    Call(model, "ConstructSaber");
                    ctx.AssertEqual(count, ItemInventory.GetInventoryItemCount(owner), "Retry without currency cannot create a second saber");
                }
                finally { DB.Delete<Player>(playerId); }
            });
            await ctx.WaitFrameAsync();
            ctx.Assert(!GetIsObjectValid(usedKit), "Successful construction consumes exactly one enhancement");
            ctx.Assert(!GetIsObjectValid(usedToken), "Successful construction consumes exactly one submission token");
            var sabers = 0;
            for (var item = GetFirstItemInInventory(owner); GetIsObjectValid(item); item = GetNextItemInInventory(owner))
                if (GetResRef(item) == LightsaberWorkbenchService.LightsaberResref) sabers++;
            ctx.AssertEqual(1, sabers, "Exactly one constructed saber is retained in the inventory");
        }

        [EngineTest("Workbench carries a submission token's crafted DMG and elemental damage type onto the saber", Category = "LightsaberWorkbench")]
        public static async Task SubmissionTokenTransfersCraftedDamage(EngineTestContext ctx)
        {
            var owner = ctx.SpawnCreature("civilian");
            await ctx.WaitFrameAsync();
            await ctx.ExecuteInCreatureContextAsync(owner, () =>
            {
                var playerId = GetObjectUUID(owner);
                var player = new Player(playerId);
                player.Currencies[CurrencyType.KyberToken] = 1;
                DB.Set(player);
                try
                {
                    // Mirrors the reported token: crafted DMG 5 Electrical, Accuracy 12, and
                    // Stamina 7 on top of the blueprint's dagger delay and skill scaffolding.
                    var token = CreateItemOnObject(LightsaberWorkbenchService.WeaponSubmissionTokenTag, owner);
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.DMG, -1, 5), token);
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.WeaponDamageType, (int)CombatDamageType.Electrical), token);
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.Accuracy, -1, 12), token);
                    AddItemProperty(DurationType.Permanent, ItemPropertyCustom(ItemPropertyType.Stamina, -1, 7), token);

                    var model = Bind(owner);
                    Set(model, "_submissionItem", token);
                    Set(model, "_submissionId", GetObjectUUID(token));
                    Call(model, "ConstructSaber");

                    uint saber = OBJECT_INVALID;
                    for (var item = GetFirstItemInInventory(owner); GetIsObjectValid(item); item = GetNextItemInInventory(owner))
                        if (GetResRef(item) == LightsaberWorkbenchService.LightsaberResref) saber = item;
                    ctx.Assert(GetIsObjectValid(saber), "The saber is constructed");

                    var properties = new List<ItemProperty>();
                    for (var ip = GetFirstItemProperty(saber); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(saber))
                        properties.Add(ip);
                    int Total(ItemPropertyType type) => properties.Where(ip => GetItemPropertyType(ip) == type).Sum(GetItemPropertyCostTableValue);
                    var damageTypes = properties.Where(ip => GetItemPropertyType(ip) == ItemPropertyType.WeaponDamageType).ToList();
                    var delays = properties.Where(ip => GetItemPropertyType(ip) == ItemPropertyType.Delay).ToList();
                    var skills = properties.Where(ip => GetItemPropertyType(ip) == ItemPropertyType.RequiresSkill).ToList();

                    ctx.AssertEqual(10, Total(ItemPropertyType.DMG), "Token DMG adds to the saber's tier 1 DMG of 5");
                    ctx.AssertEqual(1, properties.Count(ip => GetItemPropertyType(ip) == ItemPropertyType.DMG), "DMG merges into one property");
                    ctx.AssertEqual(1, damageTypes.Count, "The saber carries one damage type");
                    ctx.AssertEqual((int)CombatDamageType.Electrical, GetItemPropertySubType(damageTypes[0]), "The token's Electrical damage type carries over");
                    ctx.AssertEqual(12, Total(ItemPropertyType.Accuracy), "Token Accuracy carries over");
                    ctx.AssertEqual(7, Total(ItemPropertyType.Stamina), "Token Stamina carries over");
                    ctx.AssertEqual(1, delays.Count, "The token's dagger delay is not added");
                    ctx.AssertEqual(24, GetItemPropertyCostTableValue(delays[0]), "The saber keeps its own 240 delay");
                    ctx.AssertEqual(1, skills.Count, "The token's skill requirement is not added");
                    ctx.AssertEqual(0, GetItemPropertyCostTableValue(skills[0]), "The saber keeps its own tier 1 skill requirement");
                }
                finally { DB.Delete<Player>(playerId); }
            });
        }

        [EngineTest("Workbench custom model and color survive delivery", Category = "LightsaberWorkbench")]
        public static async Task CustomAppearanceSurvivesDelivery(EngineTestContext ctx)
        {
            var owner = ctx.SpawnCreature("civilian");
            await ctx.WaitFrameAsync();
            var storage = GetObjectByTag("TEMP_ITEM_STORAGE");
            ctx.Assert(GetIsObjectValid(storage), "Assembly storage exists");
            var modify = typeof(LightsaberWorkbenchViewModel).GetMethod("ModifyWeaponPart", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (var type in new[] { SWLOR.NWN.API.NWScript.Enum.Item.BaseItem.Lightsaber, SWLOR.NWN.API.NWScript.Enum.Item.BaseItem.Saberstaff })
            {
                var resref = type == SWLOR.NWN.API.NWScript.Enum.Item.BaseItem.Lightsaber ? "ls_custom" : "ss_custom";
                foreach (var slot in new[] { SWLOR.NWN.API.NWScript.Enum.Item.AppearanceWeapon.Bottom, SWLOR.NWN.API.NWScript.Enum.Item.AppearanceWeapon.Top })
                {
                    var values = slot == SWLOR.NWN.API.NWScript.Enum.Item.AppearanceWeapon.Bottom
                        ? LightsaberWorkbench.GetHilts(type).Select(h => h.PartValue)
                        : new[] { false, true }
                            .SelectMany(curved => LightsaberWorkbench.GetBladeColors(type, curved)
                                .Select(c => LightsaberWorkbench.GetTopValue(c, type, curved)))
                            .Distinct();
                    foreach (var value in values)
                    {
                        await ctx.ExecuteInCreatureContextAsync(owner, () =>
                        {
                            var item = CreateItemOnObject(resref, storage);
                            ctx.Assert(GetIsObjectValid(item), "The module can create the output blueprint " + resref);
                            ctx.Track(item);
                            item = (uint)modify.Invoke(null, new object[] { item, slot, value });
                            ctx.Assert(GetIsObjectValid(item), $"{resref} {slot} {value} was applied");
                            var delivered = CopyItem(item, owner, true);
                            ctx.Track(delivered);
                            ctx.Assert(GetIsObjectValid(delivered), "Finished weapon was delivered");
                            ctx.AssertEqual(value / 10, GetItemAppearance(delivered, SWLOR.NWN.API.NWScript.Enum.Item.ItemAppearanceType.WeaponModel, (int)slot), $"{resref} {slot} model survives delivery for {value}");
                            ctx.AssertEqual(value % 10, GetItemAppearance(delivered, SWLOR.NWN.API.NWScript.Enum.Item.ItemAppearanceType.WeaponColor, (int)slot), $"{resref} {slot} color survives delivery for {value}");
                            DestroyObject(item);
                            DestroyObject(delivered);
                        });
                        await ctx.WaitFrameAsync();
                    }
                }
            }
        }

        private static uint CreateKit(uint owner)
        {
            return CreateItemOnObject("wen_acc1", owner);
        }

        private static LightsaberWorkbenchViewModel Bind(uint owner)
        {
            var model = new LightsaberWorkbenchViewModel();
            typeof(GuiViewModelBase<LightsaberWorkbenchViewModel, GuiPayloadBase>)
                .GetProperty("Player", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(model, owner);
            Call(model, "Initialize", new object[] { null });
            return model;
        }

        private static object Call(LightsaberWorkbenchViewModel model, string method, params object[] args) =>
            typeof(LightsaberWorkbenchViewModel).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(model, args);
        private static object Get(LightsaberWorkbenchViewModel model, string field) =>
            typeof(LightsaberWorkbenchViewModel).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(model);
        private static void Set(LightsaberWorkbenchViewModel model, string field, object value) =>
            typeof(LightsaberWorkbenchViewModel).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(model, value);
    }
}
