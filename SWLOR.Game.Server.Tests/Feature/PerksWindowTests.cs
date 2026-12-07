using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core.NWNX.Enum;
using SWLOR.Game.Server.Feature.GuiDefinition.PerksWindow;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;
using SWLOR.Game.Server.Feature.PerkDefinition;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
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
            "PerksDefinition.cs")).Replace("\r\n", "\n");
        var viewModelSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ViewModel",
            "PerksViewModel.cs")).Replace("\r\n", "\n");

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
            "PerksViewModel.cs")).Replace("\r\n", "\n");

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
            "PerksWindow",
            "PerkDetailText.cs")).Replace("\r\n", "\n");
        var perkSource = CharacterCompanionsSource.Perk.Read().Replace("\r\n", "\n");
        var recastSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Domain",
            "Combat",
            "RecastService.cs")).Replace("\r\n", "\n");

        viewModelSource.Should().Contain("selectedDetails += $\"[{categoryDetail.Name}]\\n\";");
        viewModelSource.Should().Contain("var recastGroupText = BuildRecastGroupText(detail);");
        viewModelSource.Should().Contain("selectedDetails += recastGroupText + \"\\n\";");
        viewModelSource.Should().Contain("PerkGrantedFeat.GetActiveAbilityRecastGroup(detail.Type)");
        viewModelSource.Should().Contain("Recast.IsRecastGroupVisible(recastGroup)");
        viewModelSource.Should().Contain("Recast.GetRecastGroupDisplayName(recastGroup)");
        viewModelSource.Should().Contain("recastGroup == RecastGroup.Invalid");
        viewModelSource.Should().NotContain("Recast Groups");
        var recastMethodStart = viewModelSource.IndexOf("private string BuildRecastGroupText(", StringComparison.Ordinal);
        var recastMethodEnd = viewModelSource.IndexOf("\n        }\n", recastMethodStart, StringComparison.Ordinal);
        viewModelSource[recastMethodStart..recastMethodEnd].Should().NotContain("string.Join",
            "the recast display must use one active ability group rather than joining every granted feat");
        perkSource.Should().Contain("private readonly Dictionary<PerkType, RecastGroup> _activeAbilityRecastGroupByPerk");
        perkSource.Should().Contain("public RecastGroup GetActiveAbilityRecastGroup(PerkType perkType)");
        recastSource.Should().Contain("private readonly Dictionary<RecastGroup, string> _recastNames");
        recastSource.Should().Contain("private readonly HashSet<RecastGroup> _visibleRecastGroups");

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
            "PerksDefinition.cs")).Replace("\r\n", "\n");
        var viewModelSource = ReadPerksSources(root, "ViewModel/PerksViewModel.cs", "PerksWindow/PerkListBuilder.cs", "PerksWindow/PerkDetailText.cs");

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
        viewModelSource.Should().Contain("PerkForceAffinity.GetForceAffinityMagnitudeMultiplier(host.Player, detail.Type)");
        viewModelSource.Should().Contain("PerkForceAffinity.GetForceAffinityHitChanceAdjustment(host.Player, detail.Type)");
        viewModelSource.Should().Contain("additional ranks do not add more affinity");
    }

    [Test]
    public void NativeStealthMode_IsAddedAndRemovedAsAModeToggle()
    {
        var root = FindRepositoryRoot();
        var viewModelSource = ReadPerksSources(root, "PerksWindow/PerkHotBarService.cs", "PerksWindow/PerkPurchaseService.cs");

        viewModelSource.Should().NotContain("PerkType.Stealth");
        viewModelSource.Should().Contain("Perk.GetPerkDetails(perkType).HotBarActionModes");
        viewModelSource.Should().Contain("AddModeToggleToHotBar(host, actionMode);");
        viewModelSource.Should().Contain("PlayerQuickBarSlot.ToggleMode((int)mode)");
        viewModelSource.Should().Contain("foreach (var actionMode in perkDetail.HotBarActionModes)");
        viewModelSource.Should().Contain("PerkHotBarService.RemoveModeToggleFromHotBar(host, actionMode);");

        var matcher = typeof(PerkHotBarService).GetMethod(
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

        var refund = (int)typeof(PerkListBuilder)
            .GetMethod("GetRefundAmount", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { detail, rank })!;

        refund.Should().Be(expectedRefund);
    }

    [Test]
    public void RefundValue_IsShownInDetailsAndConfirmation()
    {
        var sources = ReadPerksSources(
            FindRepositoryRoot(),
            "ViewModel/PerksViewModel.cs",
            "PerksWindow/PerkDetailText.cs",
            "PerksWindow/PerkPurchaseService.cs");

        sources.Should().Contain("Refund Value: {PerkListBuilder.GetRefundAmount(detail, rank)} SP");
        sources.Should().Contain("{reclaimer} will reclaim {refundAmount} SP.");
        sources.Should().Contain("var refundAmount = PerkListBuilder.GetRefundAmount(perkDetail, perkLevel);");
        sources.Should().Contain("RefundText = PerkListBuilder.BuildRefundText(PerkListBuilder.GetRefundAmount(detail, rank));");
        sources.Should().Contain("if (selectedPerk != promptedPerk || GetRefundAmount(host, dbPlayer, selectedPerk) != promptedRefundAmount)");
        sources.Should().Contain("() => PerkPurchaseService.ReloadAndSelectPerk(this, modalPerk));");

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
        var text = (string)typeof(PerkListBuilder)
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

        var displayRank = (int)typeof(PerkListBuilder)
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

    // The view model only stores its services in its constructor, so the clicks that stop at a guard never reach them.
    private static PerksViewModel NewModel() => TestContent.WithoutServices.Create<PerksViewModel>();

    private static string ReadGuiSource(params string[] relativePath)
    {
        return File.ReadAllText(Path.Combine(new[]
        {
            FindRepositoryRoot().FullName, "SWLOR.Game.Server", "Feature", "GuiDefinition"
        }.Concat(relativePath).ToArray()));
    }

    [Test]
    public void ClearingTheSelection_DisablesBuyAndRefund()
    {
        var model = NewModel();
        model.IsPerkSelected = true;
        model.IsBuyEnabled = true;
        model.IsRefundEnabled = true;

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
        var model = NewModel();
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
        // The confirm callback of the refund prompt is PerkPurchaseService.Refund, which the view model passes to ShowModal.
        var source = ReadGuiSource("PerksWindow", "PerkPurchaseService.cs").Replace("\r\n", "\n");
        var confirm = source.Substring(source.IndexOf("public void Refund(IPerksHost host,", StringComparison.Ordinal));
        var guard = confirm.IndexOf("if (host.SelectedPerkIndex < 0 || host.SelectedPerkIndex >= host.FilteredPerks.Count)", StringComparison.Ordinal);
        var staleRead = confirm.IndexOf("var selectedPerk = host.FilteredPerks[host.SelectedPerkIndex];", StringComparison.Ordinal);

        guard.Should().BeGreaterThanOrEqualTo(0);
        staleRead.Should().BeGreaterThan(guard, "the confirm checks the index before it reads the list");
        confirm.Substring(guard, staleRead - guard).Should().Contain("ReloadAndSelectPerk(host, promptedPerk);");
    }

    [Test]
    public void LoadDetails_ReadsAClearedActiveBeastAsZero()
    {
        var source = ReadGuiSource("PerksWindow", "PerkListBuilder.cs");

        source.Should().Contain("var beastSP = dbBeast?.UnallocatedSP ?? 0;");
        source.Should().Contain("$\"Total SP: {dbBeast?.Level ?? 0} / {BeastMasteryService.MaxLevel}\"");
        source.Should().NotContain("Available SP: {dbBeast.UnallocatedSP}");
        source.Should().NotContain("Total SP: {dbBeast.Level}");
    }

    private static string BuildStatusEffectDetail(PerkDetail detail, PerkLevel current, PerkLevel next)
    {
        return (string)typeof(PerkDetailText)
            .GetMethod("BuildStatusEffectPerkDetailText", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { detail, current, next })!;
    }

    private static string ReadPerksSources(DirectoryInfo root, params string[] files)
    {
        return string.Join("\n", files.Select(file => File.ReadAllText(Path.Combine(
            root.FullName, "SWLOR.Game.Server", "Feature", "GuiDefinition", file.Replace('/', Path.DirectorySeparatorChar))).Replace("\r\n", "\n")));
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
        return (int)typeof(PerkListBuilder)
            .GetMethod(
                "GetRequiredSkillLevelSortOrder",
                BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { detail, rank })!;
    }
}
