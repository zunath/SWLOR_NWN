#nullable enable
using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Feature.MigrationDefinition.ServerMigration;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;
using SWLOR.NWN.Formats.Gff;

namespace SWLOR.Game.Server.Tests.Feature;

public partial class SavedDataItemSweepTests
{
    private const BaseItem Dish = (BaseItem)311;

    private static PropertyFixture ItemActivation() => Property(ItemPropertyType.CastSpell, 335, 3, 13, param1Value: 0);

    private static PropertyFixture FoodBonus(FoodItemPropertySubType subtype, int value) =>
        Property(ItemPropertyType.FoodBonus, (int)subtype, 45, value, param1Value: 0);

    private static object Food(string resref, string tag, params object[] fields) =>
        Item(resref, Dish, 16, new object[] { Text("Tag", tag), Text("UUID", resref + "-copy"), Scalar(0, "Charges", 1) }
            .Concat(fields).ToArray());

    private static List<(int Type, int Subtype, int Value)> Properties(GffStruct item) => Children(item, "PropertiesList")
        .Select(property => (Int(property, "PropertyName"), Int(property, "Subtype"), Int(property, "CostValue")))
        .ToList();

    private static (int, int, int) Saved(ItemPropertyType type, int subtype, int value) => ((int)type, subtype, value);

    private static (int, int, int) Saved(FoodItemPropertySubType subtype, int value) =>
        Saved(ItemPropertyType.FoodBonus, (int)subtype, value);

    [Test]
    public void FoodRepair_RetagsAndSwapsTheOldBaseBonusKeepingCraftedBonuses()
    {
        // A Resonant Broth made before the fix: base +1 STM Regen merged with a crafted +2, and a crafted +10 HP. The
        // blueprint now grants +1 STM Regen and +1 FP Regen.
        var original = Encode(Food("ae_broth", "ae_broth", ItemActivation(),
            FoodBonus(FoodItemPropertySubType.STMRegen, 3), FoodBonus(FoodItemPropertySubType.HP, 10)));

        _32_NextReleaseServerMigration.MigrateSavedObject(original, out var migrated).Should().BeTrue();
        var root = Read(migrated);
        Value(root, "Tag").Should().Be(_32_NextReleaseServerMigration.FoodTag);
        (Value(root, "UUID"), Int(root, "Charges")).Should().Be(("ae_broth-copy", 1));
        Properties(root).Should().Equal(
            Saved(ItemPropertyType.CastSpell, 335, 13),
            Saved(FoodItemPropertySubType.STMRegen, 3),
            Saved(FoodItemPropertySubType.HP, 10),
            Saved(FoodItemPropertySubType.FPRegen, 1));
        Children(root, "PropertiesList").Select(property => property.Type).Should().Equal(0u, 1u, 2u, 3u);

        _32_NextReleaseServerMigration.MigrateSavedObject(migrated, out var rerun).Should().BeFalse("the copy is already tagged FOOD");
        rerun.Should().BeSameAs(migrated);
    }

    [Test]
    public void FoodRepair_ReplacesTheOldBonusWithANewSubtypeAsTheEngineSavesIt()
    {
        var original = Encode(Food("bl_chowder", "bl_chowder", ItemActivation(), FoodBonus(FoodItemPropertySubType.STMRegen, 1)));

        _32_NextReleaseServerMigration.MigrateSavedObject(original, out var migrated).Should().BeTrue();
        var root = Read(migrated);
        Properties(root).Should().Equal(Saved(ItemPropertyType.CastSpell, 335, 13), Saved(FoodItemPropertySubType.HPRegen, 3),
            Saved(FoodItemPropertySubType.FPRegen, 1), Saved(FoodItemPropertySubType.STMRegen, 1));
        var added = Children(root, "PropertiesList").Last();
        (Int(added, "CostTable"), Int(added, "Param1"), Int(added, "Param1Value"), Int(added, "ChanceAppear"))
            .Should().Be((45, 255, 255, 100));
    }

    [Test]
    public void FoodRepair_LowersAnOverTunedBonusAndAddsTheNewOne()
    {
        // Bitter Fen Tea granted +4 STM Regen; the blueprint now grants +3 STM Regen and +2 FP Regen.
        var original = Encode(Food("mv_tea", "mv_tea", ItemActivation(), FoodBonus(FoodItemPropertySubType.STMRegen, 4)));

        _32_NextReleaseServerMigration.MigrateSavedObject(original, out var migrated).Should().BeTrue();
        var root = Read(migrated);
        Value(root, "Tag").Should().Be(_32_NextReleaseServerMigration.FoodTag);
        Properties(root).Should().Equal(Saved(ItemPropertyType.CastSpell, 335, 13), Saved(FoodItemPropertySubType.STMRegen, 3),
            Saved(FoodItemPropertySubType.FPRegen, 2));
    }

    [TestCase("ae_broth")]
    [TestCase("dathomir_pie")]
    [TestCase("zoni_broth")]
    public void FoodRepair_LeavesCopiesMadeAfterTheFix(string resref)
    {
        var original = Encode(Food(resref, _32_NextReleaseServerMigration.FoodTag, ItemActivation(), FoodBonus(FoodItemPropertySubType.STMRegen, 2)));

        _32_NextReleaseServerMigration.MigrateSavedObject(original, out var migrated).Should().BeFalse();
        migrated.Should().BeSameAs(original);
    }

    [Test]
    public void FoodRepair_TurnsDathomirPiePropertiesIntoFoodBonuses()
    {
        var original = Encode(Food("dathomir_pie", _32_NextReleaseServerMigration.FoodTag, ItemActivation(),
            Property(ItemPropertyType.FoodEnhancement, 64, 45, 10, param1Value: 0),
            Property(ItemPropertyType.FoodEnhancement, 29, 45, 5, param1Value: 0),
            FoodBonus(FoodItemPropertySubType.HPRegen, 2)));

        _32_NextReleaseServerMigration.MigrateSavedObject(original, out var migrated).Should().BeTrue();
        Properties(Read(migrated)).Should().Equal(
            Saved(ItemPropertyType.CastSpell, 335, 13),
            Saved(FoodItemPropertySubType.HPRegen, 6),
            Saved(FoodItemPropertySubType.ResistancePoison, 15));
        _32_NextReleaseServerMigration.MigrateSavedObject(migrated, out _).Should().BeFalse();
    }

    [Test]
    public void FoodRepair_TurnsFlapjackForceAttackIntoAnAttackBonus()
    {
        var original = Encode(Food("dan_flapjack", _32_NextReleaseServerMigration.FoodTag, ItemActivation(),
            Property(ItemPropertyType.ForceAttack, 0, 45, 15, param1Value: 0)));

        _32_NextReleaseServerMigration.MigrateSavedObject(original, out var migrated).Should().BeTrue();
        Properties(Read(migrated)).Should().Equal(Saved(ItemPropertyType.CastSpell, 335, 13), Saved(FoodItemPropertySubType.Attack, 10));
        _32_NextReleaseServerMigration.MigrateSavedObject(migrated, out _).Should().BeFalse();
    }

    [Test]
    public void FoodRepair_ReachesBaggedDishesAndCraftRecords()
    {
        var bag = Item("bag", BaseItem.LargeBox, 1, List("ItemList", Food("sf_curry", "sf_curry", ItemActivation(),
            FoodBonus(FoodItemPropertySubType.STMRegen, 1))));
        var player = new Player { HeldCraftItems = new() { Encode(bag) } };

        _32_NextReleaseServerMigration.MigrateCraftItems(player).Should().BeTrue();
        var dish = Children(Read(player.HeldCraftItems[0]), "ItemList").Single();
        Value(dish, "Tag").Should().Be(_32_NextReleaseServerMigration.FoodTag);
        Properties(dish).Should().Equal(Saved(ItemPropertyType.CastSpell, 335, 13), Saved(FoodItemPropertySubType.STM, 15),
            Saved(FoodItemPropertySubType.STMRegen, 2));
        _32_NextReleaseServerMigration.MigrateCraftItems(player).Should().BeFalse();
    }

    [Test]
    public void FoodRepair_MovesRepairedMarketListingsToFood()
    {
        var dish = new MarketItem
        {
            Data = Encode(Food("gs_potpie", "gs_potpie", ItemActivation(), FoodBonus(FoodItemPropertySubType.HP, 20))),
            Category = MarketCategoryType.Miscellaneous,
            Tag = "gs_potpie",
        };
        var pie = new MarketItem
        {
            Data = Encode(Food("dathomir_pie", _32_NextReleaseServerMigration.FoodTag, ItemActivation(),
                Property(ItemPropertyType.FoodEnhancement, 64, 45, 10, param1Value: 0))),
            Category = MarketCategoryType.Enhancement,
        };
        var common = new MarketItem
        {
            Data = Encode(Food("zoni_broth", _32_NextReleaseServerMigration.FoodTag, ItemActivation(), FoodBonus(FoodItemPropertySubType.STMRegen, 2))),
            Category = MarketCategoryType.Food,
        };

        _32_NextReleaseServerMigration.MigrateMarketListing(dish).Should().BeTrue();
        (dish.Category, dish.Tag).Should().Be((MarketCategoryType.Food, _32_NextReleaseServerMigration.FoodTag));
        Value(Read(dish.Data), "Tag").Should().Be(_32_NextReleaseServerMigration.FoodTag);
        _32_NextReleaseServerMigration.MigrateMarketListing(pie).Should().BeTrue();
        pie.Category.Should().Be(MarketCategoryType.Food);
        _32_NextReleaseServerMigration.MigrateMarketListing(common).Should().BeFalse();
        _32_NextReleaseServerMigration.MigrateMarketListing(dish).Should().BeFalse("the listing is already repaired");
    }

    [Test]
    public void FoodRepair_CharacterMigrationRepairsCarriedAndBaggedDishes()
    {
        const BindingFlags members = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var characterType = ServerAssembly.GetType("SWLOR.Game.Server.Domain.Foundation.SavedCharacter")!;
        var migrationType = ServerAssembly.GetType("SWLOR.Game.Server.Feature.MigrationDefinition.CharacterMigration._27_NextReleaseCharacterMigration")!;
        var migration = Activator.CreateInstance(migrationType, true)!;
        var record = new Player { Version = 27, CharacterFileVersion = 27 };
        var beforeRecord = JsonConvert.SerializeObject(record);
        var original = Encode(Node(0, List("ItemList",
            Food("dw_broth", "dw_broth", ItemActivation(), FoodBonus(FoodItemPropertySubType.STMRegen, 1),
                Scalar(0, "Repos_PosX", 2), Scalar(0, "Repos_Posy", 4)),
            Item("bag", BaseItem.LargeBox, 1, Text("UUID", "player-bag"),
                List("ItemList", Food("gs_potpie", "gs_potpie", ItemActivation(), FoodBonus(FoodItemPropertySubType.HP, 20)))))), "BIC ");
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
            var items = Children(Read(current), "ItemList").ToList();
            Value(items[0], "Tag").Should().Be(_32_NextReleaseServerMigration.FoodTag);
            Properties(items[0]).Should().Equal(Saved(ItemPropertyType.CastSpell, 335, 13), Saved(FoodItemPropertySubType.HP, 40),
                Saved(FoodItemPropertySubType.HPRegen, 2));
            var bagged = Children(items[1], "ItemList").Single();
            Value(bagged, "Tag").Should().Be(_32_NextReleaseServerMigration.FoodTag);
            Properties(bagged).Should().Equal(Saved(ItemPropertyType.CastSpell, 335, 13), Saved(FoodItemPropertySubType.HP, 30),
                Saved(FoodItemPropertySubType.HPRegen, 2));
            JsonConvert.SerializeObject(record).Should().Be(beforeRecord);
        }
    }

    /// <summary>
    /// The repair writes each dish's current blueprint bonus into old copies; a blueprint that changed again without the
    /// table would leave migrated copies different from newly cooked ones.
    /// </summary>
    [Test]
    public void FoodRepair_CurrentBonusesMatchTheBlueprints()
    {
        foreach (var (resref, repair) in _32_NextReleaseServerMigration.FoodRepairs)
        {
            using var uti = JsonDocument.Parse(File.ReadAllText(Path.Combine(FindRepositoryRoot(), "Module", "uti", resref + ".uti.json")));
            var root = uti.RootElement;
            root.GetProperty("Tag").GetProperty("value").GetString().Should().Be(_32_NextReleaseServerMigration.FoodTag, resref);
            var bonuses = root.GetProperty("PropertiesList").GetProperty("value").EnumerateArray()
                .Where(property => property.GetProperty("PropertyName").GetProperty("value").GetInt32() == (int)ItemPropertyType.FoodBonus)
                .Select(property => new _32_NextReleaseServerMigration.FoodProperty(ItemPropertyType.FoodBonus,
                    property.GetProperty("Subtype").GetProperty("value").GetInt32(),
                    property.GetProperty("CostValue").GetProperty("value").GetInt32()))
                .ToList();
            bonuses.Should().BeEquivalentTo(repair.Current, resref);
        }
    }
}
