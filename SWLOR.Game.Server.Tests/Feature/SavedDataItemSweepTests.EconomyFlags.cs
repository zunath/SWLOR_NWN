#nullable enable
using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.MigrationDefinition;
using SWLOR.Game.Server.Feature.MigrationDefinition.ServerMigration;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Feature;

public partial class SavedDataItemSweepTests
{
    private const BaseItem ThinStackable = (BaseItem)538;
    private const BaseItem SmallStackable = (BaseItem)536;

    private static object EconomyFlag() =>
        Node(0, Text("Name", ItemService.NoEconomyVariable), Scalar(4, "Type", 1), Scalar(5, "Value", 1));

    private static object Supply(string resref, string id, params object[] locals) =>
        Item(resref, resref.StartsWith("lth_") ? ThinStackable : SmallStackable, 182,
            Scalar(2, "StackSize", 46), Text("UUID", id), List("VarTable", locals));

    [TestCase("lth_perfect")]
    [TestCase("fiberp_perfect")]
    [TestCase("elec_perfect")]
    public void StaleEconomyFlag_IsRemovedAndOtherLocalsStay(string resref)
    {
        var original = Encode(Supply(resref, "flagged",
            Node(0, Text("Name", "CRAFTER"), Scalar(4, "Type", 1), Scalar(5, "Value", 7)), EconomyFlag()));

        _32_NextReleaseServerMigration.MigrateSavedObject(original, out var migrated).Should().BeTrue();
        var root = Read(migrated);
        Locals(root).Should().Equal(("CRAFTER", 7));
        (Value(root, "UUID"), Int(root, "StackSize")).Should().Be(("flagged", 46));

        _32_NextReleaseServerMigration.MigrateSavedObject(migrated, out var rerun).Should().BeFalse("the flag is already gone");
        rerun.Should().BeSameAs(migrated);
    }

    [Test]
    public void StaleEconomyFlag_LeavesAnEmptyLocalListAsTheEngineSavesIt()
    {
        _32_NextReleaseServerMigration.MigrateSavedObject(Encode(Supply("lth_perfect", "only-flag", EconomyFlag())), out var migrated)
            .Should().BeTrue();
        Children(Read(migrated), "VarTable").Should().BeEmpty();
    }

    [TestCase("lth_high")]
    [TestCase("herb_x")]
    [TestCase("kyber_token")]
    [TestCase("tpistol_spare")]
    public void StaleEconomyFlag_StaysOnEveryOtherItem(string resref)
    {
        // Kyber Tokens keep their (correct) blueprint flag; Twin Pistol spares and Power Glove companions set it at runtime.
        var original = Encode(Supply(resref, "kept", EconomyFlag()));
        _32_NextReleaseServerMigration.MigrateSavedObject(original, out var migrated).Should().BeFalse();
        migrated.Should().BeSameAs(original);
    }

    [Test]
    public void StaleEconomyFlag_TraversesBagsDroidsAndSavedCreatures()
    {
        var droid = new JObject
        {
            ["Inventory"] = new JObject { ["owned-id"] = Encode(Supply("elec_perfect", "droid-carried", EconomyFlag())) },
            ["Name"] = "Retained droid",
        };
        var controller = Item("droid_ctrl", (BaseItem)24, 1, List("VarTable", Node(0,
            Text("Name", "CONSTRUCTED_DROID"), Scalar(4, "Type", 3), Text("Value", droid.ToString(Formatting.None)))));
        var bag = Item("bag", BaseItem.LargeBox, 1, List("ItemList", Supply("fiberp_perfect", "nested", EconomyFlag()), controller));
        var original = Encode(Node(0, Text("Tag", "saved-npc"),
            List("ItemList", bag, Supply("lth_perfect", "top", EconomyFlag()))), "UTC ");

        _32_NextReleaseServerMigration.MigrateSavedObject(original, out var migrated).Should().BeTrue();
        var carried = Children(Read(migrated), "ItemList").ToList();
        Locals(carried[1]).Should().BeEmpty();
        var nested = Children(carried[0], "ItemList").ToList();
        Locals(nested[0]).Should().BeEmpty();
        Value(nested[0], "UUID").Should().Be("nested");
        var converted = JObject.Parse((string)Value(Children(nested[1], "VarTable").Single(), "Value"));
        converted["Name"]!.Value<string>().Should().Be("Retained droid");
        Locals(Read((string)converted["Inventory"]!["owned-id"]!)).Should().BeEmpty();
        _32_NextReleaseServerMigration.MigrateSavedObject(migrated, out _).Should().BeFalse();
    }

    [Test]
    public void StaleEconomyFlag_IsRemovedFromCraftRecords()
    {
        string Flagged(string id) => Encode(Supply("lth_perfect", id, EconomyFlag()));
        var unrelated = Encode(Supply("kyber_token", "token", EconomyFlag()));
        var player = new Player
        {
            ActiveCraftSession = new CraftSessionRecord { Components = new() { Flagged("component"), unrelated } },
            HeldCraftItems = new() { Flagged("held") },
            PendingCraftReturns = new() { new PendingCraftReturn { Sequence = 3, Items = new() { Flagged("returned") } } },
        };

        _32_NextReleaseServerMigration.MigrateCraftItems(player).Should().BeTrue();
        Locals(Read(player.ActiveCraftSession.Components[0])).Should().BeEmpty();
        player.ActiveCraftSession.Components[1].Should().BeSameAs(unrelated);
        Locals(Read(player.HeldCraftItems[0])).Should().BeEmpty();
        Locals(Read(player.PendingCraftReturns[0].Items[0])).Should().BeEmpty();
        _32_NextReleaseServerMigration.MigrateCraftItems(player).Should().BeFalse();
    }

    [Test]
    public void StaleEconomyFlag_CharacterMigrationCleansCarriedWornAndBaggedCopies()
    {
        const BindingFlags members = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var characterType = ServerAssembly.GetType("SWLOR.Game.Server.Domain.Foundation.SavedCharacter")!;
        var migrationType = ServerAssembly.GetType("SWLOR.Game.Server.Feature.MigrationDefinition.CharacterMigration._27_NextReleaseCharacterMigration")!;
        var migration = Activator.CreateInstance(migrationType, true)!;
        var record = new Player { Version = 27, CharacterFileVersion = 27 };
        var beforeRecord = JsonConvert.SerializeObject(record);
        var original = Encode(Node(0,
            List("ItemList",
                Item("lth_perfect", ThinStackable, 182, Scalar(2, "StackSize", 46), Text("UUID", "flagged"),
                    Scalar(0, "Repos_PosX", 2), Scalar(0, "Repos_Posy", 4), List("VarTable", EconomyFlag())),
                Supply("lth_perfect", "plain"),
                Item("bag", BaseItem.LargeBox, 1, Text("UUID", "player-bag"),
                    List("ItemList", Supply("fiberp_perfect", "bagged", EconomyFlag())))),
            List("Equip_ItemList", Supply("elec_perfect", "worn", EconomyFlag()))), "BIC ");
        var current = original;
        for (var pass = 0; pass < 3; pass++)
        {
            var character = Activator.CreateInstance(characterType, members, null,
                new object[] { SavedCharacterTestData.Current(), Convert.FromBase64String(current), record }, null)!;
            characterType.GetProperty("AppliesRecordEffects", members)!.SetValue(character, false);
            migrationType.GetMethod("Migrate")!.Invoke(migration, new[] { character });
            var migrated = Convert.ToBase64String((byte[])characterType.GetMethod("Serialize")!.Invoke(character, null)!);
            if (pass == 0) migrated.Should().NotBe(current);
            else migrated.Should().Be(current);
            current = migrated;
            var root = Read(current);
            var items = Children(root, "ItemList").ToList();
            items.Take(2).Select(Locals).Should().AllSatisfy(locals => locals.Should().BeEmpty(), "both stacks now match");
            Value(items[0], "UUID").Should().Be("flagged");
            Locals(Children(items[2], "ItemList").Single()).Should().BeEmpty();
            Locals(Children(root, "Equip_ItemList").Single()).Should().BeEmpty();
            JsonConvert.SerializeObject(record).Should().Be(beforeRecord);
        }
    }

    /// <summary>
    /// New copies take their locals from the blueprint, so a blueprint that carried the flag again would bring the
    /// stacking split back: migrated copies would no longer stack with new ones.
    /// </summary>
    [Test]
    public void StaleEconomyFlag_CleanedBlueprintsDoNotCarryIt()
    {
        foreach (var resref in _32_NextReleaseServerMigration.StaleEconomyFlagResrefs())
        {
            using var uti = JsonDocument.Parse(File.ReadAllText(Path.Combine(FindRepositoryRoot(), "Module", "uti", resref + ".uti.json")));
            var hasFlag = uti.RootElement.TryGetProperty("VarTable", out var table) &&
                          table.GetProperty("value").EnumerateArray().Any(entry =>
                              entry.GetProperty("Name").GetProperty("value").GetString() == ItemService.NoEconomyVariable);
            hasFlag.Should().BeFalse(resref);
        }
    }
}
