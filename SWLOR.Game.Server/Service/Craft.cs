using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.Bioware;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Feature.GuiDefinition.Payload;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.DBService;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.Game.Server.Service.LogService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;
using ResearchJob = SWLOR.Game.Server.Entity.ResearchJob;

namespace SWLOR.Game.Server.Service
{
    public static class Craft
    {
        public const int MaxResearchLevel = 10;
        public const int RecipeSkillUnlockOffset = 3;

        private static readonly Dictionary<RecipeType, RecipeDetail> _recipes = new();
        private static readonly Dictionary<RecipeCategoryType, RecipeCategoryAttribute> _allCategories = new();
        private static readonly Dictionary<RecipeCategoryType, RecipeCategoryAttribute> _activeCategories = new();
        private static readonly Dictionary<SkillType, Dictionary<RecipeType, RecipeDetail>> _recipesBySkill = new();
        private static readonly Dictionary<SkillType, Dictionary<RecipeCategoryType, Dictionary<RecipeType, RecipeDetail>>> _recipesBySkillAndCategory = new();
        private static readonly Dictionary<SkillType, Dictionary<RecipeCategoryType, RecipeCategoryAttribute>> _categoriesBySkill = new();
        private static readonly Dictionary<EnhancementSubType, EnhancementSubTypeAttribute> _enhancementSubTypes = new();

        private static readonly Dictionary<RecipeType, RecipeDetail> _researchableRecipes = new();
        private static readonly Dictionary<SkillType, Dictionary<RecipeType, RecipeDetail>> _researchableRecipesBySkill = new();
        private static readonly Dictionary<SkillType, Dictionary<RecipeCategoryType, Dictionary<RecipeType, RecipeDetail>>> _researchableRecipesBySkillAndCategory = new();

        private static readonly RecipeLevelChart _levelChart = new();
        private static readonly HashSet<string> _componentResrefs = new();

        /// <summary>
        /// When the skill cache has finished loading, recipe and category data is cached.
        /// </summary>
        [NWNEventHandler(ScriptName.OnSwlorSkillCache)]
        public static void CacheData()
        {
            CacheCategories();
            CacheRecipes();
            CacheEnhancementSubTypes();
        }

        /// <summary>
        /// When the module loads, all recipe categories are loaded into the cache.
        /// </summary>
        private static void CacheCategories()
        {
            var categories = Enum.GetValues(typeof(RecipeCategoryType)).Cast<RecipeCategoryType>();
            foreach (var category in categories)
            {
                var categoryDetail = category.GetAttribute<RecipeCategoryType, RecipeCategoryAttribute>();
                _allCategories[category] = categoryDetail;

                if (categoryDetail.IsActive)
                {
                    _activeCategories[category] = categoryDetail;
                }
            }

            Console.WriteLine($"Loaded {_allCategories.Count} recipe category types.");
        }

        /// <summary>
        /// When the module loads, all recipes are loaded into the cache.
        /// </summary>
        private static void CacheRecipes()
        {
            void UpdateCraftingStatus(RecipeDetail recipe)
            {
                var tempContainer = GetObjectByTag("TEMP_ITEM_STORAGE");
                var item = CreateItemOnObject(recipe.Resref, tempContainer);

                for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
                {
                    var type = GetItemPropertyType(ip);
                    if (type == ItemPropertyType.Craftsmanship || type == ItemPropertyType.Control)
                    {
                        recipe.IsItemIntendedForCrafting = true;
                    }
                }

                DestroyObject(item);
            }

            var types = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(w => typeof(IRecipeListDefinition).IsAssignableFrom(w) && !w.IsInterface && !w.IsAbstract);

            foreach (var type in types)
            {
                var instance = (IRecipeListDefinition)Activator.CreateInstance(type);
                var recipes = instance.BuildRecipes();

                foreach (var (recipeType, recipe) in recipes)
                {
                    if (_recipes.ContainsKey(recipeType))
                    {
                        Log.Write(LogGroup.Error, $"ERROR: Duplicate recipe detected: {recipeType}", true);
                        continue;
                    }

                    var isResearchable = IsResearchableRecipe(recipe);

                    _recipes[recipeType] = recipe;
                    if (isResearchable)
                        _researchableRecipes[recipeType] = recipe;

                    UpdateCraftingStatus(recipe);

                    // Organize recipes by skill.
                    if (!_recipesBySkill.ContainsKey(recipe.Skill))
                        _recipesBySkill[recipe.Skill] = new Dictionary<RecipeType, RecipeDetail>();
                    _recipesBySkill[recipe.Skill][recipeType] = recipe;

                    if (isResearchable)
                    {
                        if (!_researchableRecipesBySkill.ContainsKey(recipe.Skill))
                            _researchableRecipesBySkill[recipe.Skill] = new Dictionary<RecipeType, RecipeDetail>();
                        _researchableRecipesBySkill[recipe.Skill][recipeType] = recipe;
                    }

                    // Organize recipe by skill and category.
                    if(!_recipesBySkillAndCategory.ContainsKey(recipe.Skill))
                        _recipesBySkillAndCategory[recipe.Skill] = new Dictionary<RecipeCategoryType, Dictionary<RecipeType, RecipeDetail>>();

                    if(!_recipesBySkillAndCategory[recipe.Skill].ContainsKey(recipe.Category))
                        _recipesBySkillAndCategory[recipe.Skill][recipe.Category] = new Dictionary<RecipeType, RecipeDetail>();

                    _recipesBySkillAndCategory[recipe.Skill][recipe.Category][recipeType] = recipe;

                    if (isResearchable)
                    {
                        if(!_researchableRecipesBySkillAndCategory.ContainsKey(recipe.Skill))
                            _researchableRecipesBySkillAndCategory[recipe.Skill] = new Dictionary<RecipeCategoryType, Dictionary<RecipeType, RecipeDetail>>();

                        if (!_researchableRecipesBySkillAndCategory[recipe.Skill].ContainsKey(recipe.Category))
                            _researchableRecipesBySkillAndCategory[recipe.Skill][recipe.Category] = new Dictionary<RecipeType, RecipeDetail>();

                        _researchableRecipesBySkillAndCategory[recipe.Skill][recipe.Category][recipeType] = recipe;
                    }


                    // Organize categories by skill based on whether there are any recipes under that category.
                    if (recipe.IsActive)
                    {
                        if (!_categoriesBySkill.ContainsKey(recipe.Skill))
                            _categoriesBySkill[recipe.Skill] = new Dictionary<RecipeCategoryType, RecipeCategoryAttribute>();

                        if (!_categoriesBySkill[recipe.Skill].ContainsKey(recipe.Category))
                            _categoriesBySkill[recipe.Skill][recipe.Category] = _allCategories[recipe.Category];

                        // Cache the resrefs into a hashset for later use in determining if an item is a component
                        foreach (var (resref, _) in recipe.Components)
                        {
                            if (!_componentResrefs.Contains(resref))
                                _componentResrefs.Add(resref);
                        }
                    }
                }
            }

            Console.WriteLine($"Loaded {_recipes.Count} recipes.");
        }

        /// <summary>Whether the Research Terminal can turn a recipe into a blueprint: weapons, armor, food, ship modules and ship deeds.</summary>
        public static bool IsResearchableRecipe(RecipeDetail recipe)
        {
            return recipe.EnhancementType == RecipeEnhancementType.Weapon ||
                   recipe.EnhancementType == RecipeEnhancementType.Armor ||
                   recipe.EnhancementType == RecipeEnhancementType.Food ||
                   ShipBlueprintRules.IsResearchable(recipe);
        }

        private static void CacheEnhancementSubTypes()
        {
            var subTypes = Enum.GetValues(typeof(EnhancementSubType)).Cast<EnhancementSubType>();
            foreach (var type in subTypes)
            {
                var detail = type.GetAttribute<EnhancementSubType, EnhancementSubTypeAttribute>();
                _enhancementSubTypes[type] = detail;
            }

            Console.WriteLine($"Loaded {_enhancementSubTypes.Count} enhancement sub types.");
        }

        /// <summary>
        /// Retrieves the details about a recipe.
        /// If recipe type has not been registered, an exception will be raised.
        /// </summary>
        /// <param name="recipeType">The type of recipe to retrieve.</param>
        /// <returns>The recipe detail.</returns>
        public static RecipeDetail GetRecipe(RecipeType recipeType)
        {
            return _recipes[recipeType];
        }

        /// <summary>
        /// Looks up the details about a recipe. False for a saved recipe type this build does not register, such as one
        /// left by a rollback that kept the database.
        /// </summary>
        public static bool TryGetRecipe(RecipeType recipeType, out RecipeDetail recipe)
        {
            return _recipes.TryGetValue(recipeType, out recipe);
        }

        /// <summary>
        /// Returns true if a recipe has been registered for this type.
        /// </summary>
        /// <param name="recipeType">The type of recipe to look for.</param>
        /// <returns>true if recipe has been registered, false otherwise.</returns>
        /// <summary>The name a recipe list shows: the recipe's own name when it has one, else the crafted item's.</summary>
        public static string GetRecipeName(RecipeDetail recipe)
        {
            return string.IsNullOrWhiteSpace(recipe.Name) ? Cache.GetItemNameByResref(recipe.Resref) : recipe.Name;
        }

        /// <summary>Whether the recipe is built at a station Shipyard (the space revamp's Capital hull deeds).</summary>
        public static bool IsShipyardRecipe(RecipeDetail recipe) =>
            recipe.Requirements.OfType<RecipeShipyardRequirement>().Any();

        /// <summary>
        /// The credits the station charges for one craft of the recipe beside the blueprint's cost: the Shipyard fee of the station whose
        /// Shipyard the player stands at, for a Shipyard recipe. 0 for every other recipe.
        /// </summary>
        public static int GetStationFee(uint player, RecipeDetail recipe) =>
            IsShipyardRecipe(recipe) ? StationBuildings.GetShipyardFee(StationBuildings.GetShipyardStation(player)) : 0;

        /// <summary>
        /// Takes the station's fee for one craft of the recipe from the player. Returns the charge for the station's treasury, which is
        /// credited only once the character file holds the payment (<c>CraftSessionLifecycle</c>); null when there is none.
        /// </summary>
        public static CraftService.Minigame.StationFeeCharge TakeStationFee(uint player, RecipeDetail recipe)
        {
            if (!IsShipyardRecipe(recipe))
                return null;

            var station = StationBuildings.GetShipyardStation(player);
            var fee = station == null ? 0 : StationBuildings.TakeShipyardFee(player, station);
            return fee > 0 ? new CraftService.Minigame.StationFeeCharge(station.Id, fee) : null;
        }

        /// <summary>
        /// The station's bonus to a craft's progress, in percent: a droid assigned to the Shipyard speeds up Capital hull builds
        /// (<see cref="StationService.StationDroidRules.ShipyardBuildSpeedPercent"/>). 0 for every other recipe.
        /// </summary>
        public static int GetStationProgressBonusPercent(uint player, RecipeDetail recipe) =>
            IsShipyardRecipe(recipe) ? StationBuildings.GetShipyardSpeedPercent(player) : 0;

        public static bool RecipeExists(RecipeType recipeType)
        {
            return _recipes.ContainsKey(recipeType);
        }

        /// <summary>
        /// Why a craft or research of the recipe, with the blueprint item when there is one, cannot start on this build: a recipe id
        /// saved in player data that the build does not register (<see cref="UnavailableRecipeRules"/>). An empty string when it can.
        /// </summary>
        public static string GetUnavailableRecipeProblem(RecipeType recipeType, uint blueprintItem = OBJECT_INVALID)
        {
            var blueprintRecipe = GetIsObjectValid(blueprintItem) ? GetBlueprintDetails(blueprintItem).Recipe : RecipeType.Invalid;
            return UnavailableRecipeRules.GetProblem(recipeType, blueprintRecipe, RecipeExists);
        }

        /// <summary>
        /// Retrieves the details about an enhancement subtype.
        /// If the enhancement subtype has not been registered, an exception will be raised.
        /// </summary>
        /// <param name="subType">The subtype of the enhancement.</param>
        /// <returns>The enhancement subtype detail.</returns>
        public static EnhancementSubTypeAttribute GetEnhancementSubType(EnhancementSubType subType)
        {
            return _enhancementSubTypes[subType];
        }

        /// <summary>
        /// Retrieves all of the registered recipe categories.
        /// </summary>
        /// <returns>A dictionary containing all registered categories.</returns>
        public static Dictionary<RecipeCategoryType, RecipeCategoryAttribute> GetAllCategories()
        {
            return _activeCategories.ToDictionary(x => x.Key, y => y.Value);
        }

        /// <summary>
        /// Determines if an item is a recipe.
        /// </summary>
        /// <param name="item">The item to check</param>
        /// <returns>true if item is a recipe, false otherwise</returns>
        public static bool IsItemRecipe(uint item)
        {
            var tag = GetTag(item).ToLower();

            return tag == "recipe";
        }

        /// <summary>
        /// Determines if an item is a crafting component.
        /// </summary>
        /// <param name="item">The item to check</param>
        /// <returns>true if item is a crafting component, false otherwise</returns>
        public static bool IsItemComponent(uint item)
        {
            var resref = GetResRef(item);
            return _componentResrefs.Contains(resref);
        }

        /// <summary>
        /// Determines if an item is an enhancement used in crafting.
        /// </summary>
        /// <param name="item">The item to check</param>
        /// <returns>true if item is an enhancement, false otherwise</returns>
        public static bool IsItemEnhancement(uint item)
        {
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                var type = GetItemPropertyType(ip);
                if (type == ItemPropertyType.ArmorEnhancement ||
                    type == ItemPropertyType.WeaponEnhancement ||
                    type == ItemPropertyType.StructureEnhancement ||
                    type == ItemPropertyType.FoodEnhancement ||
                    type == ItemPropertyType.StarshipEnhancement ||
                    type == ItemPropertyType.ModuleEnhancement)
                {
                    return true;
                }
            }

            return false;
        }

        public static Dictionary<RecipeType, RecipeDetail> GetAllRecipes()
        {
            return _recipes;
        }

        public static Dictionary<RecipeType, RecipeDetail> GetAllResearchableRecipes()
        {
            return _researchableRecipes;
        }

        public static Dictionary<RecipeType, RecipeDetail> GetAllRecipesBySkill(SkillType skill)
        {
            return _recipesBySkill[skill];
        }

        public static Dictionary<RecipeType, RecipeDetail> GetAllResearchableRecipesBySkill(SkillType skill)
        {
            return _researchableRecipesBySkill[skill];
        }

        /// <summary>
        /// Retrieves all of the recipes associated with a skill and category.
        /// </summary>
        /// <param name="skill">The skill to search by.</param>
        /// <param name="category">The category to search by.</param>
        /// <returns>A list of recipes under a given skill and category.</returns>
        public static Dictionary<RecipeType, RecipeDetail> GetRecipesBySkillAndCategory(SkillType skill, RecipeCategoryType category)
        {
            if(!_recipesBySkillAndCategory.ContainsKey(skill))
                return new Dictionary<RecipeType, RecipeDetail>();

            if(!_recipesBySkillAndCategory[skill].ContainsKey(category))
                return new Dictionary<RecipeType, RecipeDetail>();

            return _recipesBySkillAndCategory[skill][category].ToDictionary(x => x.Key, y => y.Value);
        }

        /// <summary>
        /// Calculates the skill rank required to craft a recipe.
        /// </summary>
        /// <param name="recipe">The recipe to check.</param>
        /// <returns>The required skill rank.</returns>
        public static int GetRequiredSkillRankForRecipe(RecipeDetail recipe)
        {
            var requiredRank = recipe.Level - RecipeSkillUnlockOffset;
            return Math.Max(requiredRank, 0);
        }

        public static int GetBaseRecipeXP(RecipeDetail recipe, int skillRank)
        {
            return recipe.PracticeRankLimit.HasValue
                ? Skill.GetPracticeXP(recipe.Level, skillRank, recipe.PracticeRankLimit.Value)
                : Skill.GetDeltaXP(recipe.Level - skillRank);
        }

        private static string CheckRecipeSkillRequirement(Player dbPlayer, RecipeDetail recipe)
        {
            if (dbPlayer == null)
                return "A player character is required to craft.";

            var requiredRank = GetRequiredSkillRankForRecipe(recipe);
            if (requiredRank <= 0)
                return string.Empty;

            var skillRank = dbPlayer.Skills.TryGetValue(recipe.Skill, out var skill)
                ? skill.Rank
                : 0;

            return skillRank >= requiredRank
                ? string.Empty
                : $"{Skill.GetSkillDetails(recipe.Skill).Name} must be level {requiredRank}.";
        }

        /// <summary>
        /// Retrieves all of the researchable recipes associated with a skill and category.
        /// </summary>
        /// <param name="skill">The skill to search by.</param>
        /// <param name="category">The category to search by.</param>
        /// <returns></returns>
        public static Dictionary<RecipeType, RecipeDetail> GetResearchableRecipesBySkillAndCategory(SkillType skill, RecipeCategoryType category)
        {
            if (!_researchableRecipesBySkillAndCategory.ContainsKey(skill))
                return new Dictionary<RecipeType, RecipeDetail>();

            if (!_researchableRecipesBySkillAndCategory[skill].ContainsKey(category))
                return new Dictionary<RecipeType, RecipeDetail>();

            return _researchableRecipesBySkillAndCategory[skill][category].ToDictionary(x => x.Key, y => y.Value);
        }

        /// <summary>
        /// Retrieves all of the categories listed under a specific skill.
        /// </summary>
        /// <param name="skill">The skill to search by.</param>
        /// <returns>A list of recipe categories associated with a skill.</returns>
        public static Dictionary<RecipeCategoryType, RecipeCategoryAttribute> GetRecipeCategoriesBySkill(SkillType skill)
        {
            if(!_categoriesBySkill.ContainsKey(skill))
                return new Dictionary<RecipeCategoryType, RecipeCategoryAttribute>();

            return _categoriesBySkill[skill].ToDictionary(x => x.Key, y => y.Value);
        }

        /// <summary>
        /// When a crafting device is used, display the recipe menu.
        /// </summary>
        [NWNEventHandler(ScriptName.OnCraftUsed)]
        public static void UseCraftingDevice()
        {
            var player = GetLastUsedBy();
            var skillType = (SkillType)GetLocalInt(OBJECT_SELF, "CRAFTING_SKILL_TYPE_ID");
            var payload = new RecipesPayload(RecipesUIMode.Crafting, skillType);
            Gui.TogglePlayerWindow(player, GuiWindowType.Recipes, payload, OBJECT_SELF);
        }

        /// <summary>
        /// Builds a recipe's detail for use within the NUI window.
        /// </summary>
        /// <param name="player">The player to build for.</param>
        /// <param name="recipe">The recipe to build.</param>
        /// <param name="blueprint">The blueprint details. null if not a blueprint</param>
        public static (GuiBindingList<string>, GuiBindingList<GuiColor>) BuildRecipeDetail(uint player, RecipeType recipe, BlueprintDetail blueprint)
        {
            var recipeDetails = new GuiBindingList<string>();
            var recipeDetailColors = new GuiBindingList<GuiColor>();
            if (!TryGetRecipe(recipe, out var detail))
            {
                recipeDetails.Add(UnavailableRecipeRules.RecipeMessage);
                recipeDetailColors.Add(GuiColor.Red);
                return (recipeDetails, recipeDetailColors);
            }

            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));

            recipeDetails.Add("[COMPONENTS]");
            recipeDetailColors.Add(GuiColor.Cyan);
            foreach (var (resref, quantity) in detail.Components)
            {
                var componentName = Cache.GetItemNameByResref(resref);
                recipeDetails.Add($"{quantity}x {componentName}");
                recipeDetailColors.Add(GuiColor.White);
            }

            // An Advanced deed's rare-trait slot, or the stand-in for its rare component (W11o).
            if (detail.Category == RecipeCategoryType.Starship)
            {
                var rare = ShipRareComponentRules.RareComponentOf(detail.Components.Keys);
                foreach (var line in ShipRareComponentRules.StandInLines(detail.Resref, rare == null ? null : Cache.GetItemNameByResref(rare)))
                {
                    recipeDetails.Add(line);
                    recipeDetailColors.Add(GuiColor.White);
                }
            }

            recipeDetails.Add(string.Empty);
            recipeDetailColors.Add(GuiColor.Green);

            recipeDetails.Add("[REQUIREMENTS]");
            recipeDetailColors.Add(GuiColor.Cyan);

            var requiredSkillRank = GetRequiredSkillRankForRecipe(detail);
            recipeDetails.Add($"{Skill.GetSkillDetails(detail.Skill).Name} rank {requiredSkillRank}");
            recipeDetailColors.Add(string.IsNullOrWhiteSpace(CheckRecipeSkillRequirement(dbPlayer, detail))
                ? GuiColor.Green
                : GuiColor.Red);

            if (detail.PracticeRankLimit.HasValue)
            {
                recipeDetails.Add($"Trains {Skill.GetSkillDetails(detail.Skill).Name} up to rank {detail.PracticeRankLimit.Value}");
                recipeDetailColors.Add(GuiColor.White);
            }

            foreach (var req in detail.Requirements)
            {
                recipeDetails.Add(req.RequirementText);
                recipeDetailColors.Add(dbPlayer != null && string.IsNullOrWhiteSpace(req.CheckRequirements(player))
                    ? GuiColor.Green
                    : GuiColor.Red);
            }

            recipeDetails.Add(string.Empty);
            recipeDetailColors.Add(GuiColor.Green);

            if (detail.EffectLines.Count > 0)
            {
                recipeDetails.Add("[EFFECT]");
                recipeDetailColors.Add(GuiColor.Cyan);

                foreach (var line in detail.EffectLines)
                {
                    recipeDetails.Add(line);
                    recipeDetailColors.Add(GuiColor.White);
                }

                recipeDetails.Add(string.Empty);
                recipeDetailColors.Add(GuiColor.White);
            }

            recipeDetails.Add("[PROPERTIES]");
            recipeDetailColors.Add(GuiColor.Cyan);
            var tempStorage = GetObjectByTag("TEMP_ITEM_STORAGE");
            var item = CreateItemOnObject(detail.Resref, tempStorage);

            // A space revamp ship item keeps its effects in the ship catalogs, not in item properties: a module shows
            // what its examine text shows, a component says it has none of its own, and the blank marker row goes.
            var itemTag = GetTag(item);
            var moduleDescription = Space.IsRegisteredShipModule(itemTag)
                ? Space.GetShipModuleDetailByItemTag(itemTag).Description
                : null;
            var shipLines = ShipRecipeProperties.Lines(detail.Resref, moduleDescription, ShipComponents.GetTraits(item));

            foreach (var ip in Item.BuildItemPropertyList(item))
            {
                if (shipLines.Count > 0 && string.IsNullOrWhiteSpace(ip))
                    continue;

                recipeDetails.Add(ip);
                recipeDetailColors.Add(GuiColor.White);
            }

            foreach (var line in shipLines)
            {
                recipeDetails.Add(line);
                recipeDetailColors.Add(GuiColor.White);
            }

            DestroyObject(item);

            recipeDetails.Add(string.Empty);
            recipeDetailColors.Add(GuiColor.White);

            if (blueprint != null && blueprint.Recipe != RecipeType.Invalid)
            {
                recipeDetails.Add("[BLUEPRINT]");
                recipeDetailColors.Add(GuiColor.Cyan);

                if (blueprint.Level == 0)
                {
                    recipeDetails.Add("No Bonuses");
                    recipeDetailColors.Add(GuiColor.White);
                }
                else
                {
                    if (blueprint.LicensedRuns > 0)
                    {
                        recipeDetails.Add($"Licensed Runs x{blueprint.LicensedRuns}");
                        recipeDetailColors.Add(GuiColor.White);
                    }
                    if (blueprint.ItemBonuses > 0)
                    {
                        recipeDetails.Add($"Stat Bonus x{blueprint.ItemBonuses}");
                        recipeDetailColors.Add(GuiColor.White);
                    }

                    if (blueprint.CreditReduction > 0)
                    {
                        recipeDetails.Add($"Price Reduced -{blueprint.CreditReduction}%");
                        recipeDetailColors.Add(GuiColor.White);
                    }

                    if (blueprint.EnhancementSlots > 0)
                    {
                        recipeDetails.Add($"Bonus Enhancements x{blueprint.EnhancementSlots}");
                        recipeDetailColors.Add(GuiColor.White);
                    }
                }

            }

            return (recipeDetails, recipeDetailColors);
        }

        /// <summary>
        /// Determines whether a player can craft a specific recipe.
        /// This does not account for whether the player actually has the required items in their inventory.
        /// </summary>
        /// <param name="player">The player to check</param>
        /// <param name="recipeType">The recipe to check</param>
        /// <returns>true if the player can craft the recipe, false otherwise</returns>
        public static bool CanPlayerCraftRecipe(uint player, RecipeType recipeType)
        {
            if (!TryGetRecipe(recipeType, out var recipe))
                return false;

            var dbPlayer = DB.Get<Player>(GetObjectUUID(player));
            if (!string.IsNullOrWhiteSpace(CheckRecipeSkillRequirement(dbPlayer, recipe)))
                return false;

            if (recipe.Requirements.Count <= 0) return true;

            foreach (var requirement in recipe.Requirements)
            {
                if (!string.IsNullOrWhiteSpace(requirement.CheckRequirements(player)))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The reason one of a recipe's own requirements (not its skill rank) stops a player from crafting it now, in the requirement's own
        /// words, or an empty string when none does. A craft that is refused shows it, so the player learns what to do about it.
        /// </summary>
        /// <param name="player">The player to check</param>
        /// <param name="recipeType">The recipe to check</param>
        public static string GetRequirementProblem(uint player, RecipeType recipeType)
        {
            if (!TryGetRecipe(recipeType, out var recipe))
                return UnavailableRecipeRules.RecipeMessage;

            foreach (var requirement in recipe.Requirements)
            {
                var problem = requirement.CheckRequirements(player);
                if (!string.IsNullOrWhiteSpace(problem))
                    return problem;
            }

            return string.Empty;
        }

        /// <summary>
        /// Determines whether a player can research a specific recipe.
        /// </summary>
        /// <param name="player">The player to check</param>
        /// <param name="recipeType">The recipe to check</param>
        /// <returns>true if the player can research the recipe, false otherwise</returns>
        public static bool CanPlayerResearchRecipe(uint player, RecipeType recipeType)
        {
            if (!TryGetRecipe(recipeType, out var recipe))
                return false;

            var tier = recipe.Level / 10 + 1;
            if (tier > 5)
                tier = 5;

            return CraftRankMilestones.GetResearchTier(player) >= tier;
        }

        /// <summary>
        /// Retrieves a recipe's level detail by the given level number.
        /// </summary>
        /// <param name="level">The level to search by.</param>
        /// <returns>A recipe level detail.</returns>
        public static RecipeLevelDetail GetRecipeLevelDetail(int level)
        {
            return _levelChart.GetByLevel(level);
        }

        /// <summary>
        /// Builds an item property for a given enhancement type.
        /// </summary>
        /// <param name="subTypeId">The sub type of the enhancement</param>
        /// <param name="amount">The amount to apply.</param>
        /// <returns></returns>
        public static IEnumerable<ItemProperty> BuildItemPropertiesForEnhancement(
            EnhancementSubType subTypeId,
            int amount,
            CombatDamageType damageType = CombatDamageType.Invalid)
        {
            yield return BuildItemPropertyForEnhancement(subTypeId, amount);

            if (TryGetWeaponDamageTypeForEnhancement(subTypeId, damageType, out var resolvedDamageType) &&
                !resolvedDamageType.IsPhysicalDamageType())
            {
                yield return ItemPropertyCustom(ItemPropertyType.WeaponDamageType, (int)resolvedDamageType);
            }
        }

        public static ItemProperty BuildItemPropertyForEnhancement(EnhancementSubType subTypeId, int amount)
        {
            switch (subTypeId)
            {
                case EnhancementSubType.DefensePhysical: // Defense - Physical
                    return ItemPropertyCustom(ItemPropertyType.Defense, (int)CombatDamageType.Physical, amount);
                case EnhancementSubType.DefenseForce: // Defense - Force
                    return ItemPropertyCustom(ItemPropertyType.Defense, (int)CombatDamageType.Force, amount);
                case EnhancementSubType.ResistanceFire: // Resistance - Fire
                    return BuildResistanceItemProperty(ResistanceType.Fire, amount);
                case EnhancementSubType.ResistancePoison: // Resistance - Poison
                    return BuildResistanceItemProperty(ResistanceType.Poison, amount);
                case EnhancementSubType.ResistanceElectrical: // Resistance - Electrical
                    return BuildResistanceItemProperty(ResistanceType.Electrical, amount);
                case EnhancementSubType.ResistanceIce: // Resistance - Ice
                    return BuildResistanceItemProperty(ResistanceType.Ice, amount);
                case EnhancementSubType.ResistanceMind: // Resistance - Mind
                    return BuildResistanceItemProperty(ResistanceType.Mind, amount);
                case EnhancementSubType.ResistanceMobility: // Resistance - Mobility
                    return BuildResistanceItemProperty(ResistanceType.Mobility, amount);
                case EnhancementSubType.ResistanceTrauma: // Resistance - Trauma
                    return BuildResistanceItemProperty(ResistanceType.Trauma, amount);
                case EnhancementSubType.ResistanceDisruption: // Resistance - Disruption
                    return BuildResistanceItemProperty(ResistanceType.Disruption, amount);
                case EnhancementSubType.Evasion: // Evasion
                    return ItemPropertyCustom(ItemPropertyType.Evasion, -1, amount);
                case EnhancementSubType.HP: // HP
                    return ItemPropertyCustom(ItemPropertyType.HPBonus, -1, amount);
                case EnhancementSubType.FP: // FP
                    return ItemPropertyCustom(ItemPropertyType.FP, -1, amount);
                case EnhancementSubType.Stamina: // Stamina
                    return ItemPropertyCustom(ItemPropertyType.Stamina, -1, amount);
                case EnhancementSubType.Vitality: // Vitality
                    return ItemPropertyAbilityBonus(AbilityType.Vitality, amount);
                case EnhancementSubType.Social: // Social
                    return ItemPropertyAbilityBonus(AbilityType.Social, amount);
                case EnhancementSubType.Willpower: // Willpower
                    return ItemPropertyAbilityBonus(AbilityType.Willpower, amount);
                case EnhancementSubType.ControlSmithery: // Control - Smithery
                    return ItemPropertyCustom(ItemPropertyType.Control, 1, amount);
                case EnhancementSubType.CraftsmanshipSmithery: // Craftsmanship - Smithery
                    return ItemPropertyCustom(ItemPropertyType.Craftsmanship, 1, amount);
                case EnhancementSubType.ShieldDeflection: // Shield Deflection
                    return ItemPropertyCustom(ItemPropertyType.ShieldDeflection, -1, amount);

                // 16 and 17 are applied within the view model, as they are not actually item properties.

                case EnhancementSubType.DMG: // DMG
                    return ItemPropertyCustom(ItemPropertyType.DMG, -1, amount);
                case EnhancementSubType.Might: // Might
                    return ItemPropertyAbilityBonus(AbilityType.Might, amount);
                case EnhancementSubType.Perception: // Perception
                    return ItemPropertyAbilityBonus(AbilityType.Perception, amount);
                case EnhancementSubType.Accuracy: // Accuracy
                    return ItemPropertyCustom(ItemPropertyType.Accuracy, -1, amount);
                case EnhancementSubType.CombatReadiness: // Combat Readiness
                    return ItemPropertyCustom(ItemPropertyType.CombatReadiness, -1, amount);
                case EnhancementSubType.StructureBonus: // Structure Bonus
                    return ItemPropertyCustom(ItemPropertyType.StructureBonus, -1, amount);
                case EnhancementSubType.FoodBonusHPRegen: // Food Bonus - HP Regen
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.HPRegen, amount);
                case EnhancementSubType.FoodBonusFPRegen: // Food Bonus - FP Regen
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.FPRegen, amount);
                case EnhancementSubType.FoodBonusSTMRegen: // Food Bonus - STM Regen
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.STMRegen, amount);
                case EnhancementSubType.FoodBonusRestRegen: // Food Bonus - Rest Regen
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.RestRegen, amount);
                case EnhancementSubType.FoodBonusXPBonus: // Food Bonus - XP Bonus
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.XPBonus, amount);
                case EnhancementSubType.FoodBonusCombatReadiness: // Food Bonus - Combat Readiness
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.CombatReadiness, amount);
                case EnhancementSubType.FoodBonusDuration: // Food Bonus - Duration
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.Duration, amount);
                case EnhancementSubType.FoodBonusHP: // Food Bonus - HP
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.HP, amount);
                case EnhancementSubType.FoodBonusFP: // Food Bonus - FP
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.FP, amount);
                case EnhancementSubType.FoodBonusSTM: // Food Bonus - STM
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.STM, amount);
                case EnhancementSubType.ControlEngineering: // Control - Engineering
                    return ItemPropertyCustom(ItemPropertyType.Control, 2, amount);
                case EnhancementSubType.CraftsmanshipEngineering: // Craftsmanship - Engineering
                    return ItemPropertyCustom(ItemPropertyType.Craftsmanship, 2, amount);
                case EnhancementSubType.ControlFabrication: // Control - Fabrication
                    return ItemPropertyCustom(ItemPropertyType.Control, 3, amount);
                case EnhancementSubType.CraftsmanshipFabrication: // Craftsmanship - Fabrication
                    return ItemPropertyCustom(ItemPropertyType.Craftsmanship, 3, amount);
                case EnhancementSubType.ControlAgriculture: // Control - Agriculture
                    return ItemPropertyCustom(ItemPropertyType.Control, 4, amount);
                case EnhancementSubType.CraftsmanshipAgriculture: // Craftsmanship - Agriculture
                    return ItemPropertyCustom(ItemPropertyType.Craftsmanship, 4, amount);
                case EnhancementSubType.ModuleBonus: // Module Bonus
                    return ItemPropertyCustom(ItemPropertyType.ModuleBonus, -1, amount);
                case EnhancementSubType.StarshipHull: // Starship Hull
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 46, amount);
                case EnhancementSubType.StarshipCapacitor: // Starship Capacitor
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 47, amount);
                case EnhancementSubType.StarshipShield: // Starship Shield
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 48, amount);
                case EnhancementSubType.StarshipShieldRechargeRate: // Starship Shield Recharge Rate
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 49, amount);
                case EnhancementSubType.StarshipEMDamage: // Starship EM Damage
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 50, amount);
                case EnhancementSubType.StarshipThermalDamage: // Starship Thermal Damage
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 51, amount);
                case EnhancementSubType.StarshipExplosiveDamage: // Starship Explosive Damage
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 52, amount);
                case EnhancementSubType.StarshipAccuracy: // Starship Accuracy
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 53, amount);
                case EnhancementSubType.StarshipEvasion: // Starship Evasion
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 54, amount);
                case EnhancementSubType.StarshipThermalDefense: // Starship Thermal Defense
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 55, amount);
                case EnhancementSubType.StarshipExplosiveDefense: // Starship Explosive Defense
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 56, amount);
                case EnhancementSubType.StarshipEMDefense: // Starship EM Defense
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 57, amount);
                case EnhancementSubType.Agility: // Agility
                    return ItemPropertyAbilityBonus(AbilityType.Agility, amount);
                case EnhancementSubType.StarshipCargo: // Starship Cargo
                    return ItemPropertyCustom(ItemPropertyType.StarshipBonus, 59, amount);

                case EnhancementSubType.FoodBonusAttack: // Food Bonus - Attack
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.Attack, amount);
                case EnhancementSubType.FoodBonusAccuracy: // Food Bonus - Accuracy
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.Accuracy, amount);
                case EnhancementSubType.FoodBonusPhysicalDefense: // Food Bonus - Physical Defense
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.DefensePhysical, amount);
                case EnhancementSubType.FoodBonusForceDefense: // Food Bonus - Force Defense
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.DefenseForce, amount);
                case EnhancementSubType.FoodBonusPoisonResistance: // Food Bonus - Poison Resistance
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ResistancePoison, amount);
                case EnhancementSubType.FoodBonusFireResistance: // Food Bonus - Fire Resistance
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ResistanceFire, amount);
                case EnhancementSubType.FoodBonusIceResistance: // Food Bonus - Ice Resistance
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ResistanceIce, amount);
                case EnhancementSubType.FoodBonusElectricalResistance: // Food Bonus - Electrical Resistance
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ResistanceElectrical, amount);
                case EnhancementSubType.FoodBonusMindResistance: // Food Bonus - Mind Resistance
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ResistanceMind, amount);
                case EnhancementSubType.FoodBonusMobilityResistance: // Food Bonus - Mobility Resistance
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ResistanceMobility, amount);
                case EnhancementSubType.FoodBonusTraumaResistance: // Food Bonus - Trauma Resistance
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ResistanceTrauma, amount);
                case EnhancementSubType.FoodBonusDisruptionResistance: // Food Bonus - Disruption Resistance
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ResistanceDisruption, amount);
                case EnhancementSubType.FoodBonusEvasion: // Food Bonus - Evasion
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.Evasion, amount);
                case EnhancementSubType.FoodBonusControlSmithery: // Food Bonus - Control Smithery
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ControlSmithery, amount);
                case EnhancementSubType.FoodBonusCraftsmanshipSmithery: // Food Bonus - Craftsmanship Smithery
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.CraftsmanshipSmithery, amount);
                case EnhancementSubType.FoodBonusControlFabrication: // Food Bonus - Control Fabrication
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ControlFabrication, amount);
                case EnhancementSubType.FoodBonusCraftsmanshipFabrication: // Food Bonus - Craftsmanship Fabrication
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.CraftsmanshipFabrication, amount);
                case EnhancementSubType.FoodBonusControlEngineering: // Food Bonus - Control Engineering
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ControlEngineering, amount);
                case EnhancementSubType.FoodBonusCraftsmanshipEngineering: // Food Bonus - Craftsmanship Engineering
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.CraftsmanshipEngineering, amount);
                case EnhancementSubType.FoodBonusControlAgriculture: // Food Bonus - Control Agriculture
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.ControlAgriculture, amount);
                case EnhancementSubType.FoodBonusCraftsmanshipAgriculture: // Food Bonus - Craftsmanship Agriculture
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.CraftsmanshipAgriculture, amount);
                case EnhancementSubType.FoodBonusMight: // Food Bonus - Might
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.Might, amount);
                case EnhancementSubType.FoodBonusPerception: // Food Bonus - Perception
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.Perception, amount);
                case EnhancementSubType.FoodBonusVitality: // Food Bonus - Vitality
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.Vitality, amount);
                case EnhancementSubType.FoodBonusWillpower: // Food Bonus - Willpower
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.Willpower, amount);
                case EnhancementSubType.FoodBonusAgility: // Food Bonus - Agility
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.Agility, amount);
                case EnhancementSubType.FoodBonusSocial: // Food Bonus - Social
                    return ItemPropertyCustom(ItemPropertyType.FoodBonus, (int)FoodItemPropertySubType.Social, amount);
                case EnhancementSubType.Attack: // Attack
                    return ItemPropertyCustom(ItemPropertyType.Attack, -1, amount);
                case EnhancementSubType.ForceAttack: // Force Attack
                    return ItemPropertyCustom(ItemPropertyType.ForceAttack, -1, amount);

                case EnhancementSubType.DroidResistanceFire: // Droid: Fire Resistance
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.ResistanceFire, amount);
                case EnhancementSubType.DroidResistancePoison: // Droid: Poison Resistance
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.ResistancePoison, amount);
                case EnhancementSubType.DroidResistanceElectrical: // Droid: Electrical Resistance
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.ResistanceElectrical, amount);
                case EnhancementSubType.DroidResistanceIce: // Droid: Ice Resistance
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.ResistanceIce, amount);
                case EnhancementSubType.DroidResistanceMind: // Droid: Mind Resistance
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.ResistanceMind, amount);
                case EnhancementSubType.DroidResistanceMobility: // Droid: Mobility Resistance
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.ResistanceMobility, amount);
                case EnhancementSubType.DroidResistanceTrauma: // Droid: Trauma Resistance
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.ResistanceTrauma, amount);
                case EnhancementSubType.DroidResistanceDisruption: // Droid: Disruption Resistance
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.ResistanceDisruption, amount);

                case EnhancementSubType.DroidAISlot: // Droid: AI Slot
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.AISlots, amount);
                case EnhancementSubType.DroidHP: // Droid: HP
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.HP, amount);
                case EnhancementSubType.DroidSTM: // Droid: STM
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.STM, amount);
                case EnhancementSubType.DroidMGT: // Droid: MGT
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.MGT, amount);
                case EnhancementSubType.DroidPER: // Droid: PER
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.PER, amount);
                case EnhancementSubType.DroidVIT: // Droid: VIT
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.VIT, amount);
                case EnhancementSubType.DroidWIL: // Droid: WIL
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.WIL, amount);
                case EnhancementSubType.DroidAGI: // Droid: AGI
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.AGI, amount);
                case EnhancementSubType.DroidSOC: // Droid: SOC
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.SOC, amount);
                case EnhancementSubType.DroidVibroblade: // Droid: Vibroblade
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Vibroblade, amount);
                case EnhancementSubType.DroidVibroknife: // Droid: Vibroknife
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Vibroknife, amount);
                case EnhancementSubType.DroidLightsaber: // Droid: Lightsaber
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Lightsaber, amount);
                case EnhancementSubType.DroidHeavyVibroblade: // Droid: Heavy Vibroblade
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.HeavyVibroblade, amount);
                case EnhancementSubType.DroidSpear: // Droid: Spear
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Spear, amount);
                case EnhancementSubType.DroidTwinBlade: // Droid: Twin Blade
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.TwinBlade, amount);
                case EnhancementSubType.DroidSaberstaff: // Droid: Saberstaff
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Saberstaff, amount);
                case EnhancementSubType.DroidKatar: // Droid: Katar
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Katar, amount);
                case EnhancementSubType.DroidStaff: // Droid: Staff
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Staff, amount);
                case EnhancementSubType.DroidPistol: // Droid: Pistol
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Pistol, amount);
                case EnhancementSubType.DroidRifle: // Droid: Rifle
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Rifle, amount);
                case EnhancementSubType.DroidThrowing: // Droid: Throwing
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Throwing, amount);
                case EnhancementSubType.DroidUnarmed: // Droid: Unarmed
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.Unarmed, amount);
                case EnhancementSubType.DroidTwinPistol: // Droid: Twin Pistol
                    return ItemPropertyCustom(ItemPropertyType.DroidStat, (int)DroidStatSubType.TwinPistol, amount);
            }

            throw new Exception("Unsupported enhancement type.");
        }

        private static ItemProperty BuildResistanceItemProperty(ResistanceType type, int amount)
        {
            return ItemPropertyCustom(
                ItemPropertyType.Resistance,
                (int)type,
                Resistance.EncodeItemPropertyCostTableValue(amount));
        }

        public static bool IsWeaponDamageEnhancement(EnhancementSubType subTypeId)
        {
            return subTypeId == EnhancementSubType.DMG;
        }

        public static bool TryGetWeaponDamageTypeForEnhancement(
            EnhancementSubType subTypeId,
            CombatDamageType explicitDamageType,
            out CombatDamageType damageType)
        {
            if (!IsWeaponDamageEnhancement(subTypeId))
            {
                damageType = CombatDamageType.Invalid;
                return false;
            }

            // Force conversion belongs to Imbuement Stance, including its FP cost.
            if (explicitDamageType == CombatDamageType.Force)
            {
                damageType = CombatDamageType.Physical;
                return true;
            }

            if (explicitDamageType.IsCharacterDamageType())
            {
                damageType = explicitDamageType;
                return true;
            }

            damageType = CombatDamageType.Physical;
            return true;
        }

        /// <summary>
        /// Applies an enhancement-provided item property onto a crafted item,
        /// merging with any existing property of the same type. DMG amounts are
        /// summed together; a conflicting WeaponDamageType is resolved by randomly
        /// keeping one of the two rather than always favoring the latest one applied.
        /// </summary>
        public static void ApplyCraftedItemProperty(uint item, ItemProperty ip)
        {
            var type = GetItemPropertyType(ip);
            var subType = GetItemPropertySubType(ip);
            var amount = GetItemPropertyCostTableValue(ip);

            if (type == ItemPropertyType.WeaponDamageType)
            {
                if (subType == (int)CombatDamageType.Force)
                    return;
                ApplyWeaponDamageTypeProperty(item, ip, subType);
                return;
            }

            // Scan for matches first and remove them in a separate pass afterward -
            // removing an item property while GetNextItemProperty is still iterating
            // shifts the underlying list, which silently skips every other match.
            //
            // Subtype matching is judged off the INCOMING property's subtype, not the
            // existing property's. Property types with no subtype table in
            // itempropdef.2da (DMG, Attack, ForceAttack, Evasion, HPBonus, FP, Stamina,
            // ShieldDeflection, CombatReadiness, StructureBonus, ...) are always packed
            // with subtype -1, but re-querying that -1 back off a property already
            // attached to a live item is not reliable - the engine has no subtype table
            // to round-trip it through. Trusting the freshly-built incoming property's
            // subtype instead of re-reading the attached one is what actually holds: if
            // the enhancement never had a meaningful subtype to begin with, any existing
            // property of the same type is a match; if it does (Defense, Resistance,
            // FoodBonus, DroidStat), only the same subtype matches.
            var matches = new List<ItemProperty>();
            for (var property = GetFirstItemProperty(item); GetIsItemPropertyValid(property); property = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(property) == type &&
                    (subType == -1 || GetItemPropertySubType(property) == subType))
                {
                    amount += GetItemPropertyCostTableValue(property);
                    matches.Add(property);
                }
            }

            foreach (var property in matches)
            {
                RemoveItemProperty(item, property);
            }

            var unpacked = ItemPropertyPlugin.UnpackIP(ip);
            unpacked.CostTableValue = amount;
            ip = ItemPropertyPlugin.PackIP(unpacked);

            BiowareXP2.IPSafeAddItemProperty(item, ip, 0.0f, AddItemPropertyPolicy.IgnoreExisting, false, false);
        }

        /// <summary>
        /// Merges a crafted property into a list of properties by the rules <see cref="ApplyCraftedItemProperty"/> applies to an item:
        /// a property of the same type (and subtype, when the incoming one has one) is summed into one, a weapon keeps one damage type,
        /// and Force is never a weapon damage type. Working on a list lets a craft settle every property before any of them reaches
        /// the item, so the item never has a property removed and re-added: a removal is not committed to the item's saved property
        /// list until later, so a serialized form or copy taken in the same script would still carry the pre-merge property.
        /// </summary>
        public static void MergeCraftedItemProperty(List<ItemProperty> properties, ItemProperty ip)
        {
            var type = GetItemPropertyType(ip);
            var subType = GetItemPropertySubType(ip);

            if (type == ItemPropertyType.WeaponDamageType)
            {
                if (subType == (int)CombatDamageType.Force)
                    return;

                var damageTypes = properties.Where(property => GetItemPropertyType(property) == ItemPropertyType.WeaponDamageType).ToList();
                var keepExisting = damageTypes.Count > 0 &&
                                   GetItemPropertySubType(damageTypes[0]) != subType &&
                                   Random.D100(1) <= 50;
                if (keepExisting)
                    return;

                properties.RemoveAll(property => GetItemPropertyType(property) == ItemPropertyType.WeaponDamageType);
                properties.Add(ip);
                return;
            }

            // The same matching as ApplyCraftedItemProperty: judged off the incoming property's subtype.
            var amount = GetItemPropertyCostTableValue(ip);
            var matches = properties
                .Where(property => GetItemPropertyType(property) == type &&
                                   (subType == -1 || GetItemPropertySubType(property) == subType))
                .ToList();
            foreach (var match in matches)
            {
                amount += GetItemPropertyCostTableValue(match);
                properties.Remove(match);
            }

            var unpacked = ItemPropertyPlugin.UnpackIP(ip);
            unpacked.CostTableValue = amount;
            properties.Add(ItemPropertyPlugin.PackIP(unpacked));
        }

        /// <summary>
        /// A weapon can only carry one damage type. If it already has a different
        /// type than the one being applied now, keep only one - chosen at random
        /// rather than always letting whichever enhancement was socketed last
        /// silently win.
        /// </summary>
        private static void ApplyWeaponDamageTypeProperty(uint item, ItemProperty ip, int subType)
        {
            var damageTypeMatches = new List<ItemProperty>();
            for (var property = GetFirstItemProperty(item); GetIsItemPropertyValid(property); property = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(property) == ItemPropertyType.WeaponDamageType)
                {
                    damageTypeMatches.Add(property);
                }
            }

            var keepExisting = damageTypeMatches.Count > 0 &&
                                GetItemPropertySubType(damageTypeMatches[0]) != subType &&
                                Random.D100(1) <= 50;

            if (keepExisting)
                return;

            foreach (var property in damageTypeMatches)
            {
                RemoveItemProperty(item, property);
            }

            BiowareXP2.IPSafeAddItemProperty(item, ip, 0.0f, AddItemPropertyPolicy.IgnoreExisting, false, false);
        }

        [NWNEventHandler(ScriptName.OnRefineryUsed)]
        public static void UseRefinery()
        {
            var player = GetLastUsedBy();
            Gui.TogglePlayerWindow(player, GuiWindowType.Refinery, null, OBJECT_SELF);
        }

        [NWNEventHandler(ScriptName.OnResearchTerminal)]
        public static void UseResearchTerminal()
        {
            var player = GetLastUsedBy();
            var playerId = GetObjectUUID(player);
            var terminal = OBJECT_SELF;

            if (CraftRankMilestones.GetResearchTier(player) <= 0)
            {
                SendMessageToPC(player, $"Fabrication rank {CraftRankMilestones.RequiredFabricationRankForResearchTier(1)} is required to use research terminals.");
                return;
            }

            var propertyId = Property.GetPropertyId(terminal);

            if (string.IsNullOrWhiteSpace(propertyId))
            {
                SendMessageToPC(player, $"This research terminal cannot be used.");
                return;
            }

            // A job whose recipe this build does not define holds no terminal; its owner is told it cannot be resumed here.
            var jobs = CraftService.Research.ResearchExperimentService.GetTerminalJobs(propertyId);
            if (CraftService.Research.ResearchTerminalRules.DormantJobsOwnedBy(jobs, playerId, RecipeExists).Count > 0)
                SendMessageToPC(player, CraftService.Research.ResearchTerminalRules.DormantJobMessage);

            var dbJob = CraftService.Research.ResearchTerminalRules.SelectJobFor(jobs, playerId, RecipeExists);

            if (dbJob == null)
            {
                var payload = new RecipesPayload(RecipesUIMode.Research, SkillType.Invalid);
                Gui.TogglePlayerWindow(player, GuiWindowType.Recipes, payload, terminal);
            }
            else
            {
                if (dbJob.PlayerId != playerId)
                {
                    var now = DateTime.UtcNow;
                    if (dbJob.DateCompleted > now)
                    {
                        var delta = dbJob.DateCompleted - now;
                        var completionTime = Time.GetTimeLongIntervals(delta, false);
                        SendMessageToPC(player, $"Another player's research job is active. This job will complete in: {completionTime}.");
                    }
                    else
                    {
                        SendMessageToPC(player, $"Another player's research job is active. This job has completed.");
                    }
                }
                else
                {
                    var payload = new ResearchPayload(propertyId, OBJECT_INVALID, RecipeType.Invalid);
                    Gui.TogglePlayerWindow(player, GuiWindowType.Research, payload, terminal);
                }
            }
        }

        /// <summary>
        /// Retrieves a blueprint detail object about an item.
        /// If item is not a blueprint, resulting recipe type will be Invalid.
        /// </summary>
        /// <param name="blueprint">The blueprint item</param>
        /// <returns>A blueprint detail object</returns>
        public static BlueprintDetail GetBlueprintDetails(uint blueprint)
        {
            var blueprintDetail = new BlueprintDetail();
            var recipeId = GetLocalInt(blueprint, "BLUEPRINT_RECIPE_ID");
            blueprintDetail.Recipe = (RecipeType)recipeId;
            blueprintDetail.RandomEnhancementSlotGranted = GetLocalBool(blueprint, "BLUEPRINT_RANDOM_ENHANCEMENT_SLOT_GRANTED");
            blueprintDetail.GuaranteedTraits = ShipTraitRules.Parse(GetLocalString(blueprint, ShipBlueprintRules.GuaranteedTraitsVariable));
            blueprintDetail.PrototypeTechUsed = GetLocalBool(blueprint, ShipBlueprintRules.PrototypeTechVariable);

            var blueprintProperties = new List<(ItemProperty Property, ItemPropertyType Type, int SubType, int CostValue)>();
            for (var ip = GetFirstItemProperty(blueprint); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(blueprint))
            {
                blueprintProperties.Add((
                    ip,
                    GetItemPropertyType(ip),
                    GetItemPropertySubType(ip),
                    GetItemPropertyCostTableValue(ip)));
            }

            for (var index = 0; index < blueprintProperties.Count; index++)
            {
                var property = blueprintProperties[index];
                var type = property.Type;
                var subType = property.SubType;
                var costValue = property.CostValue;

                if (type == ItemPropertyType.Blueprint)
                {
                    if (subType == (int)BlueprintSubType.Level)
                    {
                        blueprintDetail.Level = costValue;
                    }
                    else if (subType == (int)BlueprintSubType.LicensedRuns)
                    {
                        blueprintDetail.LicensedRuns = costValue;
                    }
                    else if (subType == (int)BlueprintSubType.ItemBonuses)
                    {
                        blueprintDetail.ItemBonuses = costValue;
                    }
                    else if (subType == (int)BlueprintSubType.CreditReduction)
                    {
                        blueprintDetail.CreditReduction = costValue;
                    }
                    else if (subType == (int)BlueprintSubType.TimeReduction)
                    {
                        blueprintDetail.TimeReduction = costValue;
                    }
                    else if (subType == (int)BlueprintSubType.EnhancementSlots)
                    {
                        blueprintDetail.EnhancementSlots = costValue;
                    }
                }
                else if (type == ItemPropertyType.ArmorEnhancement ||
                         type == ItemPropertyType.WeaponEnhancement ||
                         type == ItemPropertyType.StructureEnhancement ||
                         type == ItemPropertyType.FoodEnhancement ||
                         type == ItemPropertyType.StarshipEnhancement ||
                         type == ItemPropertyType.ModuleEnhancement ||
                         type == ItemPropertyType.DroidEnhancement)
                {
                    var damageType = CombatDamageType.Invalid;
                    var enhancementSubType = (EnhancementSubType)subType;
                    if (type == ItemPropertyType.WeaponEnhancement &&
                        IsWeaponDamageEnhancement(enhancementSubType) &&
                        index + 1 < blueprintProperties.Count &&
                        blueprintProperties[index + 1].Type == ItemPropertyType.WeaponDamageType &&
                        Enum.IsDefined(typeof(CombatDamageType), blueprintProperties[index + 1].SubType))
                    {
                        damageType = (CombatDamageType)blueprintProperties[index + 1].SubType;
                        index++;
                    }

                    blueprintDetail.GuaranteedBonuses.AddRange(BuildItemPropertiesForEnhancement(enhancementSubType, costValue, damageType));
                }

            }

            return blueprintDetail;
        }

        /// <summary>
        /// Sets details about a blueprint onto the item.
        /// These are a combination of item properties and local variables set onto the item.
        /// </summary>
        /// <param name="blueprint">The blueprint to modify.</param>
        /// <param name="blueprintDetail">The details about the blueprint.</param>
        public static void SetBlueprintDetails(uint blueprint, BlueprintDetail blueprintDetail)
        {
            if (blueprintDetail.LicensedRuns <= 0)
            {
                DestroyObject(blueprint);
                return;
            }

            SetLocalInt(blueprint, "BLUEPRINT_RECIPE_ID", (int)blueprintDetail.Recipe);
            SetLocalBool(blueprint, "BLUEPRINT_RANDOM_ENHANCEMENT_SLOT_GRANTED", blueprintDetail.RandomEnhancementSlotGranted);
            if (blueprintDetail.GuaranteedTraits.Count > 0)
                SetLocalString(blueprint, ShipBlueprintRules.GuaranteedTraitsVariable, ShipTraitRules.Format(blueprintDetail.GuaranteedTraits));
            if (blueprintDetail.PrototypeTechUsed)
                SetLocalBool(blueprint, ShipBlueprintRules.PrototypeTechVariable, true);

            BiowareXP2.IPSafeAddItemProperty(blueprint, ItemPropertyCustom(ItemPropertyType.Blueprint, (int)BlueprintSubType.Level, blueprintDetail.Level), 0f, AddItemPropertyPolicy.ReplaceExisting, false, false);
            BiowareXP2.IPSafeAddItemProperty(blueprint, ItemPropertyCustom(ItemPropertyType.Blueprint, (int)BlueprintSubType.LicensedRuns, blueprintDetail.LicensedRuns), 0f, AddItemPropertyPolicy.ReplaceExisting, false, false);
            BiowareXP2.IPSafeAddItemProperty(blueprint, ItemPropertyCustom(ItemPropertyType.Blueprint, (int)BlueprintSubType.ItemBonuses, blueprintDetail.ItemBonuses), 0f, AddItemPropertyPolicy.ReplaceExisting, false, false);
            BiowareXP2.IPSafeAddItemProperty(blueprint, ItemPropertyCustom(ItemPropertyType.Blueprint, (int)BlueprintSubType.CreditReduction, blueprintDetail.CreditReduction), 0f, AddItemPropertyPolicy.ReplaceExisting, false, false);
            BiowareXP2.IPSafeAddItemProperty(blueprint, ItemPropertyCustom(ItemPropertyType.Blueprint, (int)BlueprintSubType.TimeReduction, blueprintDetail.TimeReduction), 0f, AddItemPropertyPolicy.ReplaceExisting, false, false);
            BiowareXP2.IPSafeAddItemProperty(blueprint, ItemPropertyCustom(ItemPropertyType.Blueprint, (int)BlueprintSubType.EnhancementSlots, blueprintDetail.EnhancementSlots), 0f, AddItemPropertyPolicy.ReplaceExisting, false, false);

        }

        private static int CalculateResearchCost(RecipeType recipe, int blueprintLevel, int baseConstant, float reductionBonus)
        {
            // An unregistered recipe has no level to price; every craft and research of one is refused before anything is charged
            // (GetUnavailableRecipeProblem), so this only keeps a display from throwing.
            if (!TryGetRecipe(recipe, out var recipeDetail))
                return 0;

            var perkLevel = recipeDetail.Level / 10 + 1;
            if (perkLevel > 5)
                perkLevel = 5;

            var price = baseConstant * (Math.Pow(perkLevel, 2.2f) * Math.Pow(blueprintLevel, 2f));
            price += price * recipeDetail.ResearchCostModifier;
            price -= reductionBonus * price;

            return (int)price;
        }

        /// <summary>
        /// Calculates the credit cost to craft a blueprint.
        /// </summary>
        /// <param name="blueprint">The blueprint to craft.</param>
        /// <returns>The number of credits to charge the player to craft the item.</returns>
        public static int CalculateBlueprintCraftCreditCost(uint blueprint)
        {
            var blueprintDetail = GetBlueprintDetails(blueprint);
            var reductionBonus = blueprintDetail.CreditReduction * 0.01f;
            return CalculateResearchCost(blueprintDetail.Recipe, blueprintDetail.Level, 80, reductionBonus);
        }

        /// <summary>
        /// Calculates the credit cost to research a blueprint.
        /// </summary>
        /// <param name="recipe">The recipe to research</param>
        /// <param name="blueprintLevel">The level of the blueprint</param>
        /// <param name="reductionBonus">The % reduction towards credit cost to research</param>
        /// <returns>The number of credits to charge the player to research the blueprint.</returns>
        public static int CalculateBlueprintResearchCreditCost(RecipeType recipe, int blueprintLevel, int reductionBonus)
        {
            return CalculateResearchCost(recipe, blueprintLevel, 200, reductionBonus * 0.01f);
        }

        /// <summary>
        /// Calculates the number of seconds it takes to research a blueprint.
        /// </summary>
        /// <param name="recipe">The recipe to research</param>
        /// <param name="blueprintLevel">The level of the blueprint</param>
        /// <param name="reductionBonus">The % reduction towards credit cost to research</param>
        /// <returns>The number of seconds to wait before the blueprint is researched to the next level.</returns>
        public static int CalculateBlueprintResearchSeconds(RecipeType recipe, int blueprintLevel, int reductionBonus)
        {
            return CalculateResearchCost(recipe, blueprintLevel, 200, reductionBonus * 0.01f);
        }

        /// <summary>
        /// When a property is removed, also remove any associated research jobs.
        /// </summary>
        [NWNEventHandler(ScriptName.OnSwlorDeleteProperty)]
        public static void OnRemoveProperty()
        {
            var propertyId = EventsPlugin.GetEventData("PROPERTY_ID");
            var dbQuery = new DBQuery<ResearchJob>()
                .AddFieldSearch(nameof(ResearchJob.ParentPropertyId), propertyId, false);
            var dbJobs = DB.Search(dbQuery).ToList();

            foreach (var dbJob in dbJobs)
            {
                CraftService.Research.ResearchExperimentService.DeleteJob(dbJob);
            }
        }
    }
}

