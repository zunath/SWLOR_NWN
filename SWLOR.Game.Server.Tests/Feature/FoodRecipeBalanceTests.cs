using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.World;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Feature;

public class FoodRecipeBalanceTests : SkillFacadeFixture
{
    public static IEnumerable<TestCaseData> FoodRecipes() => WithFacades(() => typeof(IRecipeListDefinition).Assembly.GetTypes()
        .Where(type => typeof(IRecipeListDefinition).IsAssignableFrom(type) && !type.IsInterface && !type.IsAbstract)
        .SelectMany(type => ((IRecipeListDefinition)Activator.CreateInstance(type)!).BuildRecipes())
        .Where(pair => pair.Value.IsActive && pair.Value.Category == RecipeCategoryType.Food)
        .Select(pair => new TestCaseData(pair.Value).SetName($"FoodBudget_{pair.Key}"))
        .ToList());

    // Some Cooking recipes make fishing bait (Peeled Crayfish, Sliced Cod): bait is loaded into a rod by resref, keeps
    // its own tag so it stacks with store-bought bait, and is not eaten.
    private static readonly HashSet<string> BaitResrefs = typeof(FishingBaitType).GetFields(BindingFlags.Public | BindingFlags.Static)
        .SelectMany(field => field.GetCustomAttribute<FishingBaitAttribute>()?.Resrefs ?? new List<string>())
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<TestCaseData> EdibleFoodRecipes() => FoodRecipes()
        .Where(data => !BaitResrefs.Contains(((RecipeDetail)data.Arguments[0]!).Resref))
        .Select(data => new TestCaseData(data.Arguments[0]).SetName(data.TestName!.Replace("FoodBudget_", "Edible_")));

    [Test]
    public void EdibleFoodRecipes_ExcludeOnlyBait()
    {
        FoodRecipes().Count().Should().BeGreaterThan(EdibleFoodRecipes().Count(), "the cooked bait recipes are excluded");
        BaitResrefs.Should().Contain(new[] { "peeled_crayfish", "sliced_cod" });
    }

    [TestCaseSource(nameof(EdibleFoodRecipes))]
    public void FoodRecipeOutput_IsTaggedFoodAndCanBeEaten(RecipeDetail recipe)
    {
        using var document = ReadBlueprint(recipe.Resref);
        var root = document.RootElement;
        root.GetProperty("Tag").GetProperty("value").GetString().Should().Be("FOOD",
            $"{recipe.Resref}: the item system handles eating by the FOOD tag, so any other tag makes the dish do nothing");

        var properties = root.GetProperty("PropertiesList").GetProperty("value").EnumerateArray().ToList();
        properties.Should().Contain(property => Value(property, "PropertyName") == 15 && Value(property, "Subtype") == 335,
            $"{recipe.Resref}: the Cast Spell: Item Activation property puts the use action on the dish");
        properties.Should().Contain(property => Value(property, "PropertyName") == 106,
            $"{recipe.Resref}: a dish grants at least one Food Bonus");
    }

    [TestCaseSource(nameof(FoodRecipes))]
    public void FoodBonuses_StayWithinAttributeAndRegenerationBudgets(RecipeDetail recipe)
    {
        var bonuses = ReadBonuses(recipe.Resref);
        var attributes = new[] { FoodItemPropertySubType.Might, FoodItemPropertySubType.Vitality,
            FoodItemPropertySubType.Perception, FoodItemPropertySubType.Willpower,
            FoodItemPropertySubType.Agility, FoodItemPropertySubType.Social };
        var attributeTotal = bonuses.Where(pair => attributes.Contains(pair.Key)).Sum(pair => pair.Value);

        attributeTotal.Should().BeLessThanOrEqualTo(2, $"{recipe.Resref}: dedicated attribute foods grant two total points");
        if (bonuses.Keys.Except(attributes).Any())
            attributeTotal.Should().BeLessThanOrEqualTo(1, $"{recipe.Resref}: mixed-purpose food trades attribute potency for other bonuses");

        var tier = Math.Min(5, (recipe.Level + 9) / 10);
        foreach (var regeneration in new[] { FoodItemPropertySubType.HPRegen, FoodItemPropertySubType.FPRegen, FoodItemPropertySubType.STMRegen })
            bonuses.GetValueOrDefault(regeneration).Should().BeLessThanOrEqualTo(tier + 1,
                $"{recipe.Resref}: regeneration follows the food tier, allowing one extra point for specialty food");
        bonuses.GetValueOrDefault(FoodItemPropertySubType.RestRegen).Should().BeLessThanOrEqualTo(tier * 2,
            $"{recipe.Resref}: rest regeneration must not exceed the tier's dedicated meatball food");
    }

    [Test]
    public void CartelCakes_RewardRareIngredientsWithCompetitiveCombatBonuses()
    {
        var cakes = ReadBonuses("cartel_cakes");
        var broth = ReadBonuses("zoni_broth");
        var hybridFood = ReadBonuses("cooked_yayin");

        cakes.GetValueOrDefault(FoodItemPropertySubType.HP).Should()
            .BeGreaterThanOrEqualTo(hybridFood[FoodItemPropertySubType.HP],
                "the learned capstone recipe should offer HP comparable to other high-tier mixed foods");
        cakes.GetValueOrDefault(FoodItemPropertySubType.STMRegen).Should()
            .BeGreaterThan(broth[FoodItemPropertySubType.STMRegen],
                "the harder-to-source cakes should improve combat stamina recovery over Zoni Broth");
    }

    private static JsonDocument ReadBlueprint(string resref) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(FindRoot(), "Module", "uti", $"{resref}.uti.json")));

    private static Dictionary<FoodItemPropertySubType, int> ReadBonuses(string resref)
    {
        using var document = ReadBlueprint(resref);
        return document.RootElement.GetProperty("PropertiesList").GetProperty("value").EnumerateArray()
            .Where(property => Value(property, "PropertyName") == 106)
            .GroupBy(property => (FoodItemPropertySubType)Value(property, "Subtype"))
            .ToDictionary(group => group.Key, group => group.Sum(property => Value(property, "CostValue")));
    }

    private static int Value(JsonElement element, string name) => element.GetProperty(name).GetProperty("value").GetInt32();

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
