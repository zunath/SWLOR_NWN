using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Fabricator;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;
using SWLOR.NWN.API.Testing;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>
/// Unit tests of the crafting instance: the engine is a recording fake, the database an in-memory one and the neighbouring
/// services scripted stand-ins, so no server is needed.
/// </summary>
[TestFixture]
public class CraftServiceTests
{
    private const uint PlayerObject = 1001;

    private PlayerEngine _engine = null!;
    private FakeEventsPlugin _events = null!;
    private FakeItemPropertyPlugin _itemProperties = null!;
    private readonly List<IDisposable> _scopes = new();
    private InMemoryDBService _db = null!;
    private ScriptedProxy _cacheScript = null!;
    private ScriptedProxy _itemScript = null!;
    private CraftService _service = null!;
    private FacadeContainer _facades = null!;
    private readonly Dictionary<PerkType, int> _perkLevels = new();

    [OneTimeSetUp]
    public void LoadTheSkills()
    {
        // The resistance encoding is reached through the Resistance facade, which needs a container.
        _facades = new FacadeContainer();
        using (_facades.Install())
        using (new PlayerEngine())
        using (EventsPluginRuntime.Override(new FakeEventsPlugin()))
        {
            Skill.CacheData();
            Skill.CacheXPChartData();
        }
    }

    [OneTimeTearDown]
    public void DisposeTheFacades() => _facades.Dispose();

    [SetUp]
    public void SetUp()
    {
        _scopes.Add(_facades.Install());
        _engine = new PlayerEngine();
        _events = new FakeEventsPlugin();
        _itemProperties = new FakeItemPropertyPlugin();
        _scopes.Add(EventsPluginRuntime.Override(_events));
        _scopes.Add(ItemPropertyPluginRuntime.Override(_itemProperties));
        _db = new InMemoryDBService();
        var cache = ScriptedProxy.Create<ICacheService>(out _cacheScript);
        var item = ScriptedProxy.Create<IItemInventoryService>(out _itemScript);
        _perkLevels.Clear();
        var perk = ScriptedProxy.Create<IPerkService>(out var perkScript);
        perkScript.On("GetPerkLevel", args => _perkLevels.GetValueOrDefault((PerkType)args[1]!));
        _service = new CraftService(cache, _db, item, new CraftEnhancementPropertyService(FacadeForwarder.For<IResistanceService>()), FacadeForwarder.For<ISkillService>(), FacadeForwarder.For<ISkillXPService>(), FacadeForwarder.For<ICraftRankMilestonesService>(), FacadeForwarder.For<INamedAnimationService>(), FacadeForwarder.For<ICraftEnhancementReaderService>(), perk);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var scope in _scopes)
            scope.Dispose();
        _scopes.Clear();
        _engine.Dispose();
    }

    private RecipeDetail AddRecipe(
        RecipeType type,
        SkillType skill = SkillType.Fabrication,
        RecipeCategoryType category = RecipeCategoryType.Uncategorized,
        RecipeEnhancementType enhancement = RecipeEnhancementType.None,
        int level = 10,
        bool active = true)
    {
        var recipe = new RecipeDetail
        {
            Skill = skill,
            Category = category,
            EnhancementType = enhancement,
            Level = level,
            IsActive = active,
            Resref = "test_item"
        };
        _service.GetAllRecipes()[type] = recipe;
        return recipe;
    }

    private static T Only<T>(IEnumerable<T> values) => values.Should().ContainSingle().Subject;

    // ---- the caches

    [Test]
    public void A_new_instance_knows_no_recipes()
    {
        _service.GetAllRecipes().Should().BeEmpty();
        _service.GetAllResearchableRecipes().Should().BeEmpty();
        _service.GetAllCategories().Should().BeEmpty();
    }

    [Test]
    public void Each_instance_keeps_its_own_recipes()
    {
        AddRecipe(RecipeType.VenomCoating1);

        var other = new CraftService(
            ScriptedProxy.Create<ICacheService>(out _),
            _db,
            ScriptedProxy.Create<IItemInventoryService>(out _),
            new CraftEnhancementPropertyService(FacadeForwarder.For<IResistanceService>()), FacadeForwarder.For<ISkillService>(), FacadeForwarder.For<ISkillXPService>(), FacadeForwarder.For<ICraftRankMilestonesService>(), FacadeForwarder.For<INamedAnimationService>(), FacadeForwarder.For<ICraftEnhancementReaderService>(), FacadeForwarder.For<IPerkService>());

        other.RecipeExists(RecipeType.VenomCoating1).Should().BeFalse();
        _service.RecipeExists(RecipeType.VenomCoating1).Should().BeTrue();
    }

    [Test]
    public void The_instance_owns_the_objects_the_minigames_keep()
    {
        var other = new CraftService(
            ScriptedProxy.Create<ICacheService>(out _),
            _db,
            ScriptedProxy.Create<IItemInventoryService>(out _),
            new CraftEnhancementPropertyService(FacadeForwarder.For<IResistanceService>()), FacadeForwarder.For<ISkillService>(), FacadeForwarder.For<ISkillXPService>(), FacadeForwarder.For<ICraftRankMilestonesService>(), FacadeForwarder.For<INamedAnimationService>(), FacadeForwarder.For<ICraftEnhancementReaderService>(), FacadeForwarder.For<IPerkService>());

        _service.SessionWorld.Should().NotBeNull().And.BeSameAs(_service.SessionWorld).And.NotBeSameAs(other.SessionWorld);
        _service.QuickCraftWorld.Should().NotBeNull().And.BeSameAs(_service.QuickCraftWorld).And.NotBeSameAs(other.QuickCraftWorld);
    }

    [Test]
    public void CacheData_loads_the_categories_the_recipes_and_the_enhancement_sub_types()
    {
        _service.CacheData();

        _service.GetAllRecipes().Should().NotBeEmpty();
        _service.GetAllRecipes().Keys.Should().Contain(RecipeType.VenomCoating1);
        _service.GetAllCategories().Should().NotBeEmpty();
        _service.GetAllCategories().Values.Should().OnlyContain(category => category.IsActive);
        _service.GetEnhancementSubType(EnhancementSubType.DefensePhysical).Name.Should().Be("Defense - Physical");
    }

    [Test]
    public void CacheData_marks_researchable_recipes_and_lists_them_by_skill_and_category()
    {
        _service.CacheData();

        var researchable = _service.GetAllResearchableRecipes();

        researchable.Should().NotBeEmpty();
        researchable.Values.Should().OnlyContain(recipe =>
            recipe.EnhancementType == RecipeEnhancementType.Weapon ||
            recipe.EnhancementType == RecipeEnhancementType.Armor ||
            recipe.EnhancementType == RecipeEnhancementType.Food);
        foreach (var recipe in researchable.Values.Take(25))
        {
            _service.GetAllResearchableRecipesBySkill(recipe.Skill).Values.Should().Contain(recipe);
            _service.GetResearchableRecipesBySkillAndCategory(recipe.Skill, recipe.Category).Values.Should().Contain(recipe);
        }
    }

    [Test]
    public void CacheData_lists_every_recipe_under_its_skill_and_category()
    {
        _service.CacheData();

        foreach (var (type, recipe) in _service.GetAllRecipes().Take(50))
        {
            _service.GetAllRecipesBySkill(recipe.Skill).Should().ContainKey(type);
            _service.GetRecipesBySkillAndCategory(recipe.Skill, recipe.Category).Should().ContainKey(type);
        }
    }

    [Test]
    public void CacheData_remembers_the_components_of_the_active_recipes()
    {
        _service.CacheData();
        var recipe = _service.GetAllRecipes().Values.First(r => r.IsActive && r.Components.Count > 0);
        var resref = recipe.Components.Keys.First();

        _engine.Engine.SetReturn("GetResRef", resref);

        _service.IsItemComponent(OBJECT_INVALID_FOR_TESTS).Should().BeTrue();
    }

    private const uint OBJECT_INVALID_FOR_TESTS = 2002;

    [Test]
    public void IsItemComponent_is_false_for_a_resref_no_recipe_uses()
    {
        _engine.Engine.SetReturn("GetResRef", "not_a_component");

        _service.IsItemComponent(OBJECT_INVALID_FOR_TESTS).Should().BeFalse();
    }

    [Test]
    public void IsResearchableRecipe_is_the_private_rule_the_simulator_reads_by_name()
    {
        var method = typeof(CraftService).GetMethod("IsResearchableRecipe", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        method.Should().NotBeNull("SWLOR.CraftSim's ServerResearchRules finds the rule by this name");

        foreach (var type in Enum.GetValues<RecipeEnhancementType>())
        {
            var expected = type is RecipeEnhancementType.Weapon or RecipeEnhancementType.Armor or RecipeEnhancementType.Food;
            method!.Invoke(_service, new object[] { new RecipeDetail { EnhancementType = type } }).Should().Be(expected, type.ToString());
        }
    }

    // ---- lookups

    [Test]
    public void GetRecipe_returns_the_registered_recipe_and_fails_for_an_unknown_one()
    {
        var recipe = AddRecipe(RecipeType.VenomCoating1);

        _service.GetRecipe(RecipeType.VenomCoating1).Should().BeSameAs(recipe);
        var get = () => _service.GetRecipe(RecipeType.Invalid);
        get.Should().Throw<KeyNotFoundException>();
    }

    [Test]
    public void GetAllRecipes_hands_out_the_cache_itself()
    {
        var recipe = AddRecipe(RecipeType.VenomCoating1);

        _service.GetAllRecipes().Should().ContainKey(RecipeType.VenomCoating1).WhoseValue.Should().BeSameAs(recipe);
    }

    [Test]
    public void GetRecipesBySkillAndCategory_is_empty_for_an_unknown_skill_or_category()
    {
        _service.GetRecipesBySkillAndCategory(SkillType.Fabrication, RecipeCategoryType.Uncategorized).Should().BeEmpty();
        _service.GetResearchableRecipesBySkillAndCategory(SkillType.Fabrication, RecipeCategoryType.Uncategorized).Should().BeEmpty();
        _service.GetRecipeCategoriesBySkill(SkillType.Fabrication).Should().BeEmpty();
    }

    [Test]
    public void GetRecipeLevelDetail_reads_the_level_chart()
    {
        var detail = _service.GetRecipeLevelDetail(1);

        detail.Should().NotBeNull();
        detail.Should().BeEquivalentTo(new RecipeLevelChart().GetByLevel(1));
    }

    [TestCase(1)]
    [TestCase(25)]
    [TestCase(45)]
    public void CreateFabricatorSetup_takes_the_progress_of_the_recipe_level_from_the_level_chart(int level)
    {
        var recipe = new RecipeDetail { Level = level, Skill = SkillType.Fabrication };

        var setup = _service.CreateFabricatorSetup(recipe, 30, 4, 5, 6, 2);

        var expected = new FabricatorSetup(null, level, _service.GetRecipeLevelDetail(level).Progress, 30, 4, 5, 6, 2);
        setup.RecipeLevel.Should().Be(level);
        setup.BaseWork.Should().Be(expected.BaseWork);
        setup.MaxProgress.Should().Be(expected.MaxProgress);
        setup.MaxCp.Should().Be(expected.MaxCp);
        setup.EnhancementProgressPenalty.Should().Be(2);
        setup.Parameters.Should().BeEquivalentTo(FabricatorParameters.Fallback, "a recipe with no Fabricator parameters plays with the fallback");
    }

    [Test]
    public void CreateFabricatorSetup_plays_a_recipe_with_the_parameters_it_carries()
    {
        var parameters = new FabricatorParameters(30, 30, 33, 33, 10);
        var recipe = new RecipeDetail { Level = 10, MinigameParameters = parameters };

        _service.CreateFabricatorSetup(recipe, 10, 0, 0, 0).Parameters.Should().BeSameAs(parameters);
    }

    [Test]
    public void CreateFabricatorSetup_refuses_a_missing_recipe()
    {
        var create = () => _service.CreateFabricatorSetup(null!, 10, 0, 0, 0);

        create.Should().Throw<ArgumentNullException>().WithParameterName("recipe");
    }

    [Test]
    public void ReadEnhancement_is_the_read_of_the_enhancement_reader_the_instance_was_given()
    {
        var reading = new CraftEnhancementReading { ProgressPenalty = 4 };
        var reader = ScriptedProxy.Create<ICraftEnhancementReaderService>(out var readerScript);
        readerScript.On("Read", _ => reading);
        var craft = new CraftService(
            ScriptedProxy.Create<ICacheService>(out _),
            _db,
            ScriptedProxy.Create<IItemInventoryService>(out _),
            new CraftEnhancementPropertyService(FacadeForwarder.For<IResistanceService>()), FacadeForwarder.For<ISkillService>(), FacadeForwarder.For<ISkillXPService>(), FacadeForwarder.For<ICraftRankMilestonesService>(), FacadeForwarder.For<INamedAnimationService>(), reader, FacadeForwarder.For<IPerkService>());
        var recipe = new RecipeDetail();

        craft.ReadEnhancement(77u, recipe).Should().BeSameAs(reading);

        readerScript.Calls.Should().ContainSingle(call => call.Member == "Read" && (uint)call.Arguments[0]! == 77u && ReferenceEquals(call.Arguments[1], recipe));
    }

    [Test]
    public void The_instance_builds_its_worlds_with_itself_so_neither_reads_a_static_lookup()
    {
        var quick = typeof(NwnQuickCraftWorld).GetField("_craft", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var session = typeof(NwnCraftSessionWorld).GetField("_craft", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

        quick.GetValue(_service.QuickCraftWorld).Should().BeSameAs(_service);
        session.GetValue(_service.SessionWorld).Should().BeSameAs(_service);
    }

    // ---- skill rank and XP

    [TestCase(40, 37)]
    [TestCase(10, 7)]
    [TestCase(3, 0)]
    [TestCase(0, 0)]
    public void GetRequiredSkillRankForRecipe_unlocks_three_ranks_below_the_recipe_level(int level, int expected)
    {
        _service.GetRequiredSkillRankForRecipe(new RecipeDetail { Level = level }).Should().Be(expected);
    }

    [Test]
    public void GetBaseRecipeXP_uses_the_delta_curve_without_a_practice_limit()
    {
        var recipe = new RecipeDetail { Level = 12 };

        for (var rank = 0; rank <= 30; rank += 5)
            _service.GetBaseRecipeXP(recipe, rank).Should().Be(SkillXP.GetDeltaXP(recipe.Level - rank));
    }

    [Test]
    public void GetBaseRecipeXP_uses_the_practice_curve_with_a_practice_limit()
    {
        var recipe = new RecipeDetail { Level = 12, PracticeRankLimit = 15 };

        for (var rank = 0; rank <= 20; rank += 5)
            _service.GetBaseRecipeXP(recipe, rank).Should().Be(SkillXP.GetPracticeXP(recipe.Level, rank, 15));
    }

    // ---- requirements

    // A perk requirement the scripted perk service meets (the player has the perk at the level) or fails (it has no level).
    private RecipePerkRequirement PerkRequirement(string name, bool met)
    {
        var perkType = met ? PerkType.DNAManipulation : PerkType.IncubationManagement;
        _perkLevels[PerkType.DNAManipulation] = 1;
        _perkLevels[PerkType.IncubationManagement] = 0;
        return new RecipePerkRequirement(perkType, 1, name);
    }

    private void GivePlayerRank(SkillType skill, int rank)
    {
        var player = new Player { Id = PlayerEngine.PlayerId };
        player.Skills[skill] = new PlayerSkill { Rank = rank };
        _db.With(player);
    }

    [Test]
    public void CanPlayerCraftRecipe_is_true_when_the_rank_is_high_enough_and_every_requirement_passes()
    {
        var recipe = AddRecipe(RecipeType.VenomCoating1, level: 10);
        recipe.Requirements.Add(PerkRequirement("Luck", true));
        GivePlayerRank(recipe.Skill, 7);

        _service.CanPlayerCraftRecipe(PlayerObject, RecipeType.VenomCoating1).Should().BeTrue();
    }

    [Test]
    public void CanPlayerCraftRecipe_is_false_when_the_rank_is_too_low()
    {
        AddRecipe(RecipeType.VenomCoating1, level: 10);
        GivePlayerRank(SkillType.Fabrication, 6);

        _service.CanPlayerCraftRecipe(PlayerObject, RecipeType.VenomCoating1).Should().BeFalse();
    }

    [Test]
    public void CanPlayerCraftRecipe_is_false_when_a_requirement_fails()
    {
        var recipe = AddRecipe(RecipeType.VenomCoating1, level: 3);
        recipe.Requirements.Add(PerkRequirement("Luck", true));
        recipe.Requirements.Add(PerkRequirement("Skill", false));
        GivePlayerRank(recipe.Skill, 7);

        _service.CanPlayerCraftRecipe(PlayerObject, RecipeType.VenomCoating1).Should().BeFalse();
    }

    [Test]
    public void CanPlayerCraftRecipe_is_false_without_a_player_record()
    {
        AddRecipe(RecipeType.VenomCoating1, level: 3);

        _service.CanPlayerCraftRecipe(PlayerObject, RecipeType.VenomCoating1).Should().BeFalse();
    }

    [Test]
    public void CanPlayerCraftRecipe_skips_the_rank_check_for_a_recipe_anyone_may_craft()
    {
        var recipe = AddRecipe(RecipeType.VenomCoating1, level: 3);
        GivePlayerRank(recipe.Skill, 0);

        _service.CanPlayerCraftRecipe(PlayerObject, RecipeType.VenomCoating1).Should().BeTrue();
    }

    // ---- the recipe window

    [Test]
    public void BuildRecipeDetail_lists_the_sections_of_a_recipe()
    {
        var recipe = AddRecipe(RecipeType.VenomCoating1, level: 3);
        recipe.Components["comp_a"] = 2;
        recipe.EffectLines.Add("Poisons the target.");
        recipe.PracticeRankLimit = 15;
        recipe.Requirements.Add(PerkRequirement("Luck", false));
        _cacheScript.On("GetItemNameByResref", args => "Component A");
        _itemScript.On("BuildItemPropertyList", args => new SWLOR.Game.Server.Domain.UI.GuiBindingList<string> { "+1 Stuff" });

        var (lines, colors) = _service.BuildRecipeDetail(PlayerObject, RecipeType.VenomCoating1, null);

        lines.Should().ContainInOrder(
            "[COMPONENTS]", "2x Component A", string.Empty,
            "[REQUIREMENTS]", $"{Skill.GetSkillDetails(SkillType.Fabrication).Name} rank 0", $"Trains {Skill.GetSkillDetails(SkillType.Fabrication).Name} up to rank 15", "Requires Luck 1.", string.Empty,
            "[EFFECT]", "Poisons the target.", string.Empty,
            "[PROPERTIES]", "+1 Stuff", string.Empty);
        lines.Should().NotContain("[BLUEPRINT]");
        colors.Count.Should().Be(lines.Count);
        _engine.Engine.CallsTo("CreateItemOnObject").Should().ContainSingle();
        _engine.Engine.CallsTo("DestroyObject").Should().ContainSingle();
    }

    [Test]
    public void BuildRecipeDetail_adds_the_blueprint_section_for_a_blueprint()
    {
        AddRecipe(RecipeType.VenomCoating1, level: 3);
        _cacheScript.On("GetItemNameByResref", args => "x");
        _itemScript.On("BuildItemPropertyList", args => new SWLOR.Game.Server.Domain.UI.GuiBindingList<string>());
        var blueprint = new BlueprintDetail
        {
            Recipe = RecipeType.VenomCoating1,
            Level = 2,
            LicensedRuns = 3,
            ItemBonuses = 1,
            CreditReduction = 10,
            EnhancementSlots = 2
        };

        var (lines, _) = _service.BuildRecipeDetail(PlayerObject, RecipeType.VenomCoating1, blueprint);

        lines.Should().ContainInOrder("[BLUEPRINT]", "Licensed Runs x3", "Stat Bonus x1", "Price Reduced -10%", "Bonus Enhancements x2");
    }

    [Test]
    public void BuildRecipeDetail_says_no_bonuses_for_a_level_zero_blueprint()
    {
        AddRecipe(RecipeType.VenomCoating1, level: 3);
        _cacheScript.On("GetItemNameByResref", args => "x");
        _itemScript.On("BuildItemPropertyList", args => new SWLOR.Game.Server.Domain.UI.GuiBindingList<string>());

        var (lines, _) = _service.BuildRecipeDetail(PlayerObject, RecipeType.VenomCoating1, new BlueprintDetail { Recipe = RecipeType.VenomCoating1 });

        lines.Should().ContainInOrder("[BLUEPRINT]", "No Bonuses");
    }

    [Test]
    public void BuildRecipeDetail_colours_a_failed_requirement_red()
    {
        var recipe = AddRecipe(RecipeType.VenomCoating1, level: 3);
        recipe.Requirements.Add(PerkRequirement("Luck", false));
        _cacheScript.On("GetItemNameByResref", args => "x");
        _itemScript.On("BuildItemPropertyList", args => new SWLOR.Game.Server.Domain.UI.GuiBindingList<string>());

        var (lines, colors) = _service.BuildRecipeDetail(PlayerObject, RecipeType.VenomCoating1, null);

        var index = lines.ToList().IndexOf("Requires Luck 1.");
        colors[index].Should().BeEquivalentTo(SWLOR.Game.Server.Domain.UI.Component.GuiColor.Red);
    }

    // ---- items

    [Test]
    public void IsItemRecipe_compares_the_tag_ignoring_case()
    {
        _engine.Engine.SetReturn("GetTag", "RECIPE");
        _service.IsItemRecipe(PlayerObject).Should().BeTrue();

        _engine.Engine.SetReturn("GetTag", "other");
        _service.IsItemRecipe(PlayerObject).Should().BeFalse();
    }

    [Test]
    public void IsItemEnhancement_is_true_when_the_item_carries_an_enhancement_property()
    {
        _engine.Engine.SetReturnSequence("GetIsItemPropertyValid", true, true, false);
        _engine.Engine.SetReturnSequence("GetItemPropertyType", ItemPropertyType.Accuracy, ItemPropertyType.FoodEnhancement);

        _service.IsItemEnhancement(PlayerObject).Should().BeTrue();
    }

    [Test]
    public void IsItemEnhancement_is_false_for_an_item_without_one()
    {
        _engine.Engine.SetReturnSequence("GetIsItemPropertyValid", true, false);
        _engine.Engine.SetReturnSequence("GetItemPropertyType", ItemPropertyType.Accuracy);

        _service.IsItemEnhancement(PlayerObject).Should().BeFalse();
    }

    // ---- blueprints

    [Test]
    public void GetBlueprintDetails_reads_the_recipe_the_flags_and_every_blueprint_property()
    {
        _engine.Engine.SetReturnHandler("GetLocalInt", args => (string)args[1]! == "BLUEPRINT_RECIPE_ID" ? (int)RecipeType.VenomCoating1 : 0);
        _engine.Engine.SetReturnHandler("GetLocalBool", args => (string)args[1]! == "BLUEPRINT_RANDOM_ENHANCEMENT_SLOT_GRANTED");
        _engine.Engine.SetReturnSequence("GetIsItemPropertyValid", true, true, true, true, true, true, false);
        _engine.Engine.SetReturnSequence("GetItemPropertyType",
            ItemPropertyType.Blueprint, ItemPropertyType.Blueprint, ItemPropertyType.Blueprint,
            ItemPropertyType.Blueprint, ItemPropertyType.Blueprint, ItemPropertyType.Blueprint);
        _engine.Engine.SetReturnSequence("GetItemPropertySubType",
            (int)BlueprintSubType.Level, (int)BlueprintSubType.LicensedRuns, (int)BlueprintSubType.ItemBonuses,
            (int)BlueprintSubType.CreditReduction, (int)BlueprintSubType.TimeReduction, (int)BlueprintSubType.EnhancementSlots);
        _engine.Engine.SetReturnSequence("GetItemPropertyCostTableValue", 4, 5, 6, 7, 8, 9);

        var detail = _service.GetBlueprintDetails(PlayerObject);

        detail.Recipe.Should().Be(RecipeType.VenomCoating1);
        detail.RandomEnhancementSlotGranted.Should().BeTrue();
        detail.Level.Should().Be(4);
        detail.LicensedRuns.Should().Be(5);
        detail.ItemBonuses.Should().Be(6);
        detail.CreditReduction.Should().Be(7);
        detail.TimeReduction.Should().Be(8);
        detail.EnhancementSlots.Should().Be(9);
        detail.GuaranteedBonuses.Should().BeEmpty();
    }

    [Test]
    public void GetBlueprintDetails_turns_an_enhancement_property_into_a_guaranteed_bonus()
    {
        _engine.Engine.SetReturnSequence("GetIsItemPropertyValid", true, false);
        _engine.Engine.SetReturnSequence("GetItemPropertyType", ItemPropertyType.ArmorEnhancement);
        _engine.Engine.SetReturnSequence("GetItemPropertySubType", (int)EnhancementSubType.HP);
        _engine.Engine.SetReturnSequence("GetItemPropertyCostTableValue", 5);

        var detail = _service.GetBlueprintDetails(PlayerObject);

        detail.GuaranteedBonuses.Should().HaveCount(1);
        detail.Recipe.Should().Be(RecipeType.Invalid);
    }

    [Test]
    public void GetBlueprintDetails_pairs_a_weapon_damage_enhancement_with_the_damage_type_property_after_it()
    {
        _engine.Engine.SetReturnSequence("GetIsItemPropertyValid", true, true, false);
        _engine.Engine.SetReturnSequence("GetItemPropertyType", ItemPropertyType.WeaponEnhancement, ItemPropertyType.WeaponDamageType);
        _engine.Engine.SetReturnSequence("GetItemPropertySubType", (int)EnhancementSubType.DMG, (int)CombatDamageType.Fire);
        _engine.Engine.SetReturnSequence("GetItemPropertyCostTableValue", 2, 0);

        var detail = _service.GetBlueprintDetails(PlayerObject);

        detail.GuaranteedBonuses.Should().HaveCount(2);
    }

    [Test]
    public void SetBlueprintDetails_destroys_a_blueprint_with_no_licensed_runs()
    {
        _service.SetBlueprintDetails(PlayerObject, new BlueprintDetail { LicensedRuns = 0 });

        _engine.Engine.CountOf("DestroyObject").Should().Be(1);
        _engine.Engine.CountOf("SetLocalInt").Should().Be(0);
    }

    [Test]
    public void SetBlueprintDetails_stores_the_recipe_and_every_blueprint_property()
    {
        _service.SetBlueprintDetails(PlayerObject, new BlueprintDetail
        {
            Recipe = RecipeType.VenomCoating1,
            Level = 2,
            LicensedRuns = 3,
            RandomEnhancementSlotGranted = true
        });

        var setInt = _engine.Engine.CallsTo("SetLocalInt").Should().ContainSingle().Subject;
        setInt.Arguments[1].Should().Be("BLUEPRINT_RECIPE_ID");
        setInt.Arguments[2].Should().Be((int)RecipeType.VenomCoating1);
        _engine.Engine.CallsTo("ItemPropertyCustom").Select(call => call.Arguments[1]).Should().Equal(
            (int)BlueprintSubType.Level,
            (int)BlueprintSubType.LicensedRuns,
            (int)BlueprintSubType.ItemBonuses,
            (int)BlueprintSubType.CreditReduction,
            (int)BlueprintSubType.TimeReduction,
            (int)BlueprintSubType.EnhancementSlots);
        _engine.Engine.CountOf("DestroyObject").Should().Be(0);
    }

    // ---- research and crafting costs

    [Test]
    public void CalculateBlueprintResearchCreditCost_follows_the_formula()
    {
        AddRecipe(RecipeType.VenomCoating1, level: 25).ResearchCostModifier = 0.5f;
        var tier = 3;
        var price = 200 * (Math.Pow(tier, 2.2f) * Math.Pow(4, 2f));
        price += price * 0.5f;
        price -= 0.1f * price;

        _service.CalculateBlueprintResearchCreditCost(RecipeType.VenomCoating1, 4, 10).Should().Be((int)price);
    }

    [Test]
    public void CalculateBlueprintResearchSeconds_uses_the_same_formula_as_the_research_credit_cost()
    {
        AddRecipe(RecipeType.VenomCoating1, level: 25);

        _service.CalculateBlueprintResearchSeconds(RecipeType.VenomCoating1, 4, 10)
            .Should().Be(_service.CalculateBlueprintResearchCreditCost(RecipeType.VenomCoating1, 4, 10));
    }

    [Test]
    public void The_research_tier_of_a_recipe_stops_at_five()
    {
        AddRecipe(RecipeType.VenomCoating1, level: 200);
        AddRecipe(RecipeType.VenomCoating2, level: 40);

        _service.CalculateBlueprintResearchCreditCost(RecipeType.VenomCoating1, 1, 0)
            .Should().Be(_service.CalculateBlueprintResearchCreditCost(RecipeType.VenomCoating2, 1, 0));
    }

    [Test]
    public void CalculateBlueprintCraftCreditCost_reads_the_blueprint_and_applies_its_credit_reduction()
    {
        AddRecipe(RecipeType.VenomCoating1, level: 25);
        _engine.Engine.SetReturnHandler("GetLocalInt", args => (string)args[1]! == "BLUEPRINT_RECIPE_ID" ? (int)RecipeType.VenomCoating1 : 0);
        _engine.Engine.SetReturnSequence("GetIsItemPropertyValid", true, true, false);
        _engine.Engine.SetReturnSequence("GetItemPropertyType", ItemPropertyType.Blueprint, ItemPropertyType.Blueprint);
        _engine.Engine.SetReturnSequence("GetItemPropertySubType", (int)BlueprintSubType.Level, (int)BlueprintSubType.CreditReduction);
        _engine.Engine.SetReturnSequence("GetItemPropertyCostTableValue", 4, 20);

        var tier = 3;
        var price = 80 * (Math.Pow(tier, 2.2f) * Math.Pow(4, 2f));
        price -= 20 * 0.01f * price;

        _service.CalculateBlueprintCraftCreditCost(PlayerObject).Should().Be((int)price);
    }
}
