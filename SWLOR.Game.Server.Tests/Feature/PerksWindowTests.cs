using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Feature.PerkDefinition;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

public class PerksWindowTests
{
    [Test]
    public void SortOptions_AreEmbeddedInThePerksWindowLayout()
    {
        var root = FindRepositoryRoot();
        var definitionSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "PerksDefinition.cs"));
        var viewModelSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ViewModel",
            "PerksViewModel.cs"));

        definitionSource.Should().Contain(".AddOption(\"Alphabetical (A-Z)\", 0)");
        definitionSource.Should().Contain(".AddOption(\"Alphabetical (Z-A)\", 1)");
        definitionSource.Should().Contain(".AddOption(\"Skill Level (Asc)\", 2)");
        definitionSource.Should().Contain(".AddOption(\"Skill Level (Desc)\", 3)");
        definitionSource.Should().NotContain("model => model.SortOptions");
        viewModelSource.Should().NotContain("public GuiBindingList<GuiComboEntry> SortOptions");
        viewModelSource.Should().NotContain("SortAlphabeticalAscending");
    }

    [Test]
    public void DefaultSort_IsSkillLevelAscendingForEveryPerkMode()
    {
        var root = FindRepositoryRoot();
        var viewModelSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ViewModel",
            "PerksViewModel.cs"));

        viewModelSource.Should().Contain(
            "SelectedSortOrderId = (int)PerkSortOrder.SkillLevelAscending;");
        viewModelSource.Should().NotContain(
            "SelectedSortOrderId = (int)PerkSortOrder.AlphabeticalAscending;");
    }

    [Test]
    public void SelectedPerkDetails_ShowVisibleRecastGroupAfterCategory()
    {
        var root = FindRepositoryRoot();
        var viewModelSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ViewModel",
            "PerksViewModel.cs"));
        var perkSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Service",
            "Perk.cs"));
        var recastSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Service",
            "Recast.cs"));

        viewModelSource.Should().Contain("selectedDetails += $\"[{categoryDetail.Name}]\\n\";");
        viewModelSource.Should().Contain("var recastGroupText = BuildRecastGroupText(detail);");
        viewModelSource.Should().Contain("selectedDetails += recastGroupText + \"\\n\";");
        viewModelSource.Should().Contain("Perk.GetActiveAbilityRecastGroup(detail.Type)");
        viewModelSource.Should().Contain("Recast.IsRecastGroupVisible(recastGroup)");
        viewModelSource.Should().Contain("Recast.GetRecastGroupDisplayName(recastGroup)");
        viewModelSource.Should().Contain("recastGroup == RecastGroup.Invalid");
        viewModelSource.Should().NotContain("Recast Groups");
        var recastMethodStart = viewModelSource.IndexOf("private static string BuildRecastGroupText(", StringComparison.Ordinal);
        var recastMethodEnd = viewModelSource.IndexOf("private (bool meetsRequirements,", recastMethodStart, StringComparison.Ordinal);
        viewModelSource[recastMethodStart..recastMethodEnd].Should().NotContain("string.Join",
            "the recast display must use one active ability group rather than joining every granted feat");
        perkSource.Should().Contain("private static readonly Dictionary<PerkType, RecastGroup> _activeAbilityRecastGroupByPerk");
        perkSource.Should().Contain("public static RecastGroup GetActiveAbilityRecastGroup(PerkType perkType)");
        recastSource.Should().Contain("private static readonly Dictionary<RecastGroup, string> _recastNames");
        recastSource.Should().Contain("private static readonly HashSet<RecastGroup> _visibleRecastGroups");

        var categoryIndex = viewModelSource.IndexOf("selectedDetails += $\"[{categoryDetail.Name}]\\n\";");
        var recastIndex = viewModelSource.IndexOf("var recastGroupText = BuildRecastGroupText(detail);");
        var currentUpgradeIndex = viewModelSource.IndexOf("if (currentUpgrade != null)");

        categoryIndex.Should().BeLessThan(recastIndex);
        recastIndex.Should().BeLessThan(currentUpgradeIndex);
    }

    [Test]
    public void ForceAffinity_ShowsCompactStatusAndSelectedForcePerkContext()
    {
        var root = FindRepositoryRoot();
        var definitionSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "PerksDefinition.cs"));
        var viewModelSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ViewModel",
            "PerksViewModel.cs"));

        definitionSource.Should().Contain("model => model.IsForceAffinityVisible");
        definitionSource.Should().Contain("model => model.ForceAffinityHeading");
        definitionSource.Should().Contain("model => model.ForceAffinityColor");
        definitionSource.Should().NotContain("model => model.ForceAffinityExplanation");

        viewModelSource.Should().Contain("dbPlayer.CharacterType == CharacterType.ForceSensitive");
        viewModelSource.Should().Contain("FORCE AFFINITY: {affinityLabel}");
        viewModelSource.Should().NotContain("public string ForceAffinityExplanation");
        viewModelSource.Should().NotContain("Owning any rank of a Light power contributes +1; a Dark power contributes -1.");
        viewModelSource.Should().Contain("detail.ForceAffinityType.Value == ForceAffinityType.Light ? \"LIGHT\" : \"DARK\"");
        viewModelSource.Should().Contain("{alignment}-ALIGNED FORCE POWER");
        viewModelSource.Should().Contain("UNIVERSAL FORCE POWER");
        viewModelSource.Should().Contain("Perk.GetForceAffinityMagnitudeMultiplier(Player, detail.Type)");
        viewModelSource.Should().Contain("Perk.GetForceAffinityHitChanceAdjustment(Player, detail.Type)");
        viewModelSource.Should().Contain("additional ranks do not add more affinity");
    }

    [Test]
    public void NativeStealthMode_IsAddedAndRemovedAsAModeToggle()
    {
        var root = FindRepositoryRoot();
        var viewModelSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ViewModel",
            "PerksViewModel.cs"));

        viewModelSource.Should().NotContain("PerkType.Stealth");
        viewModelSource.Should().Contain("Perk.GetPerkDetails(perkType).HotBarActionModes");
        viewModelSource.Should().Contain("AddModeToggleToHotBar(actionMode);");
        viewModelSource.Should().Contain("PlayerQuickBarSlot.ToggleMode((int)mode)");
        viewModelSource.Should().Contain("foreach (var actionMode in perkDetail.HotBarActionModes)");
        viewModelSource.Should().Contain("RemoveModeToggleFromHotBar(actionMode);");

        var matcher = typeof(PerksViewModel).GetMethod(
            "IsModeHotBarSlot",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        var stealthMode = new QuickBarSlot
        {
            ObjectType = QuickBarSlotType.ModeToggle,
            INTParam1 = (int)ActionMode.Stealth,
        };
        var stealthFeat = new QuickBarSlot
        {
            ObjectType = QuickBarSlotType.Feat,
            INTParam1 = (int)ActionMode.Stealth,
        };
        var detectMode = new QuickBarSlot
        {
            ObjectType = QuickBarSlotType.ModeToggle,
            INTParam1 = (int)ActionMode.Detect,
        };

        matcher.Invoke(null, new object[] { stealthMode, ActionMode.Stealth }).Should().Be(true);
        matcher.Invoke(null, new object[] { stealthFeat, ActionMode.Stealth }).Should().Be(false);
        matcher.Invoke(null, new object[] { detectMode, ActionMode.Stealth }).Should().Be(false);
    }

    [Test]
    public void SkillLevelSort_UnlearnedPerksUseFirstRequiredSkillLevel()
    {
        var detail = BuildPerkDetail((1, 10), (2, 20), (3, 30));

        GetRequiredSkillLevelSortOrder(detail, 0).Should().Be(10);
    }

    [Test]
    public void SkillLevelSort_InProgressPerksUseNextRequiredSkillLevel()
    {
        var detail = BuildPerkDetail((1, 10), (2, 20), (3, 30));

        GetRequiredSkillLevelSortOrder(detail, 1).Should().Be(20);
    }

    [Test]
    public void SkillLevelSort_MaxedPerksUseLastLearnedSkillRequirement()
    {
        var detail = BuildPerkDetail((1, 10), (2, 20), (3, 30));

        GetRequiredSkillLevelSortOrder(detail, 3).Should().Be(30);
    }

    [Test]
    public void SkillLevelSort_MaxedPerksWalkBackToLastSkillRequirement()
    {
        var detail = BuildPerkDetail((1, 10), (2, 0), (3, 0));

        GetRequiredSkillLevelSortOrder(detail, 3).Should().Be(10);
    }

    [TestCase(0, 0)]
    [TestCase(1, 2)]
    [TestCase(2, 5)]
    [TestCase(3, 9)]
    [TestCase(5, 9)] // Legacy rank above the current maximum refunds every current rank.
    public void RefundAmount_SumsEveryOwnedRankPrice(int rank, int expectedRefund)
    {
        var detail = new PerkDetail();
        detail.PerkLevels[1] = new PerkLevel { Price = 2 };
        detail.PerkLevels[2] = new PerkLevel { Price = 3 };
        detail.PerkLevels[3] = new PerkLevel { Price = 4 };

        var refund = (int)typeof(PerksViewModel)
            .GetMethod("GetRefundAmount", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { detail, rank })!;

        refund.Should().Be(expectedRefund);
    }

    [Test]
    public void RefundValue_IsShownInDetailsAndConfirmation()
    {
        var viewModel = File.ReadAllText(Path.Combine(
            FindRepositoryRoot().FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ViewModel",
            "PerksViewModel.cs"));

        viewModel.Should().Contain("Refund Value: {GetRefundAmount(detail, rank)} SP");
        viewModel.Should().Contain("{reclaimer} will reclaim {modalRefundAmount} SP.");
        viewModel.Should().Contain("var refundAmount = GetRefundAmount(perkDetail, perkLevel);");
        viewModel.Should().Contain("RefundText = BuildRefundText(GetRefundAmount(detail, rank));");
        viewModel.Should().Contain("if (selectedPerk != modalPerk || confirmRefundAmount != modalRefundAmount)");
        viewModel.Should().Contain("}, () => ReloadAndSelectPerk(modalPerk));");

        var definition = File.ReadAllText(Path.Combine(
            FindRepositoryRoot().FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "PerksDefinition.cs"));
        definition.Should().Contain(".BindText(model => model.RefundText)");
    }

    [TestCase(0, "Refund")]
    [TestCase(9, "Refund (9 SP)")]
    public void RefundButtonText_ShowsTheAmount(int refundAmount, string expected)
    {
        var text = (string)typeof(PerksViewModel)
            .GetMethod("BuildRefundText", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { refundAmount })!;

        text.Should().Be(expected);
    }

    [TestCase(3, 2, 2)] // Legacy Force Leap rank.
    [TestCase(4, 3, 3)] // Legacy Force Push rank.
    [TestCase(0, 3, 0)]
    [TestCase(1, 3, 1)]
    [TestCase(3, 3, 3)]
    public void DisplayRank_UsesCurrentRankLimit(int savedRank, int maximumRank, int expectedRank)
    {
        var detail = BuildPerkDetail(Enumerable.Range(1, maximumRank)
            .Select(rank => (rank, rank * 10)).ToArray());

        var displayRank = (int)typeof(PerksViewModel)
            .GetMethod("GetDisplayPerkRank", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { detail, savedRank })!;

        displayRank.Should().Be(expectedRank);
        if (savedRank > maximumRank)
        {
            detail.PerkLevels.Should().ContainKey(displayRank,
                "legacy ranks must still resolve a current-rank description");
            detail.PerkLevels.Should().NotContainKey(displayRank + 1,
                "legacy ranks are fully upgraded under the current definition");
            GetRequiredSkillLevelSortOrder(detail, savedRank).Should().Be(maximumRank * 10);
        }
    }

    [TestCase(PerkType.HeavyHands)]
    [TestCase(PerkType.FractureStrike)]
    public void ControlSynergyDetails_ShowDefinitionsBeforePurchaseAndWhenMaxed(PerkType perk)
    {
        object definition = perk == PerkType.HeavyHands ? new StaffPerkDefinition() : new SpearPerkDefinition();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var definitionType = definition.GetType();
        definitionType.GetMethod(perk.ToString(), flags)!.Invoke(definition, null);
        // Read the authored definition without PerkBuilder.Build's native feat-icon lookup.
        var builder = definitionType.GetField("_builder", flags)!.GetValue(definition)!;
        var definitions = (Dictionary<PerkType, PerkDetail>)typeof(PerkBuilder)
            .GetField("_perks", flags)!.GetValue(builder)!;
        var detail = definitions[perk];
        var firstLevel = detail.PerkLevels[1];
        var maximumLevel = detail.PerkLevels[detail.PerkLevels.Keys.Max()];
        foreach (var (current, next) in new[] { ((PerkLevel)null, firstLevel), (maximumLevel, (PerkLevel)null) })
        {
            var text = BuildStatusEffectDetail(detail, current, next);
            text.Should().Contain("Foggy Mind").And.Contain("Force Disruption").And.Contain("Hamstring");
            text.Should().Contain("All control effects also count as harmful effects");
            text.Should().Contain("'you applied' require your own effect");
            text.Should().Contain("Player Guide: Control & Harmful Effects");
        }
    }

    [Test]
    public void HarmfulEffectDetails_ExplainBroaderCategoryWithoutAdvertisingControlSynergy()
    {
        var detail = new PerkDetail();
        var next = new PerkLevel { Description = "Removes one harmful effect." };
        var text = BuildStatusEffectDetail(detail, null, next);

        text.Should().Contain("control effects, damage over time, and other debuffs");
        text.Should().Contain("specific cleanse may only remove the effects it names");
        text.Should().Contain("Player Guide: Control & Harmful Effects");
        text.Should().NotContain("Control effects:");
        BuildStatusEffectDetail(detail, null, new PerkLevel { Description = "Deals weapon damage." })
            .Should().BeEmpty();
    }

    private static void SetPrivate(object target, string name, object value)
    {
        typeof(PerksViewModel)
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(target, value);
    }

    private static void SetSelectedPerkIndex(PerksViewModel model, int index)
    {
        typeof(PerksViewModel)
            .GetProperty("SelectedPerkIndex", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(model, index);
    }

    private static string ReadViewModelSource()
    {
        return File.ReadAllText(Path.Combine(
            FindRepositoryRoot().FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ViewModel",
            "PerksViewModel.cs"));
    }

    [Test]
    public void ClearingTheSelection_DisablesBuyAndRefund()
    {
        var model = new PerksViewModel
        {
            IsPerkSelected = true,
            IsBuyEnabled = true,
            IsRefundEnabled = true
        };

        SetSelectedPerkIndex(model, -1);

        model.IsPerkSelected.Should().BeFalse();
        model.IsBuyEnabled.Should().BeFalse();
        model.IsRefundEnabled.Should().BeFalse();
    }

    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(3)]
    public void RefundAndBuyClicks_WithNoValidSelection_DoNothing(int index)
    {
        // The list is empty, so every index is invalid. A click that got past the guard would reach
        // the player lookup, which needs the engine, and throw here.
        var model = new PerksViewModel();
        SetPrivate(model, "_filteredPerks", new List<PerkType>());
        SetPrivate(model, "_selectedPerkIndex", index);

        var refund = () => model.OnClickRefund()();
        var buy = () => model.OnClickBuyUpgrade()();

        refund.Should().NotThrow();
        buy.Should().NotThrow();
    }

    [Test]
    public void RefundConfirm_AfterTheListChanged_ReloadsInsteadOfReadingAStaleIndex()
    {
        var source = ReadViewModelSource();
        var confirm = source.Substring(source.IndexOf("public Action OnClickRefund()", StringComparison.Ordinal));
        var guard = confirm.IndexOf("if (SelectedPerkIndex < 0 || SelectedPerkIndex >= _filteredPerks.Count)", confirm.IndexOf("ShowModal(", StringComparison.Ordinal), StringComparison.Ordinal);
        var staleRead = confirm.IndexOf("var selectedPerk = _filteredPerks[SelectedPerkIndex];", StringComparison.Ordinal);

        guard.Should().BeGreaterThan(0);
        staleRead.Should().BeGreaterThan(guard, "the confirm checks the index before it reads the list");
        confirm.Substring(guard, staleRead - guard).Should().Contain("ReloadAndSelectPerk(modalPerk);");
    }

    [Test]
    public void LoadDetails_ReadsAClearedActiveBeastAsZero()
    {
        var source = ReadViewModelSource();

        source.Should().Contain("var beastSP = dbBeast?.UnallocatedSP ?? 0;");
        source.Should().Contain("$\"Total SP: {dbBeast?.Level ?? 0} / {BeastMastery.MaxLevel}\"");
        source.Should().NotContain("Available SP: {dbBeast.UnallocatedSP}");
        source.Should().NotContain("Total SP: {dbBeast.Level}");
    }

    [TestCase(true, PerkCategoryType.BeastDamage, PerkCategoryType.Smithery)]
    [TestCase(false, PerkCategoryType.Smithery, PerkCategoryType.BeastDamage)]
    public void CategoryPickedOnTheClient_IsSentBackAsTheOneTheListShows(
        bool isInBeastPerksMode, PerkCategoryType listedCategory, PerkCategoryType otherCategory)
    {
        var model = new PerksViewModel
        {
            IsInMyPerksMode = !isInBeastPerksMode,
            IsInBeastPerksMode = isInBeastPerksMode,
            Categories = new GuiBindingList<GuiComboEntry>
            {
                new("<All Categories>", 0),
                new("Listed", (int)listedCategory),
            },
        };
        model.SelectedPerkCategoryId = 0;
        var sentToClient = new List<int>();
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(PerksViewModel.SelectedPerkCategoryId))
                sentToClient.Add(model.SelectedPerkCategoryId);
        };

        ApplyClientCategory(model, (int)listedCategory);
        model.SelectedPerkCategoryId.Should().Be((int)listedCategory);
        sentToClient.Should().Equal(new[] { (int)listedCategory },
            "a list switch can reset the combo box while this pick is on its way");
        sentToClient.Clear();

        ApplyClientCategory(model, (int)otherCategory);
        model.SelectedPerkCategoryId.Should().Be(0);
        sentToClient.Should().Equal(new[] { 0 }, "the combo box must stop showing the category that was refused");
    }

    // Stores the value the way GuiViewModelBase.UpdatePropertyFromClient does, without the engine bind lookup.
    private static void ApplyClientCategory(PerksViewModel model, int categoryId)
    {
        const string propertyName = nameof(PerksViewModel.SelectedPerkCategoryId);
        var values = (System.Collections.IDictionary)typeof(GuiViewModelBase<PerksViewModel, GuiPayloadBase>)
            .GetField("_propertyValues", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(model)!;
        var detail = values[propertyName]!;
        detail.GetType().GetProperty("Value")!.SetValue(detail, categoryId);
        var skipNotify = detail.GetType().GetProperty("SkipNotify")!;
        skipNotify.SetValue(detail, true);
        model.SelectedPerkCategoryId = categoryId;
        skipNotify.SetValue(detail, false);
    }

    private static string BuildStatusEffectDetail(PerkDetail detail, PerkLevel current, PerkLevel next)
    {
        return (string)typeof(PerksViewModel)
            .GetMethod("BuildStatusEffectPerkDetailText", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { detail, current, next })!;
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            {
                return directory;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the SWLOR_NWN repository root.");
    }

    private static PerkDetail BuildPerkDetail(params (int Level, int SkillRank)[] levels)
    {
        var detail = new PerkDetail();

        foreach (var (level, skillRank) in levels)
        {
            var perkLevel = new PerkLevel();
            if (skillRank > 0)
            {
                perkLevel.Requirements.Add(new PerkRequirementSkill(SkillType.Leadership, skillRank));
            }

            detail.PerkLevels[level] = perkLevel;
        }

        return detail;
    }

    private static int GetRequiredSkillLevelSortOrder(PerkDetail detail, int rank)
    {
        return (int)typeof(PerksViewModel)
            .GetMethod(
                "GetRequiredSkillLevelSortOrder",
                BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { detail, rank })!;
    }
}
