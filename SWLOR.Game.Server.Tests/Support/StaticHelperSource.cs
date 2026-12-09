using System.Reflection;
using Microsoft.CodeAnalysis;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The source of the static helpers, rule objects and collaborators wherever it lives, for the tests that guard a rule by reading
/// the code. The static helper conversion (<c>Readmes/MaintainabilityRefactorStaticHelpers.md</c>) turns each of them into a
/// service, a fold into an existing service, a checker, a private collaborator or a part, one pull request at a time; a test reads
/// the code through this class and keeps its needles, so a move changes this one place.
/// <para>
/// <b>Where a member lives.</b> <see cref="Homes"/> lists, for each file a helper started in, the files that hold its code, in
/// reading order: the file itself, then the files the map names (the service, the host it folds into, the part). A home that does
/// not exist is skipped. <see cref="Member"/> finds a member by name in the homes of one file; a name declared in two homes is an
/// error, so a copy left behind by a move shows.
/// </para>
/// <para>
/// <b>Receivers.</b> The moves change the receiver of a call and nothing else, so the text is read with those receivers dropped
/// (<see cref="Normalise"/>): <c>Name.</c> and <c>NameService.</c> for a type of the table or a <c>GameServices</c> property (code that
/// moves into a service reads the others through injected fields), the same behind <c>GameServices.</c>, <c>_name.</c> for the field
/// a caller holds the service in, <c>requirement.</c> for the rule a checker reads and <c>detail.</c> for the quest the quest lifecycle
/// reads (P5-12i2). A needle is
/// written without a receiver and matches before and after a move; nothing else is rewritten, so a changed condition, a removed or
/// reordered call, or a different argument still fails a needle. A needle that names a declaration leaves out its modifiers, which
/// a move may change (<c>static</c> dropped, <c>private</c> raised).
/// </para>
/// <para>
/// A later move adds the homes of its files to <see cref="Homes"/> and edits no needle. A type with a file of its own (a collaborator
/// or a rule type) keeps that file as its first home; a type that dissolves into a service lists the service file after it.
/// </para>
/// </summary>
public static class StaticHelperSource
{
    /// <summary>
    /// For each file the helpers started in (by file name), the files that hold its code, relative to <c>SWLOR.Game.Server</c>, in
    /// reading order, the file itself first. Later pull requests add the files their moves create to the end of a list.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Homes = BuildHomes();

    private static readonly Lazy<StaticHelperReader> Reader =
        new(() => new StaticHelperReader(FindRepositoryRoot(), Homes, ServiceNames()));

    /// <summary>The combined text of one or more files and their homes, in the order given, receivers dropped.</summary>
    public static string Read(params string[] fileNames) => Reader.Value.Read(fileNames);

    /// <summary>The text of the homes of these files as the files hold it, receivers kept, for a harness that compiles it; a needle never reads this.</summary>
    public static string ReadRaw(params string[] fileNames) => Reader.Value.ReadRaw(fileNames);

    /// <summary>The full paths of the homes of these files that exist, in reading order.</summary>
    public static IReadOnlyList<string> PathsOf(params string[] fileNames) => Reader.Value.PathsOf(fileNames);

    /// <summary>The server-relative homes of a file name, in reading order (existing or not).</summary>
    public static IReadOnlyList<string> HomesOf(string fileName) => Reader.Value.HomesOf(fileName);

    /// <summary>The text of the member of this name in whichever home of the file declares it, receivers dropped.</summary>
    public static string Member(string fileName, string name) => Reader.Value.Member(fileName, name);

    /// <summary>The text of each of these members of a file, in the order given.</summary>
    public static string Members(string fileName, params string[] names) => Reader.Value.Members(fileName, names);

    /// <summary>The home, relative to <c>SWLOR.Game.Server</c>, that <see cref="Member"/> reads for a name.</summary>
    public static string HomeOf(string fileName, string name) => Reader.Value.HomeOf(fileName, name);

    /// <summary>The text of a file and its homes when it holds every needle; otherwise an error that names the file and the needle.</summary>
    public static string Require(string fileName, params string[] needles) => Reader.Value.Require(fileName, needles);

    /// <summary>Every node of a type across the homes of these files, receivers dropped.</summary>
    public static IEnumerable<TNode> NodesOf<TNode>(params string[] fileNames)
        where TNode : SyntaxNode =>
        Reader.Value.NodesOf<TNode>(fileNames);

    /// <summary>A file's text with the receivers the moves change dropped.</summary>
    public static string Normalise(string text) => Reader.Value.Normalise(text);

    /// <summary>
    /// A declaration needle without its leading modifiers (<c>public static int Foo(uint x)</c> reads <c>int Foo(uint x)</c>): a move
    /// drops <c>static</c> or raises <c>private</c>, so a needle names the type and the member only.
    /// </summary>
    public static string WithoutModifiers(string declaration) => StaticHelperReader.WithoutModifiers(declaration);

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> BuildHomes() =>
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["AIContext.cs"] = ["Domain/Creatures/AIContext.cs"],
            ["AIScore.cs"] = ["Domain/Creatures/AIScore.cs", "Domain/Creatures/AIScoreService.cs"],
            ["AITarget.cs"] = ["Domain/Creatures/AITarget.cs", "Domain/Creatures/AITargetService.cs"],
            ["AbilityEffectScaling.cs"] = ["Domain/Combat/AbilityEffectScaling.cs", "Domain/Combat/AbilityEffectScalingService.cs"],
            ["AbilityRequirementFP.cs"] = ["Domain/Character/AbilityRequirementFP.cs", "Domain/Abilities/AbilityRequirementCheckService.cs"],
            ["AbilityRequirementItem.cs"] = ["Domain/Abilities/AbilityRequirementItem.cs", "Domain/Abilities/AbilityRequirementCheckService.cs"],
            ["AbilityRequirementStamina.cs"] = ["Domain/Character/AbilityRequirementStamina.cs", "Domain/Abilities/AbilityRequirementCheckService.cs"],
            ["AbilityTargeting.cs"] = ["Domain/Combat/AbilityTargeting.cs", "Domain/Combat/AbilityTargetingService.cs"],
            ["AnimationPreviewCatalog.cs"] = ["Domain/Abilities/AnimationPreviewCatalog.cs", "Domain/Abilities/AnimationPreviewCatalogService.cs"],
            ["ArmorPartAppearanceService.cs"] = ["Domain/Companions/ArmorPartAppearanceService.cs"],
            ["BeastAssistedKillObjective.cs"] = ["Domain/Quests/BeastAssistedKillObjective.cs", "Domain/Quests/QuestObjectiveService.cs"],
            ["BeastCombatStatCalculator.cs"] = ["Domain/Companions/BeastCombatStatCalculator.cs"],
            ["BeastResistanceCalculator.cs"] = ["Domain/Companions/BeastResistanceCalculator.cs", "Domain/Companions/BeastResistanceCalculatorService.cs"],
            ["BeastStableCapacity.cs"] = ["Domain/Companions/BeastStableCapacity.cs", "Domain/Companions/BeastStableCapacityService.cs"],
            ["CapstoneProofKillObjective.cs"] = ["Domain/Quests/CapstoneProofKillObjective.cs", "Domain/Quests/QuestObjectiveService.cs"],
            ["CircuitPerkLines.cs"] = ["Domain/Crafting/Minigame/Circuit/CircuitPerkLines.cs"],
            ["CircuitStyles.cs"] = ["Domain/Crafting/Minigame/Circuit/CircuitStyles.cs", "Domain/Crafting/Minigame/Circuit/CircuitStylesService.cs"],
            ["CombatAreaPulses.cs"] = ["Domain/Abilities/CombatAreaPulses.cs", "Domain/Abilities/AbilityService.cs"],
            ["CombatObjective.cs"] = ["Domain/Quests/CombatObjective.cs", "Domain/Quests/QuestObjectiveService.cs"],
            ["CombatRecordAbilityCostScope.cs"] = ["Domain/Combat/CombatRecordAbilityCostScope.cs"],
            ["CombatRecordAttributionScope.cs"] = ["Domain/Foundation/CombatRecordAttributionScope.cs"],
            ["CombatRecordHealingReactionScope.cs"] = ["Domain/Foundation/CombatRecordHealingReactionScope.cs"],
            ["CraftEnhancementReader.cs"] = ["Domain/Crafting/Minigame/CraftEnhancementReader.cs", "Domain/Crafting/Minigame/CraftEnhancementReaderService.cs"],
            ["CraftMinigameXp.cs"] = ["Domain/Crafting/Minigame/CraftMinigameXp.cs", "Domain/Crafting/Minigame/CraftMinigameXpService.cs"],
            ["CraftRankMilestones.cs"] = ["Domain/Crafting/CraftRankMilestones.cs", "Domain/Crafting/CraftRankMilestonesService.cs"],
            ["CraftSessionLifecycle.cs"] = ["Domain/Crafting/Minigame/CraftSessionLifecycle.cs"],
            ["CreatureStatusEffect.cs"] = ["Domain/Character/CreatureStatusEffect.cs"],
            ["DMActions.cs"] = ["Domain/Administration/DMActions.cs", "Domain/Administration/DMActionsService.cs"],
            ["DroidControllerReader.cs"] = ["Domain/Companions/DroidControllerReader.cs"],
            ["DroidInstructions.cs"] = ["Domain/Companions/DroidInstructions.cs", "Domain/Companions/DroidInstructionsService.cs"],
            ["EquipmentPredicates.cs"] = ["Domain/Items/EquipmentPredicates.cs", "Domain/Combat/EquipmentPredicatesService.cs"],
            ["EquipmentStatTotals.cs"] = ["Domain/Character/EquipmentStatTotals.cs"],
            ["EquippedItemAppearance.cs"] = ["Domain/Companions/EquippedItemAppearance.cs", "Domain/Companions/ItemAppearanceRefreshService.cs"],
            ["EshanDailySupplyPrerequisite.cs"] = ["Domain/Quests/EshanDailySupplyPrerequisite.cs", "Domain/Quests/QuestPrerequisiteService.cs"],
            ["FabricatorSetup.cs"] = ["Domain/Crafting/Minigame/Fabricator/FabricatorSetup.cs", "Domain/Crafting/CraftService.cs"],
            ["FishingFightLifecycle.cs"] = ["Domain/World/FishingFightLifecycle.cs"],
            ["ForgePerkLines.cs"] = ["Domain/Crafting/Minigame/Forge/ForgePerkLines.cs"],
            ["ForgeStyles.cs"] = ["Domain/Crafting/Minigame/Forge/ForgeStyles.cs", "Domain/Crafting/Minigame/Forge/ForgeStylesService.cs"],
            ["GatheringLevels.cs"] = ["Domain/Crafting/GatheringLevels.cs"],
            ["GatheringPerkLines.cs"] = ["Domain/Crafting/Minigame/Gathering/GatheringPerkLines.cs"],
            ["GatheringStyles.cs"] = ["Domain/Crafting/Minigame/Gathering/GatheringStyles.cs", "Domain/Crafting/Minigame/Gathering/GatheringStylesService.cs"],
            ["GuiWindowBuilder.cs"] = ["Domain/UI/GuiWindowBuilder.cs"],
            ["GuildTaskXpReward.cs"] = ["Domain/Quests/GuildTaskXpReward.cs", "Domain/Quests/QuestRewardService.cs"],
            ["HelmetModelRendererService.cs"] = ["Domain/Companions/HelmetModelRendererService.cs"],
            ["IncubationProjection.cs"] = ["Domain/Companions/IncubationProjection.cs"],
            ["KeyItemIcon.cs"] = ["Domain/Items/KeyItemIcon.cs", "Domain/Items/KeyItemIconService.cs"],
            ["KillTargetObjective.cs"] = ["Domain/Quests/KillTargetObjective.cs", "Domain/Quests/QuestObjectiveService.cs"],
            ["LeadershipCommandScaling.cs"] = ["Domain/Combat/LeadershipCommandScaling.cs", "Domain/Combat/LeadershipCommandScalingService.cs"],
            ["LightsaberAudio.cs"] = ["Domain/Combat/LightsaberAudio.cs", "Domain/Combat/LightsaberAudioService.cs"],
            ["ManagedEntryDepth.cs"] = ["Core/ManagedEntryDepth.cs"],
            ["MutationRequirementDayOfWeek.cs"] = ["Domain/Companions/MutationRequirementDayOfWeek.cs", "Domain/Companions/BeastIncubationService.cs"],
            ["MutationRequirementEnzyme.cs"] = ["Domain/Companions/MutationRequirementEnzyme.cs", "Domain/Companions/BeastIncubationService.cs"],
            ["MutationRequirementMinimumChance.cs"] = ["Domain/Companions/MutationRequirementMinimumChance.cs", "Domain/Companions/BeastIncubationService.cs"],
            ["NeckAppearanceService.cs"] = ["Domain/Companions/NeckAppearanceService.cs"],
            ["NeckAppearanceSerializationHook.cs"] = ["Domain/Companions/NeckAppearanceSerializationHook.cs"],
            ["NeckModelRendererService.cs"] = ["Domain/Companions/NeckModelRendererService.cs"],
            ["NwnCraftSessionWorld.cs"] = ["Domain/Crafting/Minigame/NwnCraftSessionWorld.cs"],
            ["NwnFishingFightWorld.cs"] = ["Domain/World/NwnFishingFightWorld.cs"],
            ["NwnPayoutWorld.cs"] = ["Domain/Crafting/Research/NwnPayoutWorld.cs"],
            ["NwnProspectingWorld.cs"] = ["Domain/Crafting/NwnProspectingWorld.cs"],
            ["NwnQuickCraftWorld.cs"] = ["Domain/Crafting/Minigame/NwnQuickCraftWorld.cs"],
            ["NwnScavengeWorld.cs"] = ["Domain/Crafting/NwnScavengeWorld.cs"],
            ["PartSkinModelRendererService.cs"] = ["Domain/Companions/PartSkinModelRendererService.cs"],
            ["PerkRequirementBeastLevel.cs"] = ["Domain/Character/PerkRequirementBeastLevel.cs", "Domain/Character/PerkService.cs"],
            ["PerkRequirementBeastRole.cs"] = ["Domain/Character/PerkRequirementBeastRole.cs", "Domain/Character/PerkService.cs", "Domain/Companions/BeastMasteryService.cs"],
            ["PerkRequirementCannotHavePerk.cs"] = ["Domain/Character/PerkRequirementCannotHavePerk.cs", "Domain/Character/PerkService.cs"],
            ["PerkRequirementCategory.cs"] = ["Domain/Character/PerkRequirementCategory.cs"],
            ["PerkRequirementCharacterType.cs"] = ["Domain/Character/PerkRequirementCharacterType.cs", "Domain/Character/PerkService.cs"],
            ["PerkRequirementMustHavePerk.cs"] = ["Domain/Character/PerkRequirementMustHavePerk.cs", "Domain/Character/PerkService.cs"],
            ["PerkRequirementQuest.cs"] = ["Domain/Character/PerkRequirementQuest.cs", "Domain/Character/PerkService.cs", "Domain/Quests/QuestService.cs"],
            ["PerkRequirementSkill.cs"] = ["Domain/Character/PerkRequirementSkill.cs", "Domain/Character/PerkService.cs"],
            ["PerkRequirementUnlock.cs"] = ["Domain/Character/PerkRequirementUnlock.cs", "Domain/Character/PerkService.cs"],
            ["PistolAnimationRemap.cs"] = ["Domain/Combat/PistolAnimationRemap.cs", "Domain/Combat/PistolAnimationService.cs"],
            ["PlayerFileCheckpointHook.cs"] = ["Domain/Crafting/Minigame/PlayerFileCheckpointHook.cs"],
            ["PlayerShipAccess.cs"] = ["Domain/Space/PlayerShipAccess.cs", "Domain/Space/PlayerShipAccessService.cs"],
            ["PlayerTemporaryEffects.cs"] = ["Domain/Character/PlayerTemporaryEffects.cs", "Domain/Character/PlayerTemporaryEffectsService.cs"],
            ["QuestContractFactory.cs"] = ["Domain/Quests/QuestContractFactory.cs"],
            ["QuestContractPrerequisite.cs"] = ["Domain/Quests/QuestContractPrerequisite.cs", "Domain/Quests/QuestPrerequisiteService.cs"],
            ["QuestContractReward.cs"] = ["Domain/Quests/QuestContractReward.cs", "Domain/Quests/QuestRewardService.cs"],
            ["QuestDetail.cs"] = ["Domain/Quests/QuestDetail.cs", "Domain/Quests/QuestLifecycleService.cs"],
            ["QuestObjectives.cs"] = ["Domain/Quests/QuestObjectives.cs", "Domain/Quests/QuestObjectiveService.cs"],
            ["QuestPrerequisites.cs"] = ["Domain/Quests/QuestPrerequisites.cs", "Domain/Quests/QuestPrerequisiteService.cs"],
            ["QuestRewards.cs"] = ["Domain/Quests/QuestRewards.cs", "Domain/Quests/QuestRewardService.cs"],
            ["RecipePerkRequirement.cs"] = ["Domain/Crafting/RecipePerkRequirement.cs", "Domain/Crafting/CraftService.cs"],
            ["RecipeUnlockRequirement.cs"] = ["Domain/Crafting/RecipeUnlockRequirement.cs", "Domain/Crafting/CraftService.cs"],
            ["ResearchXpRules.cs"] = ["Domain/Crafting/Research/ResearchXpRules.cs"],
            ["ReviveRules.cs"] = ["Domain/Combat/ReviveRules.cs", "Domain/Combat/ReviveRulesService.cs"],
            ["RobeAppearanceService.cs"] = ["Domain/Companions/RobeAppearanceService.cs"],
            ["RobeModelRendererService.cs"] = ["Domain/Character/RobeModelRendererService.cs"],
            ["SavedCharacter.cs"] = ["Domain/Foundation/SavedCharacter.cs"],
            ["SavedCharacterData.cs"] = ["Domain/Foundation/SavedCharacterData.cs", "Domain/Foundation/SavedCharacterDataService.cs"],
            ["SavedCharacterDataStore.cs"] = ["Domain/Foundation/SavedCharacterDataStore.cs", "Domain/Foundation/SavedCharacterDataService.cs"],
            ["SavedItem.cs"] = ["Domain/Foundation/SavedItem.cs"],
            ["ServerMigrationProgress.cs"] = ["Domain/Foundation/ServerMigrationProgress.cs"],
            ["ServerRestart.cs"] = ["Domain/Gameplay/ServerRestart.cs", "Domain/Gameplay/ServerRestartService.cs"],
            ["ShoulderModelRendererService.cs"] = ["Domain/Companions/ShoulderModelRendererService.cs"],
            ["SpaceObjectBuilder.cs"] = ["Domain/Space/SpaceObjectBuilder.cs"],
            ["StatusEffectSelectors.cs"] = ["Domain/Character/StatusEffectSelectors.cs"],
            ["StructureChangedAction.cs"] = ["Domain/World/StructureChangedAction.cs"],
            ["TemporaryHitPointEffects.cs"] = ["Domain/Character/TemporaryHitPointEffects.cs", "Domain/Character/TemporaryHitPointEffectsService.cs"],
            ["TintMapColorResolverService.cs"] = ["Domain/Companions/TintMapColorResolverService.cs"],
            ["TintMapMaterialRegistryService.cs"] = ["Domain/Companions/TintMapMaterialRegistryService.cs"],
            ["TintMapModelResolverService.cs"] = ["Domain/Companions/TintMapModelResolverService.cs"],
            ["TwinPistolEquipmentValidation.cs"] = ["Feature/TwinPistolEquipmentValidation.cs", "Domain/Combat/TwinPistolEquipmentErrors.cs", "Domain/Combat/TwinPistolEquipmentErrorsService.cs"],
            ["TwinPistolTrialObjective.cs"] = ["Domain/Quests/TwinPistolTrialObjective.cs", "Domain/Quests/QuestObjectiveService.cs"],
            ["WeaponAttackTiming.cs"] = ["Domain/Combat/WeaponAttackTiming.cs", "Domain/Combat/WeaponAttackTimingService.cs"],
            ["WeaponDamage.cs"] = ["Domain/Combat/WeaponDamage.cs", "Domain/Items/EquipmentPredicates.cs", "Domain/Combat/WeaponDamageService.cs", "Domain/Combat/EquipmentPredicatesService.cs"],
            ["WeaponImpactProfile.cs"] = ["Domain/Combat/WeaponImpactProfile.cs", "Domain/Combat/AbilityImpactStore.cs"],
            ["WeaponShotProfile.cs"] = ["Domain/Combat/WeaponShotProfile.cs", "Domain/Combat/CombatShotProfileService.cs"]
        };

    // Every property of GameServices is a receiver the moves change: code that moves into a service reads through the field the
    // service takes it in (DB.Set( becomes _db.Set(). The names come from the type by reflection, so a property a pull request
    // adds is covered. The type is named by its full name, not as an identifier, so the static lookup baseline stays as it is.
    private static IEnumerable<string> ServiceNames() =>
        typeof(ICombatService).Assembly.GetType("SWLOR.Game.Server.Composition.GameServices", throwOnError: true)!
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Select(property => property.Name);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate SWLOR.Game.Server.sln from the test directory.");
    }
}
