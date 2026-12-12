#nullable enable
using System.Collections;
using System.Reflection;
using FluentAssertions;
using SWLOR.Game.Server.Service.FactionService;
using SWLOR.Game.Server.Service.TradeService;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.MigrationDefinition;
using SWLOR.Game.Server.Service.SpaceService;
using static SWLOR.Game.Server.Tests.Feature.SpaceItemFixtures;
using SWLOR.Game.Server.Service.FactionAgentService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The W11n review fixes: retried space item refunds, cursed items nested in bags, incursion credit for pilots who log
/// out, and pending incursion spoils that survive a disconnect before delivery.
/// </summary>
public class SpaceW11nReviewFixTests
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static string ReadSource(params string[] relativePath) =>
        File.ReadAllText(relativePath.Aggregate(Path.Combine(RepositoryRoot(), "SWLOR.Game.Server"), Path.Combine));

    // Refunds survive a retry

    [Test]
    public void Refund_IsPaidOncePerSourceKey_WhateverTheRetryOrder()
    {
        var player = new Player();
        LegacySpaceItemSweep.Pay(player, 750, Array.Empty<string>(), "InventoryItem:a#root").Should().BeTrue();
        player.MarketTill.Should().Be(750);
        player.RetiredSpaceRefunds.Should().Equal("InventoryItem:a#root");

        LegacySpaceItemSweep.Pay(player, 750, Array.Empty<string>(), "InventoryItem:a#root").Should().BeFalse("a rerun finds the key already paid");
        player.MarketTill.Should().Be(750);
        player.UpgradeNotices.Should().ContainSingle();

        LegacySpaceItemSweep.Pay(player, 200, Array.Empty<string>(), "InventoryItem:b#nested").Should().BeTrue();
        player.MarketTill.Should().Be(950, "a different stored item is a different refund");
    }

    [Test]
    public void ShipRefund_KeyedByTheShip_IsNotPaidTwiceWhenTheShipSaveFailedFirstTime()
    {
        var player = new Player();
        // First attempt: the owner is saved (credit and key together), then the run stops before the ship is saved.
        LegacySpaceItemSweep.Pay(player, 1500, new[] { "sd_republicstrik:10073" }, "PlayerShip:s1").Should().BeTrue();
        // Retry: the ship is still retired, so it converts and pays again.
        LegacySpaceItemSweep.Pay(player, 1500, new[] { "sd_republicstrik:10073" }, "PlayerShip:s1").Should().BeFalse();
        player.MarketTill.Should().Be(1500);

        var zero = new Player();
        LegacySpaceItemSweep.Pay(zero, 0, Array.Empty<string>(), "PlayerShip:s2").Should().BeTrue("the ship is recorded even when it earns nothing");
        zero.RetiredSpaceRefunds.Should().Contain("PlayerShip:s2");
    }

    [Test]
    public void TheSweep_PaysAndSavesOwnersBeforeConvertedRecordsAreSaved()
    {
        var pass = ReadSource("Feature", "MigrationDefinition", "StoredItemPasses.cs").Replace("\r\n", "\n");
        pass.IndexOf("beforeSave?.Invoke();").Should().BeGreaterThan(pass.IndexOf("Parallel.For"))
            .And.BeLessThan(pass.IndexOf("DB.Set(batch[index]);"), "refunds are written before the batch of records that held the items");

        var sweep = ReadSource("Feature", "MigrationDefinition", "StoredItemSweep.cs").Replace("\r\n", "\n");
        foreach (var record in new[] { "InventoryItem", "MarketItem", "WorldPropertyCategory" })
            sweep.Should().Contain($"nameof({record})", $"{record} refunds are keyed by their record");
        sweep.Should().Contain("space == null ? null : space.Flush");

        var apply = ReadSource("Feature", "MigrationDefinition", "LegacySpaceItemSweep.cs").Replace("\r\n", "\n");
        apply.IndexOf("Flush();").Should().BeLessThan(apply.IndexOf("DB.Delete<InventoryItem>(id);"), "the owner is paid before the module record is deleted");

        ReadSource("Feature", "MigrationDefinition", "ServerMigration", "_34_ConvertSpaceItems.cs")
            .Should().Contain("LegacySpaceItemSweep.Pay(owner, result.Items.Credits, result.Items.HullDesigns, shipKey)");
    }

    [Test]
    public void ConfigurationModuleInPropertyStorage_IsRefundedToThePropertyOwnerByKey()
    {
        var sweep = ReadSource("Feature", "MigrationDefinition", "StoredItemSweep.cs").Replace("\r\n", "\n");
        sweep.Should().Contain("space.QueueRefund(owner, sourceKey, credits);", "the removed module pays its owner");
        sweep.Should().Contain("var owner = LegacySpaceItemSweep.ForProperty(category.ParentPropertyId);");
        sweep.Should().Contain("$\"{nameof(WorldPropertyCategory)}:{category.Id}:{key}\"");

        LoadBlueprints();
        var removedWith = -1;
        var sweepRule = new LegacySpaceItemSweep();
        sweepRule.Migrate(Item("config_fig3"), _ => { }, "property:p1", "WorldPropertyCategory:c1:k1", rootConfiguration: credits => removedWith = credits);
        removedWith.Should().Be(750);
        sweepRule.QueueRefund("property:p1", "WorldPropertyCategory:c1:k1", removedWith);

        var owner = new Player();
        LegacySpaceItemSweep.Pay(owner, removedWith, Array.Empty<string>(), "WorldPropertyCategory:c1:k1#root").Should().BeTrue();
        LegacySpaceItemSweep.Pay(owner, removedWith, Array.Empty<string>(), "WorldPropertyCategory:c1:k1#root").Should().BeFalse("a rerun does not pay twice");
        owner.MarketTill.Should().Be(750);
    }

    // Cursed items nested in containers

    private static bool ContainsCursed(string data) =>
        (bool)Document.GetMethod("ContainsCursedItem", Members, null, new[] { typeof(string) }, null)!.Invoke(null, new object[] { data })!;

    private static object Cursed(object node)
    {
        var fields = (IList)NodeType.GetField("Fields")!.GetValue(node)!;
        var cursed = fields.Cast<object>().First(x => (string)x.GetType().GetProperty("Name")!.GetValue(x)! == "Cursed");
        cursed.GetType().GetField("Data")!.SetValue(cursed, BitConverter.GetBytes(1));
        return node;
    }

    private static object InBag(string bag, params object[] contents) =>
        ItemNode(bag, new[] { List("ItemList", contents) });

    [Test]
    public void CursedCheck_SeesAFlagOnTheItemItself_AndNestedAtAnyDepth()
    {
        ContainsCursed(Item("bag_sm")).Should().BeFalse();
        ContainsCursed(Encode(Cursed(ItemNode("bag_sm")), "UTI ")).Should().BeTrue("the item itself");

        var plain = ItemNode("min_laser_4", new[] { Scalar(2, "Repos_PosX", 0), Scalar(2, "Repos_Posy", 0) }, type: 0);
        ContainsCursed(Encode(InBag("bag_sm", plain), "UTI ")).Should().BeFalse();

        var bound = Cursed(ItemNode("min_laser_4", new[] { Scalar(2, "Repos_PosX", 0), Scalar(2, "Repos_Posy", 0) }, type: 0));
        ContainsCursed(Encode(InBag("bag_sm", bound), "UTI ")).Should().BeTrue("a bound item inside a bag");

        var deep = InBag("bag_sm", ItemNode("bag_sm", new[] { Scalar(2, "Repos_PosX", 0), Scalar(2, "Repos_Posy", 0) }, type: 0));
        ContainsCursed(Encode(deep, "UTI ")).Should().BeFalse();
        var nested = Cursed(ItemNode("min_laser_4", new[] { Scalar(2, "Repos_PosX", 0), Scalar(2, "Repos_Posy", 0) }, type: 0));
        var innerBag = InBag("bag_sm", nested);
        ((IList)NodeType.GetField("Fields")!.GetValue(innerBag)!).Count.Should().BeGreaterThan(0);
        ContainsCursed(Encode(InBag("bag_sm", innerBag), "UTI ")).Should().BeTrue("a bound item two bags deep");
    }

    [Test]
    public void ShipTransferChecks_UseTheNestedCheck_ForModulesAndStoredItems()
    {
        var source = ReadSource("Service", "ShipTransfer.cs");
        source.Should().Contain("StoredObjectData.ContainsCursedItem(data)");
        source.Should().NotContain("GetItemCursedFlag(item)", "the old check only read the flag of the top item");
    }

    // Incursion credit by player id

    private static ActiveIncursion Incursion() => new();

    [Test]
    public void KillCredit_GoesToAPilotWhoLoggedOut_ById()
    {
        var incursion = Incursion();
        var damage = new Dictionary<string, double> { ["offline-pilot"] = 300, ["online-pilot"] = 100 };
        IncursionRules.CreditKill(incursion, 2, damage, 4.0, "offline-pilot", pilot => pilot == "online-pilot"
            ? new List<(string, string)> { ("online-pilot", "Ace"), ("gunner", "Gunner") }
            : new List<(string, string)> { ("offline-pilot", "Gone") });

        var offline = incursion.Contributions["offline-pilot"];
        offline.Name.Should().Be("Gone");
        offline.Kills.Should().Be(1, "the killing blow belongs to the pilot who logged out");
        offline.Damage.Should().Be(300);
        offline.TotalPoints().Should().BeGreaterThan(3.0, "three quarters of the points plus the kill bonus");

        incursion.Contributions["online-pilot"].TotalPoints().Should().BeApproximately(incursion.Contributions["gunner"].TotalPoints(), 1e-9);
        incursion.Contributions["online-pilot"].Kills.Should().Be(0);
        incursion.Contributions["gunner"].Damage.Should().Be(50);
    }

    [Test]
    public void KillCredit_SkipsAPilotWithNoOneToCredit()
    {
        var incursion = Incursion();
        IncursionRules.CreditKill(incursion, 1, new Dictionary<string, double> { ["x"] = 10 }, 1.0, "x", _ => new List<(string, string)>());
        incursion.Contributions.Should().BeEmpty();
    }

    [Test]
    public void IncursionDamage_IsRecordedByPersistentId_NotCreatureHandle()
    {
        var source = ReadSource("Service", "SpaceIncursions.cs");
        source.Should().Contain("Dictionary<uint, Dictionary<string, double>> _incursionDamage");
        source.Should().Contain("var pilotId = GetObjectUUID(ship);");
        source.Should().Contain("IncursionRules.CreditKill(incursion, tier, damage, points, killer");
    }

    // Pending spoils stay pending until delivery

    [Test]
    public void PendingSpoils_AreOnlyTakenWhenThePlayerCanReceiveThem()
    {
        var pending = new Dictionary<string, IncursionPayout> { ["p1"] = new() { Credits = 500 } };

        IncursionRules.ClaimPending(pending, "p1", false).Should().BeNull("the player disconnected before the delay ended");
        pending.Should().ContainKey("p1");

        IncursionRules.ClaimPending(pending, "p1", true)!.Credits.Should().Be(500);
        pending.Should().BeEmpty();
        IncursionRules.ClaimPending(pending, "p1", true).Should().BeNull("a second callback finds nothing to deliver twice");
    }

    [Test]
    public void AClearedIncursion_SavesEverySpoilAsPendingBeforeAnyoneCollects()
    {
        var source = ReadSource("Service", "SpaceIncursions.cs").Replace("\r\n", "\n");
        var start = source.IndexOf("private static void CompleteIncursion(", StringComparison.Ordinal);
        var complete = source[start..source.IndexOf("private static void EndIncursion(", start, StringComparison.Ordinal)];
        complete.Should().Contain("CapitalBattleRules.AddPending(state.PendingPayouts, playerId, RollPulls(payout));");
        complete.Should().NotContain("DeliverPayout(");
        complete.IndexOf("EndIncursion(true);", StringComparison.Ordinal)
            .Should().BeLessThan(complete.IndexOf("CollectPendingIncursionPayout(player, playerId);", StringComparison.Ordinal),
                "the incursion's end and its owed spoils are saved before anyone collects");
    }

    [Test]
    public void AClearedRiftRun_SavesEverySpoilAsPendingBeforeAnyoneCollects()
    {
        var source = ReadSource("Service", "SpaceRiftRuns.cs").Replace("\r\n", "\n");
        var start = source.IndexOf("private static void PayRiftRun(", StringComparison.Ordinal);
        var pay = source[start..source.IndexOf("public static void DeliverPendingRiftRunPayout()", start, StringComparison.Ordinal)];
        pay.Should().Contain("CapitalBattleRules.AddPending(payouts, pilotId,");
        pay.Should().Contain("CapitalBattleRules.AddPending(payouts, playerId,").And.Contain("var payouts = spend == RiftKeySpend.Saved ? state.PendingRiftPayouts :");
        pay.Should().NotContain("GiveGoldToCreature(");
        pay.Should().NotContain("ShipHold.DeliverYield(");
        pay.IndexOf("SaveIncursions();", StringComparison.Ordinal)
            .Should().BeLessThan(pay.IndexOf("CollectPendingPayout(player, state.PendingRiftPayouts,", StringComparison.Ordinal),
                "every share of the clear is saved before anyone collects");
        source.Should().Contain("[NWNEventHandler(ScriptName.OnModuleEnter)]\n        public static void DeliverPendingRiftRunPayout()");
    }

    [Test]
    public void PendingSpoils_AreClearedOnlyAfterTheyAreDelivered()
    {
        var source = ReadSource("Service", "SpaceIncursions.cs").Replace("\r\n", "\n");
        var collect = source[source.IndexOf("private static void CollectPendingPayout(", StringComparison.Ordinal)..];
        collect.IndexOf("itemsGiven = DeliverPayout(player, payout, creditsGiven, itemsGiven, variable, heading, logLabel);", StringComparison.Ordinal)
            .Should().BeLessThan(collect.IndexOf("IncursionRules.ClaimPending(pending, playerId, true);", StringComparison.Ordinal));
        collect.IndexOf("IncursionRules.ClaimPending(pending, playerId, true);", StringComparison.Ordinal)
            .Should().BeLessThan(collect.LastIndexOf("SaveIncursions();", collect.IndexOf("// Contribution", StringComparison.Ordinal), StringComparison.Ordinal));
        ReadSource("Service", "SpaceCapitalBattles.cs").Should().Contain("CollectPendingPayout(player, IncursionRecord.PendingBattlePayouts, playerId,");
    }

    [Test]
    public void UnregisteringAShip_IsRefusedWhileAnyModuleIsFitted()
    {
        ReadSource("Feature", "GuiDefinition", "ViewModel", "ShipManagementViewModel.cs").Replace("\r\n", "\n")
            .Should().Contain("dbShip.Status.HighPowerModules.Count > 0 ||\n                        dbShip.Status.MidPowerModules.Count > 0 ||\n                        dbShip.Status.LowPowerModules.Count > 0");
    }

    [Test]
    public void PendingSpoils_AreRolledOnce_AndSavedWithTheCharacterBeforeTheyAreCleared()
    {
        var incursions = ReadSource("Service", "SpaceIncursions.cs").Replace("\r\n", "\n");
        incursions.Should().Contain("CapitalBattleRules.AddPending(state.PendingPayouts, playerId, RollPulls(payout));");
        ReadSource("Service", "SpaceCapitalBattles.cs").Should().Contain("CapitalBattleRules.AddPending(state.PendingBattlePayouts, playerId, RollPulls(payout));");

        var deliver = Between(incursions, "private static int DeliverPayout(", "/// <summary>A player who was offline");
        deliver.IndexOf("FarmItems.GiveToInventory(player, resref, 1) < 1", StringComparison.Ordinal)
            .Should().BeInRange(0, deliver.IndexOf("CharacterCheckpoint.Save(player)", StringComparison.Ordinal),
                "a reward that merged into a stack counts as given, so the next login does not give it again");
        deliver.Should().NotContain("CreateItemOnObject(");
        deliver.Should().NotContain("ExportSingleCharacter(");
        var failed = Between(deliver, "if (!CharacterCheckpoint.Save(player))", "return -1;");
        failed.Should().Contain("AssignCommand(player, () => TakeGoldFromCreature(credits, player, true));",
                "TakeGoldFromCreature does nothing outside the player's context")
            .And.Contain("FarmItems.Take(player, group.Key, group.Count());")
            .And.NotContain("FarmItems.Take(player, resref, 1);", "one take per copy would find the same deferred-destroyed item again")
            .And.Contain("ObjectPlugin.SetString(player, variable, previousMark, true);",
                "spoils whose save failed are taken back, so they cannot be spent and then given again at the next login");
        Index(deliver, "var previousMark = ObjectPlugin.GetString(player, variable);").Should().BeLessThan(Index(deliver, "GiveGoldToCreature(player, credits);"));
    }

    [Test]
    public void GoldLootPulls_BecomeCreditsNotInventoryItems()
    {
        var incursions = ReadSource("Service", "SpaceIncursions.cs").Replace("\r\n", "\n");
        var roll = Between(incursions, "private static IncursionPayout RollPulls(", "/// The character-file local prefix");
        roll.Should().Contain("AddPull(payout, lootTable);").And.NotContain("payout.Items.Add(lootTable.GetRandomItem().Resref);");
        roll.Should().Contain("payout.Credits += RollLootPulls(table, 1, payout.Items);");
        var pulls = Between(incursions, "internal static int RollLootPulls(", "return credits;");
        pulls.Should().Contain("var quantity = Random.Next(Math.Max(1, item.MaxQuantity)) + 1;")
            .And.Contain("items.AddRange(Enumerable.Repeat(item.Resref, quantity));", "an item pull keeps its rolled quantity, as dropped loot does");
        pulls.Should().Contain("if (item.Resref == LootGoldResref)").And.Contain("credits += quantity;",
            "gold never sits in an inventory, so a gold item would never count as given and the payout would stay pending forever");
        incursions.Should().Contain("private const string LootGoldResref = \"nw_it_gold001\";");
        ReadSource("Service", "SpaceRiftRuns.cs").Should().Contain("AddPull(spoils, table);").And.NotContain("table.GetRandomItem().Resref");
    }

    [Test]
    public void CacheAndSalvageLootPulls_KeepTheirRolledQuantityAndPayGoldAsCredits()
    {
        ReadSource("Service", "SpaceScanSites.cs").Should().Contain("RollLootPulls(table, ScanningTuning.CacheItemPulls, items);")
            .And.NotContain("GetRandomItem().Resref");
        ReadSource("Service", "SpaceSlicing.cs").Should().Contain("RollLootPulls(table, ScanningTuning.CacheItemPulls, items);")
            .And.NotContain("GetRandomItem().Resref");
        ReadSource("Service", "SpaceDerelicts.cs").Should().Contain("RollLootPulls(table, DerelictTuning.SalvageItemPulls, items);")
            .And.NotContain("GetRandomItem().Resref");
        ReadSource("Feature", "ShipModuleDefinition", "ShipSalvageActions.cs").Should().Contain("Space.RollLootPulls(rareTable, 1, yield);")
            .And.Contain("GiveGoldToCreature(activator, rareCredits);");
    }

    [Test]
    public void PendingSpoils_AreMarkedInTheCharacterFileSoARetryGivesOnlyWhatIsOwed()
    {
        var incursions = ReadSource("Service", "SpaceIncursions.cs").Replace("\r\n", "\n");
        var deliver = Between(incursions, "private static int DeliverPayout(", "/// <summary>A player who was offline");
        deliver.Should().Contain("var credits = Math.Max(0, payout.Credits - creditsGiven);");
        deliver.Should().Contain("payout.Items.Skip(itemsGiven)");
        Index(deliver, "ObjectPlugin.SetString(player, variable,").Should().BeLessThan(Index(deliver, "CharacterCheckpoint.Save(player)"),
            "the mark is saved in the same character save as the credits and items");

        var collect = Between(incursions, "private static void CollectPendingPayout(", "// Contribution");
        Index(collect, "payout.Id = Guid.NewGuid().ToString();").Should().BeLessThan(Index(collect, "ObjectPlugin.GetString(player, variable)"));
        Index(collect, "SaveIncursions();").Should().BeLessThan(Index(collect, "ObjectPlugin.GetString(player, variable)"),
            "the id and rolled items are saved before anything is given");
        Index(collect, "if (itemsGiven < payout.Items.Count)").Should().BeLessThan(Index(collect, "IncursionRules.ClaimPending(pending, playerId, true);"),
            "items that did not fit wait in the payout");
    }

    [Test]
    public void NpcCargoSpills_KeepWhatNoPodCouldHold()
    {
        var convoy = ReadSource("Service", "TradeConvoys.cs").Replace("\r\n", "\n");
        Index(convoy, "var spilled = SpillUnits(units, GetLocation(hauler), kept);").Should().BeLessThan(Index(convoy, "WriteUnits(hauler, kept);"));
        ReadSource("Service", "SpaceWildSpace.cs").Should().Contain("Trade.SpillUnits(cargo, GetLocation(creature), kept);");
    }

    [Test]
    public void ACourierRunThatNeverLoaded_IsUndoneAtLogin()
    {
        var login = Between(ReadSource("Service", "FactionAgents.cs").Replace("\r\n", "\n"),
            "public static void RegisterHeldMissions()", "// The board");
        login.Should().Contain("x.Type == AgentMissionType.SealedCourier && !unpaid.Contains(x.Id) && dbPlayer.FreightContracts.All(c => c.Id != x.Id)");
        Index(login, "dbPlayer.AgentOffersTaken.Remove(mission.Id);").Should().BeLessThan(Index(login, "Quest.RegisterRuntimeQuest("));
    }

    [Test]
    public void AStationDroidMove_IsMarkedInTheCharacterFileAndSettledAtLogin()
    {
        var source = ReadSource("Service", "StationBuildings.cs").Replace("\r\n", "\n");
        var assign = Between(source, "public static bool AssignDroid(", "public static void RecallDroid(");
        Index(assign, "SetLocalString(controller, AssigningVariable,").Should().BeLessThan(Index(assign, "() => CharacterCheckpoint.Save(player),"));
        Index(assign, "() => CharacterCheckpoint.Save(player),").Should().BeLessThan(Index(assign, "if (!marked)"));
        Index(assign, "if (!marked)").Should().BeLessThan(Index(assign, "DB.Set(state);"),
            "a save that fails stops before the building takes the droid");
        Index(assign, "DB.Set(state);").Should().BeLessThan(Index(assign, "DestroyObject(controller);"));

        var recall = Between(source, "public static void RecallDroid(", "public static void SettleDroidMoves()");
        Index(recall, "SetLocalString(item, RecalledVariable,").Should().BeLessThan(Index(recall, "() => CharacterCheckpoint.Save(player),"));
        Index(recall, "() => CharacterCheckpoint.Save(player),").Should().BeLessThan(Index(recall, "if (!marked)"));
        Index(recall, "if (!marked)").Should().BeLessThan(Index(recall, "ClearDroid(state);"),
            "a save that fails stops before the building lets the droid go");

        Index(source, "[NWNEventHandler(ScriptName.OnModuleEnter)]\n        public static void SettleDroidMoves()").Should().BeGreaterThan(0);
    }

    [Test]
    public void FreightProceeds_ArePaidAndSavedBeforeTheContractIsCleared()
    {
        var deliver = Between(ReadSource("Service", "TradeFreight.cs").Replace("\r\n", "\n"),
            "public static void DeliverFreight(", "public static void AbandonFreight(");
        Index(deliver, "var proceeds = result.Fee + result.DepositReturned;").Should().BeGreaterThan(0);
        var paid = deliver.IndexOf("GiveGoldToCreature(player, proceeds);", StringComparison.Ordinal);
        paid.Should().BeGreaterThan(0);
        paid.Should().BeLessThan(Index(deliver, "ObjectPlugin.SetString(player, PaidContractVariable, delivery.Serialize(), true);"));
        Index(deliver, "ObjectPlugin.SetString(player, PaidContractVariable, delivery.Serialize(), true);")
            .Should().BeLessThan(Index(deliver, "() => CharacterCheckpoint.Save(player),"), "the mark is saved in the same character save as the proceeds");
        Index(deliver, "() => CharacterCheckpoint.Save(player),").Should().BeLessThan(Index(deliver, "AssignCommand(player, () => TakeGoldFromCreature(proceeds, player, true));"),
            "a save that fails takes the proceeds back");
        Index(deliver, "AssignCommand(player, () => TakeGoldFromCreature(proceeds, player, true));").Should().BeLessThan(Index(deliver, "if (!paid)"));
        Index(deliver, "if (!paid)").Should().BeLessThan(Index(deliver, "SettleDelivery(player, ship, dbPlayer, contract, delivery);"),
            "the contract is cleared only when the file holds the proceeds");
        deliver.Should().NotContain("RecordStanding(").And.NotContain("RecordTradeEarnings(",
            "the standing and the earnings are settled with the contract, where the login can finish them");
    }

    [Test]
    public void APaidFreightContract_IsClearedAtLoginWithoutPayingAgain()
    {
        var source = ReadSource("Service", "TradeFreight.cs").Replace("\r\n", "\n");
        var login = Between(source, "public static void ClearPaidContract()", "private static void SettleDelivery(");
        login.Should().Contain("PaidFreight.TryParse(ObjectPlugin.GetString(player, PaidContractVariable), out var paid)");
        login.Should().Contain("SettleDelivery(player, contract == null ? null : DB.Get<PlayerShip>(contract.ShipId), dbPlayer, contract, paid);")
            .And.NotContain("GiveGoldToCreature");
        login.Should().NotContain("if (contract == null)\n                return;",
            "a restart after the contract was cleared still owes the earnings");
        Index(source, "[NWNEventHandler(ScriptName.OnModuleEnter)]\n        public static void ClearPaidContract()").Should().BeGreaterThan(0);

        var settle = Between(source, "private static void SettleDelivery(", "public static void DeliverFreight(");
        Index(settle, "DB.Set(ship);").Should().BeLessThan(Index(settle, "RecordStanding(player, paid.StandingFaction, TradeStandingEvent.DeliveredFreight, record =>"),
            "the load goes before its contract, so a restart never leaves a load no contract can clear");
        settle.Should().Contain("record.FreightContracts.RemoveAll(x => x.Id == paid.Id);",
            "the contract goes in the standing's own write, so a restart leaves both or neither");
        Index(settle, "Space.RecordTradeEarnings(player, paid.Fee, paid.Id);").Should().BeLessThan(Index(settle, "ObjectPlugin.DeleteString(player, PaidContractVariable);"),
            "the earnings count once by the contract's id before the mark goes");
    }

    [Test]
    public void APaidFreightMark_ReadsBackItsFeeAndFaction_AndAnIdOnlyMark()
    {
        var mark = new PaidFreight { Id = "c1", Fee = 450, StandingFaction = FactionType.HuttCartel }.Serialize();
        PaidFreight.TryParse(mark, out var paid).Should().BeTrue();
        paid.Id.Should().Be("c1");
        paid.Fee.Should().Be(450);
        paid.StandingFaction.Should().Be(FactionType.HuttCartel);

        PaidFreight.TryParse("c2", out var old).Should().BeTrue();
        old.Fee.Should().Be(0);
        old.StandingFaction.Should().Be(FactionType.Invalid);

        PaidFreight.TryParse(string.Empty, out _).Should().BeFalse();
        PaidFreight.TryParse("c3|x|1", out _).Should().BeFalse();
    }

    [Test]
    public void AgentMissionPay_SavesEachPartWithItsMark()
    {
        var source = ReadSource("Service", "FactionAgents.cs").Replace("\r\n", "\n");
        var pay = Between(source, "public static void PayMission(", "private static void FailMission(");
        pay.Should().Contain("Faction.AdjustPlayerFactionStanding(player, mission.Faction, mission.Standing, MarkHeld(missionId, x => x.PaidStanding = true));");
        pay.Should().Contain("Currency.GiveCurrency(player, currency, mission.Tokens, MarkHeld(missionId, x => x.PaidTokens = true));");
        Index(pay, "if (!AgentCreditMarks.Has(ObjectPlugin.GetString(player, PaidCreditsVariable), missionId))")
            .Should().BeLessThan(Index(pay, "GiveGoldToCreature(player, mission.Credits);"), "credits already in the character file are not paid again");
        Index(pay, "AgentCreditMarks.Add(ObjectPlugin.GetString(player, PaidCreditsVariable), missionId), true);")
            .Should().BeLessThan(Index(pay, "CharacterCheckpoint.Save(player)"), "the mark is saved in the same character save as the credits");
        var failed = Between(pay, "if (!CharacterCheckpoint.Save(player))", "MarkPaid(player, missionId, x => x.PaidCredits = true);");
        failed.Should().Contain("if (givenNow)").And.Contain("AssignCommand(player, () => TakeGoldFromCreature(credits, player, true));")
            .And.Contain("AgentCreditMarks.Remove(ObjectPlugin.GetString(player, PaidCreditsVariable), missionId), true);",
                "credits whose save failed cannot be spent and then paid again at the next login");
        Index(pay, "MarkPaid(player, missionId, x => x.PaidCredits = true);")
            .Should().BeLessThan(pay.LastIndexOf("AgentCreditMarks.Remove(ObjectPlugin.GetString(player, PaidCreditsVariable), missionId), true);", StringComparison.Ordinal),
                "a mission leaves the mark only once it is saved as paid");
    }

    [Test]
    public void AgentCreditMarks_KeepEveryMissionNotYetSavedAsPaid()
    {
        // Mission A's save failed; mission B is then paid and saved. A stays in the mark, so A's retry gives nothing.
        var mark = AgentCreditMarks.Add(string.Empty, "a");
        mark = AgentCreditMarks.Add(mark, "b");
        AgentCreditMarks.Has(mark, "a").Should().BeTrue();
        mark = AgentCreditMarks.Remove(mark, "b");
        AgentCreditMarks.Has(mark, "a").Should().BeTrue("a later mission's payment never replaces an unsaved one");
        AgentCreditMarks.Has(mark, "b").Should().BeFalse();
        AgentCreditMarks.Add(mark, "a").Should().Be(mark, "an id is not added twice");
        AgentCreditMarks.Remove(mark, "a").Should().BeEmpty();
        AgentCreditMarks.Has(null, "a").Should().BeFalse();
        AgentCreditMarks.Has("a", string.Empty).Should().BeFalse();

        var faction = ReadSource("Service", "Faction.cs").Replace("\r\n", "\n");
        faction = Between(faction, "public static void AdjustPlayerFactionStanding(", "public static void AdjustPlayerFactionPoints(");
        Index(faction, "beforeSave?.Invoke(dbPlayer);").Should().BeLessThan(Index(faction, "DB.Set(dbPlayer);"));
        var currency = ReadSource("Service", "Currency.cs").Replace("\r\n", "\n");
        currency = currency[Index(currency, "public static void GiveCurrency(")..];
        Index(currency, "beforeSave?.Invoke(dbPlayer);").Should().BeLessThan(Index(currency, "DB.Set(dbPlayer);"));
    }

    [Test]
    public void AStationJump_SavesItsDestinationWithTheFuelAndFinishesAtBoot()
    {
        var source = ReadSource("Service", "StationBuildings.cs").Replace("\r\n", "\n");
        var jump = Between(source, "public static bool Jump(", "public static void FinishInterruptedJumps()");
        Index(jump, "record.PendingJumpDock = new PropertyLocation").Should().BeLessThan(Index(jump, "DB.Set(record);"));
        Index(jump, "CargoHoldRules.RemoveUnits(record.Cargo, CommodityType.StationFuel, fuel);").Should().BeLessThan(Index(jump, "DB.Set(record);"));
        Index(jump, "DB.Set(record);").Should().BeLessThan(Index(jump, "FinishJump(ship, record);"));

        Index(source, "[NWNEventHandler(ScriptName.OnModuleLoad)]\n        public static void FinishInterruptedJumps()").Should().BeGreaterThan(0);
        var finish = Between(source, "private static void FinishJump(", "private static void MoveDock(");
        Index(finish, "MoveDock(ship, record.PendingJumpDock, record.PendingJumpSpace);").Should().BeLessThan(Index(finish, "record.PendingJumpDock = null;"));
        Index(finish, "record.PendingJumpDock = null;").Should().BeLessThan(Index(finish, "DB.Set(record);"));
    }

    [Test]
    public void DrillOre_LeavesTheStockBeforeTheCharacterIsSavedWithIt()
    {
        var collect = Between(ReadSource("Service", "StationBuildings.cs").Replace("\r\n", "\n"),
            "public static void CollectDrill(", "// Droids");
        var reserve = collect.IndexOf("DB.Set(new DrillCollectionReservation", StringComparison.Ordinal);
        var stock = collect.IndexOf("DB.Set(state);", StringComparison.Ordinal);
        var export = collect.IndexOf("CharacterCheckpoint.Save(player)", StringComparison.Ordinal);
        reserve.Should().BeGreaterThan(0);
        reserve.Should().BeLessThan(stock, "the reservation lets a login find the pending collection");
        stock.Should().BeLessThan(export, "no one else can collect ore the character file is about to hold");
    }

    [Test]
    public void AShipTransfer_IsSavedBeforeTheShipChangesHands_AndARestartFinishesIt()
    {
        var source = ReadSource("Service", "ShipTransfer.cs").Replace("\r\n", "\n");
        var buy = Between(source, "public static bool Buy(", "private static void PaySaleProceeds(");
        Index(buy, "if (!IsStillListed(listing))")
            .Should().BeLessThan(Index(buy, "if (!SavePayment(buyer, payment))"),
                "a listing the seller took off the market, or that expired, is refused before the buyer pays (SavePayment takes the price)");
        Index(buy, "ship.SaleProceeds = (int)(listing.Price - listing.Price * taxRate);")
            .Should().BeLessThan(Index(buy, "Complete(ship, buyerId, \"was sold\", payment.Id);"),
                "the proceeds owed are saved with the transfer");

        var complete = Between(source, "public static void Complete(", "private static void ResetPermissions(");
        Index(complete, "ship.TransferFromPlayerId = ship.OwnerPlayerId;")
            .Should().BeLessThan(Index(complete, "DB.Set(ship);"));
        Index(complete, "DB.Set(ship);")
            .Should().BeLessThan(Index(complete, "RemoveListings(ship.Id);"),
                "the transfer, a gift or a sale, is saved before any listing or property changes");
        Index(complete, "var oldOwnerPlayerId = ship.TransferFromPlayerId;").Should().BeGreaterThan(0,
            "a finished-after-restart transfer clears the active ship of the owner it is leaving, not the new one");
        Index(complete, "dbOldOwner.ActiveShipId = Guid.Empty.ToString();")
            .Should().BeLessThan(Index(complete, "ship.TransferToPlayerId = string.Empty;"),
                "the transfer is cleared only after every step is saved");

        var recover = source[Index(source, "public static void FinishInterruptedTransfers()")..];
        Index(recover, "Complete(ship, ship.TransferToPlayerId, ship.TransferReason);")
            .Should().BeLessThan(Index(recover, "PaySaleProceeds(ship);"),
                "an interrupted transfer is finished before the seller is paid");
        source.Should().Contain("[NWNEventHandler(ScriptName.OnModuleLoad)]\n        public static void FinishInterruptedTransfers()");
        new PlayerShip().TransferToPlayerId.Should().BeEmpty("older ship records have no transfer under way");
    }

    [Test]
    public void AShipListing_ExpiresWhileTheServerStaysUp()
    {
        var source = ReadSource("Service", "ShipTransfer.cs").Replace("\r\n", "\n");
        source.Should().Contain("return IsStillListed(GetListing(shipId));");
        var still = Between(source, "private static bool IsStillListed(", "/// <summary>Whether the property is a ship listed for sale");
        Index(still, "< ListingDays)").Should().BeGreaterThan(0);
        Index(still, "listing.IsListed = false;").Should().BeLessThan(Index(still, "DB.Set(listing);"));
    }

    [Test]
    public void DroidPostings_SaveTheControllerMarkerBeforeThePosting()
    {
        var post = Between(ReadSource("Service", "SpaceDroidCrew.cs").Replace("\r\n", "\n"),
            "public static bool PostDroid(", "var postName = ShipCrewSeats.GetPostName(seat);");
        Index(post, "Droid.MarkPosted(controller, dbShip.Id);").Should().BeLessThan(Index(post, "() => CharacterCheckpoint.Save(player),"));
        Index(post, "() => CharacterCheckpoint.Save(player),").Should().BeLessThan(Index(post, "if (!posted)"));
        Index(post, "if (!posted)").Should().BeLessThan(Index(post, "DB.Set(dbShip);"),
            "a restart in between leaves a marker the login check clears, not a posting with a free droid");

        var staff = ReadSource("Service", "PlanetaryHoldings.cs").Replace("\r\n", "\n");
        staff = staff[Index(staff, "joined the staff.\");")..];
        Index(staff, "Droid.MarkPosted(controller, HoldingRules.GetDroidPostingId(holding.Id));")
            .Should().BeLessThan(Index(staff, "() => CharacterCheckpoint.Save(player),"));
        Index(staff, "() => CharacterCheckpoint.Save(player),").Should().BeLessThan(Index(staff, "if (!posted)"));
        Index(staff, "if (!posted)").Should().BeLessThan(Index(staff, "DB.Set(holding);"));
    }

    [Test]
    public void AMarketSearch_ExpiresOldShipListingsFirst()
    {
        var search = ReadSource("Feature", "GuiDefinition", "ViewModel", "MarketBuyViewModel.cs").Replace("\r\n", "\n");
        search = Between(search, "private void Search()", "var results = DB.Search(query);");
        Index(search, "ShipTransfer.ExpireOldListings(marketDetail.MarketId);")
            .Should().BeLessThan(Index(search, "var query = new DBQuery<MarketItem>()"),
                "an expired ship is taken off before the search counts and pages its results");

        var expire = Between(ReadSource("Service", "ShipTransfer.cs").Replace("\r\n", "\n"),
            "public static void ExpireOldListings(", "private static bool IsStillListed(");
        expire.Should().Contain("(int)MarketCategoryType.Starship");
        expire.Should().Contain("IsStillListed(listing);");
    }

    [Test]
    public void ACourierContract_IsSavedBeforeItsSealedLoad()
    {
        var load = Between(ReadSource("Service", "TradeFreight.cs").Replace("\r\n", "\n"),
            "public static string LoadAgentCourier(", "public static bool HasCourierRoom(");
        Index(load, "DB.Set(dbPlayer);").Should().BeLessThan(Index(load, "ship.SealedFreight.Add("),
            "a restart in between leaves a contract to abandon, not a load no contract can clear");
        Index(load, "ship.SealedFreight.Add(").Should().BeLessThan(Index(load, "DB.Set(ship);"));
    }

    [Test]
    public void SpilledCargo_StaysAboardWhenItsPodCannotBeCreated()
    {
        var source = ReadSource("Service", "TradeCargoSpill.cs").Replace("\r\n", "\n");
        var spill = Between(source, "public static void SpillCargo(", "public static int SpillUnits(");
        Index(spill, "var spilled = SpillUnits(lots.ToDictionary(x => x.Key, x => x.Value.Units), location, kept);")
            .Should().BeLessThan(Index(spill, "CargoHoldRules.AddUnits(ship.Cargo, commodity, units, cost);"));
        var units = Between(source, "public static int SpillUnits(", "public static void ScoopCargoPod()");
        Index(units, "if (!GetIsObjectValid(pod))").Should().BeLessThan(Index(units, "kept[commodity] = current + count;"));
    }

    [Test]
    public void AgentMissionPay_IsMarkedAndACompletedUnpaidMissionIsPaidAtLogin()
    {
        var source = ReadSource("Service", "FactionAgents.cs").Replace("\r\n", "\n");
        var pay = Between(source, "public static void PayMission(", "private static void FailMission(");
        pay.Should().Contain("if (mission == null || mission.Paid)", "a mission already paid is not paid twice");
        Index(pay, "Faction.AdjustPlayerFactionStanding(").Should().BeLessThan(Index(pay, "x => x.PaidStanding = true"));
        Index(pay, "Currency.GiveCurrency(").Should().BeLessThan(Index(pay, "x => x.PaidTokens = true"));
        Index(pay, "GiveGoldToCreature(player, mission.Credits);").Should().BeLessThan(Index(pay, "if (!CharacterCheckpoint.Save(player))"));
        Index(pay, "if (!CharacterCheckpoint.Save(player))").Should().BeLessThan(Index(pay, "x => x.PaidCredits = true"),
            "a mission whose credits could not be saved stays unpaid");
        pay.Should().Contain("if (!mission.PaidStanding)").And.Contain("if (!mission.PaidTokens)").And.Contain("if (!mission.PaidCredits)",
            "a retried pay gives only the parts not yet saved");

        var login = Between(source, "public static void RegisterHeldMissions()", "// The board");
        login.Should().Contain("!x.Paid && dbPlayer.Quests.TryGetValue(x.Id, out var quest) && quest.DateLastCompleted != null");
        Index(login, "PayMission(player, missionId);").Should().BeLessThan(Index(login, "OnMissionCompleted(player, missionId);"));

        // A mission whose credits could not be saved is not paid: completing it keeps it, with its completed quest record,
        // so this login recovery pays it next time instead of the restart losing the credits.
        var completed = Between(source, "public static void OnMissionCompleted(", "public static void PayMission(");
        Index(completed, "is { Paid: false })").Should().BeLessThan(Index(completed, "dbPlayer.AgentMissions.RemoveAll(x => x.Id == missionId);"));
    }

    [Test]
    public void TheTokenStore_CreatesTheItemBeforeTakingTokens()
    {
        var buy = Between(ReadSource("Service", "FactionAgents.cs").Replace("\r\n", "\n"),
            "public static void Buy(uint player, uint agentNpc, int itemIndex)", "public static string GetStoreItemName(");
        Index(buy, "if (!GetIsObjectValid(created))").Should().BeLessThan(Index(buy, "Currency.TakeCurrency(player, currency, item.Tokens, x => x.LastAgentPurchaseId = purchase.Id);"),
            "a full inventory refuses the purchase before any tokens are spent");
    }

    [Test]
    public void UnregisteringAShip_ReturnsItsPostedDroids()
    {
        var unregister = Between(ReadSource("Service", "SpaceShipItemMoves.cs").Replace("\r\n", "\n"),
            "public static void RemoveUnregisteredShip(", "public static void SettleShipItemMoves()");
        Index(unregister, "ReturnShipDroidCrew(dbShip, \"was unregistered\");")
            .Should().BeLessThan(Index(unregister, "DB.Delete<PlayerShip>(shipId);"),
                "posted droids go back to their owners before the ship record is gone");
    }

    [Test]
    public void ListingAShip_RechecksItsOwner()
    {
        var list = Between(ReadSource("Service", "ShipTransfer.cs").Replace("\r\n", "\n"),
            "public static bool List(uint seller, PlayerShip ship, int price)", "RemoveListings(ship.Id);");
        Index(list, "if (ship.OwnerPlayerId != GetObjectUUID(seller))").Should().BeGreaterThan(0,
            "a ship given away while the confirmation was open cannot be listed by its former owner");
    }

    [Test]
    public void LeavingSpace_ClearsTheSensorSweepCooldown()
    {
        var clear = ReadSource("Service", "SpaceSignatureJump.cs").Replace("\r\n", "\n");
        clear = clear[Index(clear, "private static void ClearScanningState(")..];
        clear.Should().Contain("_lastSensorSweep.Remove(player);");
    }

    [Test]
    public void YieldThatFitsNowhere_IsKeptInTheHoldOrAtThePilot()
    {
        var source = ReadSource("Service", "ShipHold.cs").Replace("\r\n", "\n");
        var deliver = Between(source, "public static void DeliverYield(", "private static bool TryGetHold(");
        deliver.Should().Contain("if (FarmItems.GiveToInventory(pilot, resref, 1) < 1)");
        Index(deliver, "unplaced.Add((resref, trait));").Should().BeLessThan(Index(deliver, "KeepUnplacedYield(pilot, unplaced);"));

        var keep = Between(source, "public static void KeepUnplacedYield(", "private static void SaveNewHold(");
        keep.Should().Contain("AddNewStack(hold, resref, Math.Min(left, maxStack), NextKey());");
        keep.Should().Contain("DB.Set(hold);");
        keep.Should().Contain("CreateObject(ObjectType.Item, resref, location);", "without a hold the yield is left at the pilot");
    }

    [Test]
    public void AFreightContract_IsSavedBeforeItsSealedLoad()
    {
        var accept = Between(ReadSource("Service", "TradeFreight.cs").Replace("\r\n", "\n"),
            "public static void AcceptFreight(", "private static bool IsFreightExchangeClosed(");
        Index(accept, "DB.Set(dbPlayer);").Should().BeLessThan(Index(accept, "ship.SealedFreight.Add("),
            "a restart in between leaves a contract to abandon, not a load no contract can clear");
    }

    [Test]
    public void ALostCourier_FailsItsMissionBeforeItsContractGoes()
    {
        var fail = Between(ReadSource("Service", "TradeFreight.cs").Replace("\r\n", "\n"),
            "private static void FailSealedFreight(", "public static string LoadAgentCourier(");
        Index(fail, "FactionAgents.OnCourierLost(ship.OwnerPlayerId, contract.Id);")
            .Should().BeLessThan(Index(fail, "dbPlayer.FreightContracts.RemoveAll(x => lost.Contains(x.Id))"));
        Index(fail, "dbPlayer = DB.Get<Player>(ship.OwnerPlayerId);")
            .Should().BeLessThan(Index(fail, "dbPlayer.FreightContracts.RemoveAll(x => lost.Contains(x.Id))"),
                "the record is reloaded after the courier callbacks saved it");
    }

    [Test]
    public void AStationJump_JoinsTheNewStarportBeforeLeavingTheOld()
    {
        var move = ReadSource("Service", "StationBuildings.cs").Replace("\r\n", "\n");
        move = move[Index(move, "private static void MoveDock(")..];
        Index(move, "DB.Set(starport);").Should().BeLessThan(Index(move, "DB.Set(ship);"));
        Index(move, "DB.Set(ship);").Should().BeLessThan(Index(move, "DB.Set(oldStarport);"),
            "a restart part-way through leaves the ship listed at both Starports, never at none");
    }

    [Test]
    public void AgentMissionCleanup_RunsBeforeTheMissionIsDropped()
    {
        var source = ReadSource("Service", "FactionAgents.cs").Replace("\r\n", "\n");
        var login = Between(source, "public static void RegisterHeldMissions()", "// The board");
        Index(login, "EndMission(playerId, mission);").Should().BeLessThan(Index(login, "dbPlayer.AgentMissions.RemoveAll("),
            "a paid mission a restart left behind still clears its courier load, lead or convoy");

        var abandoned = Between(source, "public static void OnMissionAbandoned(", "public static void OnMissionCompleted(");
        Index(abandoned, "EndMission(playerId, mission);").Should().BeLessThan(Index(abandoned, "DB.Set(dbPlayer);"));
        var completed = Between(source, "public static void OnMissionCompleted(", "public static void PayMission(");
        Index(completed, "EndMission(playerId, mission);").Should().BeLessThan(Index(completed, "DB.Set(dbPlayer);"));
    }

    [Test]
    public void ALostShip_SavesItsEmptiedLoadsBeforeItsContractsGo()
    {
        var fail = Between(ReadSource("Service", "TradeFreight.cs").Replace("\r\n", "\n"),
            "private static void FailSealedFreight(", "public static string LoadAgentCourier(");
        Index(fail, "DB.Set(ship);").Should().BeLessThan(Index(fail, "dbPlayer.FreightContracts.RemoveAll(x => lost.Contains(x.Id))"),
            "a restart in between never leaves a load no contract can clear");
    }

    [Test]
    public void DroidControllers_AreFoundInsideBags()
    {
        var droid = ReadSource("Service", "Droid.cs").Replace("\r\n", "\n");
        var add = Between(droid, "private static void AddControllers(", "/// <summary>The controller the player carries for a droid id");
        add.Should().Contain("else if (GetHasInventory(item))").And.Contain("AddControllers(item, controllers);");
    }

    [Test]
    public void StrongboxLockboxes_AFullInventoryCannotTake_AreLeftAtTheBoardersFeet()
    {
        var derelicts = ReadSource("Service", "SpaceDerelicts.cs").Replace("\r\n", "\n");
        Index(derelicts, "if (FarmItems.GiveToInventory(boarder, lockbox, 1) > 0)")
            .Should().BeLessThan(Index(derelicts, "CreateObject(ObjectType.Item, lockbox, GetLocation(boarder));"));
    }

    [Test]
    public void RiftRaiderCargo_WithNoPod_GoesToTheKillersBay()
    {
        var wild = ReadSource("Service", "SpaceWildSpace.cs").Replace("\r\n", "\n");
        Index(wild, "Trade.SpillUnits(cargo, GetLocation(creature), kept);").Should().BeLessThan(Index(wild, "Trade.LoadUnspilledCargo(killer, kept);"));
    }

    [Test]
    public void ARiftWaveWithNoShips_IsRetriedThenEndsTheRunUnpaid()
    {
        var spawn = Between(ReadSource("Service", "SpaceRiftRuns.cs").Replace("\r\n", "\n"),
            "private static void SpawnRiftWave(", "private const int MaxFailedSpawns");
        Index(spawn, "run.Phase = RiftRunPhase.Waiting;").Should().BeLessThan(Index(spawn, "run.Phase = RiftRunPhase.Returning;"));
        spawn.Should().NotContain("PayRiftRun(", "a run ended by failed spawns pays nothing");
    }

    [Test]
    public void IncursionGroupsThatFailToSpawn_AreRetriedNotCountedAsDestroyed()
    {
        var source = ReadSource("Service", "SpaceIncursions.cs").Replace("\r\n", "\n");
        var area = Between(source, "private static void SpawnIncursionAreaGroup(", "private static void SpawnBlockade(");
        Index(area, "if (spawned.Count == 0)").Should().BeLessThan(Index(area, "_incursionAreaPhases[area.Resref] = command ? IncursionAreaPhase.Command : IncursionAreaPhase.Wave;"));
        var blockade = Between(source, "private static void SpawnBlockade(", "private static List<uint> SpawnIncursionGroup(");
        Index(blockade, "if (ships.Count > 0)").Should().BeLessThan(Index(blockade, "_incursionBlockadeRetries.TryAdd(key, spawn)"));
        source.Should().Contain("SpawnBlockade(key, spawn);").And.Contain("_incursionBlockadeRetries.Clear();");
    }

    [Test]
    public void RaiderCargoThatDoesNotFit_IsPackedIntoTheKillersBay()
    {
        var load = Between(ReadSource("Service", "TradeCargoSpill.cs").Replace("\r\n", "\n"),
            "public static int LoadUnspilledCargo(", "public static void ScoopPod(");
        load.Should().NotContain("CargoSpillRules.Scoop(", "nothing is left behind for lack of room");
        Index(load, "CargoHoldRules.AddUnits(").Should().BeLessThan(Index(load, "DB.Set(ship);"));
    }

    [Test]
    public void ADroidReturnedToOverflow_HasAStableIdAndIsSettledAtBoot()
    {
        var source = ReadSource("Service", "StationBuildings.cs").Replace("\r\n", "\n");
        var ret = Between(source, "private static void ReturnDroidToOverflow(", "private static string OverflowDroidId(");
        ret.Should().Contain("Id = OverflowDroidId(state.DroidAssignmentId),");
        Index(ret, "state.DroidAssignmentId = Guid.NewGuid().ToString();").Should().BeLessThan(Index(ret, "DB.Set(new OverflowItem"));
        Index(source, "[NWNEventHandler(ScriptName.OnModuleLoad)]\n        public static void FinishDroidReturns()").Should().BeGreaterThan(0);
    }

    private static int Index(string source, string value) => source.IndexOf(value, StringComparison.Ordinal);

    [Test]
    public void AbandonedFreight_UnloadsTheSealedLotBeforeTheContractGoes()
    {
        var abandon = Between(ReadSource("Service", "TradeFreight.cs").Replace("\r\n", "\n"),
            "public static void AbandonFreight(", "SendMessageToPC(player, ColorToken.Red($\"Contract abandoned.");
        abandon.IndexOf("DB.Set(ship);", StringComparison.Ordinal).Should().BeGreaterThan(0);
        abandon.IndexOf("DB.Set(ship);", StringComparison.Ordinal)
            .Should().BeLessThan(abandon.IndexOf("dbPlayer.FreightContracts.Remove(contract);", StringComparison.Ordinal),
                "a restart in between leaves the contract to abandon again, not a load no contract can clear");
    }

    [Test]
    public void HoldingDeliveries_ArePendingOnTheShipUntilTheHoldingSavesThem()
    {
        var source = ReadSource("Service", "PlanetaryHoldings.cs").Replace("\r\n", "\n");
        var deliver = Between(source, "public static void Deliver(", "private static HoldingAdvanceResult FinishDelivery(");
        deliver.IndexOf("ship.PendingHoldingDeliveryUnits = units;", StringComparison.Ordinal)
            .Should().BeLessThan(deliver.IndexOf("DB.Set(ship);", StringComparison.Ordinal));
        deliver.IndexOf("DB.Set(ship);", StringComparison.Ordinal)
            .Should().BeLessThan(deliver.IndexOf("FinishDelivery(ship, holding);", StringComparison.Ordinal),
                "the units leave the cargo bay and become a pending delivery in one save");

        var finish = Between(source, "private static HoldingAdvanceResult FinishDelivery(", "public static void FinishPendingDeliveries()");
        finish.Should().Contain("holding.LastDeliveryId != ship.PendingHoldingDeliveryId", "a delivery the holding saved is not added twice");
        finish.IndexOf("DB.Set(holding);", StringComparison.Ordinal)
            .Should().BeLessThan(finish.IndexOf("ship.PendingHoldingDeliveryId = string.Empty;", StringComparison.Ordinal));
        source.Should().Contain("[NWNEventHandler(ScriptName.OnModuleLoad)]\n        public static void FinishPendingDeliveries()");

        new PlayerShip().PendingHoldingDeliveryId.Should().BeEmpty();
        new PlanetaryHolding().LastDeliveryId.Should().BeEmpty();
    }

    [Test]
    public void AnInterruptedShipSale_StillGivesTheBuyerTheShipAndStoragePermissions()
    {
        var reset = Between(ReadSource("Service", "ShipTransfer.cs").Replace("\r\n", "\n"),
            "private static void ResetPermissions(", "// Direct transfer (gifts)");
        reset.Should().Contain("if (existing.Count == 0 && type != PropertyType.Starship && type != PropertyType.Category)",
            "a ship or category whose old rows a restart already deleted still gets the new owner's rights");
        reset.IndexOf("DB.Delete<WorldPropertyPermission>(permission.Id);", StringComparison.Ordinal)
            .Should().BeLessThan(reset.IndexOf("DB.Set(ShipTransferRules.BuildFullPermission(", StringComparison.Ordinal));
    }

    [Test]
    public void ACourierMission_IsCreditedBeforeItsContractAndLoadAreCleared()
    {
        var source = ReadSource("Service", "TradeFreight.cs").Replace("\r\n", "\n");
        var deliver = Between(source, "public static void DeliverFreight(", "public static void AbandonFreight(");
        deliver.IndexOf("FactionAgents.OnCourierDelivered(player, contract.Id, result.IsLate);", StringComparison.Ordinal)
            .Should().BeLessThan(deliver.IndexOf("UnloadAgentCourier(GetObjectUUID(player), contract.Id);", StringComparison.Ordinal),
                "a restart before the mission is credited leaves the load to deliver again");

        var unload = source[source.IndexOf("public static void UnloadAgentCourier(", StringComparison.Ordinal)..];
        unload.IndexOf("DB.Set(ship);", StringComparison.Ordinal)
            .Should().BeLessThan(unload.IndexOf("dbPlayer.FreightContracts.Remove(contract);", StringComparison.Ordinal),
                "the load leaves the ship before the contract that clears it goes");
    }

    [Test]
    public void AnAbandonedCourier_EndsItsMissionBeforeItsContractGoes()
    {
        var abandon = Between(ReadSource("Service", "TradeFreight.cs").Replace("\r\n", "\n"),
            "public static void AbandonFreight(", "SendMessageToPC(player, ColorToken.Red($\"Contract abandoned.");
        abandon.IndexOf("FactionAgents.Abandon(player, contract.Id);", StringComparison.Ordinal)
            .Should().BeLessThan(abandon.IndexOf("UnloadAgentCourier(GetObjectUUID(player), contract.Id);", StringComparison.Ordinal),
                "a restart in between leaves the contract to abandon again, not an active mission without its load");
        abandon.IndexOf("UnloadAgentCourier(GetObjectUUID(player), contract.Id);", StringComparison.Ordinal)
            .Should().BeLessThan(abandon.IndexOf("dbPlayer.FreightContracts.Remove(contract);", StringComparison.Ordinal));
    }

    private static string Between(string source, string start, string end)
    {
        var from = source.IndexOf(start, StringComparison.Ordinal);
        return source[from..source.IndexOf(end, from, StringComparison.Ordinal)];
    }

    [Test]
    public void ACapitalBattle_SavesEveryShareAsPendingBeforeAnyoneCollects()
    {
        var pay = Between(ReadSource("Service", "SpaceCapitalBattles.cs").Replace("\r\n", "\n"),
            "private static int PayCapitalBattle()", "/// <summary>A pilot who was offline");
        pay.Should().NotContain("DeliverPayout(", "online pilots collect from the saved pending payouts");
        pay.IndexOf("CapitalBattleRules.AddPending(state.PendingBattlePayouts, playerId, RollPulls(payout));", StringComparison.Ordinal)
            .Should().BeLessThan(pay.IndexOf("SaveIncursions();", StringComparison.Ordinal));
        pay.IndexOf("SaveIncursions();", StringComparison.Ordinal)
            .Should().BeLessThan(pay.IndexOf("CollectPendingPayout(player, state.PendingBattlePayouts, playerId,", StringComparison.Ordinal));
    }

    [Test]
    public void AHoldingCollection_IsNotedWithTheWarehouse_AndLoadedIntoTheShipOnce()
    {
        var source = ReadSource("Service", "PlanetaryHoldings.cs").Replace("\r\n", "\n");
        var collect = Between(source, "public static void Collect(", "private static void FinishCollection(");
        collect.IndexOf("holding.PendingCollectionId = Guid.NewGuid().ToString();", StringComparison.Ordinal)
            .Should().BeLessThan(collect.IndexOf("DB.Set(holding);", StringComparison.Ordinal));
        collect.IndexOf("DB.Set(holding);", StringComparison.Ordinal)
            .Should().BeLessThan(collect.IndexOf("FinishCollection(holding, ship);", StringComparison.Ordinal));
        collect.Should().NotContain("CargoHoldRules.AddUnits(", "the ship loads the units only through the pending collection");

        var finish = Between(source, "private static void FinishCollection(", "public static void FinishPendingCollections()");
        finish.Should().Contain("ship.LastHoldingCollectionId != holding.PendingCollectionId", "a ship that already saved the units is not loaded twice");
        finish.IndexOf("DB.Set(ship);", StringComparison.Ordinal)
            .Should().BeLessThan(finish.IndexOf("holding.PendingCollectionId = string.Empty;", StringComparison.Ordinal));
        finish.Should().Contain("HoldingRules.AddStock(holding.Warehouse, commodity, units);", "a ship that is gone has the units returned");
        source.Should().Contain("[NWNEventHandler(ScriptName.OnModuleLoad)]\n        public static void FinishPendingCollections()");

        new SWLOR.Game.Server.Entity.PlanetaryHolding().PendingCollectionId.Should().BeEmpty("older holdings have no collection pending");
        new SWLOR.Game.Server.Entity.PlayerShip().LastHoldingCollectionId.Should().BeEmpty();
    }

    [Test]
    public void PendingSpoils_AreNotRemovedBeforeTheDelayedCallback()
    {
        var source = ReadSource("Service", "SpaceIncursions.cs").Replace("\r\n", "\n");
        var handler = source[source.IndexOf("public static void DeliverPendingIncursionPayout()")..];
        handler.IndexOf("PendingPayouts.ContainsKey(playerId)").Should().BeGreaterThan(-1);
        handler.IndexOf("IncursionRules.ClaimPending(").Should().BeGreaterThan(handler.IndexOf("DelayCommand(6f"));
        handler[..handler.IndexOf("DelayCommand(6f")].Should().NotContain("PendingPayouts.Remove");
    }

    [Test]
    public void ShipSelection_LeavesOutCrewWhoseOwnShipIsParked()
    {
        // A crew member's hidden character resolves to their own parked ship, which nothing out here may repair, hit or
        // count as a contact.
        var actions = ReadSource("Feature", "ShipModuleDefinition", "ShipModuleActions.cs").Replace("\r\n", "\n");
        actions[actions.IndexOf("public static List<uint> GetNearbyShips(", StringComparison.Ordinal)..]
            .Should().Contain("if (!Space.IsShipInSpace(nearby) || Space.GetShipStatus(nearby) == null)");

        var volley = actions[actions.IndexOf("nearby == target || nearby == activator", StringComparison.Ordinal)..];
        volley.IndexOf("!Space.IsShipInSpace(nearby)", StringComparison.Ordinal)
            .Should().BeInRange(0, volley.IndexOf("var nearbyStatus = Space.GetShipStatus(nearby);", StringComparison.Ordinal),
                "Laser Battery's extra targets");

        var space = ReadSource("Service", "Space.cs").Replace("\r\n", "\n");
        var within = space[space.IndexOf("private static bool HasEnemyShipWithin(", StringComparison.Ordinal)..];
        within[..within.IndexOf("GetShipStatus(nearby) != null", StringComparison.Ordinal)].Should().Contain("IsShipInSpace(nearby) &&");
    }
}