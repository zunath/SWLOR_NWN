using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Circuit;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Forge;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Gathering;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Pins how a crafter's selected style outlives its status effect: the field on the player record, the rules for what is restored,
/// and that every path that has to record, restore or clear it does. The engine half is <c>CraftingStyleSelectionEngineTests</c>.
/// </summary>
public class CraftingStyleSelectionTests
{
    private static readonly IReadOnlyList<CraftingStyleDefinition> Definitions = CraftingStyleSelection.Definitions;

    private static Player Record(params PerkType[] ownedPerks)
    {
        var record = new Player("style-test");
        foreach (var perk in ownedPerks)
            record.Perks[perk] = 1;
        return record;
    }

    [Test]
    public void TheCircuitStylesAreRegisteredWithTheirSkillPerkAndStatusEffect()
    {
        Definitions.Where(definition => definition.Skill == SkillType.Engineering).Should().Equal(
            new CraftingStyleDefinition(SkillType.Engineering, PerkType.OverclockStyle, StatusEffectKey.Overclock),
            new CraftingStyleDefinition(SkillType.Engineering, PerkType.SafeModeStyle, StatusEffectKey.SafeMode));
    }

    [Test]
    public void TheSmitheryStylesAreRegisteredWithTheirSkillPerkAndStatusEffect()
    {
        Definitions.Where(definition => definition.Skill == SkillType.Smithery).Should().Equal(
            new CraftingStyleDefinition(SkillType.Smithery, PerkType.HotForgingStyle, StatusEffectKey.HotForging),
            new CraftingStyleDefinition(SkillType.Smithery, PerkType.ColdWorkingStyle, StatusEffectKey.ColdWorking));
        ForgeStylesService.Definitions.Should().HaveCount(2);
    }

    [Test]
    public void ASmitheryCrafterMayOwnBothStylesButOnlyTheSelectedOneComesBack()
    {
        var player = Record(PerkType.HotForgingStyle, PerkType.ColdWorkingStyle, PerkType.OverclockStyle);
        CraftingStyleSelection.Set(player, SkillType.Smithery, PerkType.ColdWorkingStyle);
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.OverclockStyle);

        CraftingStyleSelection.Reconcile(player, Definitions, out var active).Should().BeFalse();

        active.Should().HaveCount(2, "one style of each skill");
        active.Should().Contain(definition => definition.StatusEffect == StatusEffectKey.ColdWorking);
        active.Should().Contain(definition => definition.StatusEffect == StatusEffectKey.Overclock);
        active.Should().NotContain(definition => definition.StatusEffect == StatusEffectKey.HotForging);
    }

    [Test]
    public void ASmitheryStyleWhosePerkWasRefundedIsNotRestored_AndTheEntryIsDropped()
    {
        var player = Record(PerkType.HotForgingStyle);
        CraftingStyleSelection.Set(player, SkillType.Smithery, PerkType.ColdWorkingStyle);

        CraftingStyleSelection.Reconcile(player, Definitions, out var active).Should().BeTrue();

        active.Should().BeEmpty("the crafter no longer owns Cold Working");
        CraftingStyleSelection.Selected(player, SkillType.Smithery).Should().Be(PerkType.Invalid);
    }

    [Test]
    public void ARecordFromBeforeStylesWereRememberedLoadsWithNoSelection()
    {
        var legacy = $"{{\"Id\":\"old\",\"Version\":23,\"Name\":\"Old Timer\",\"Perks\":{{\"{(int)PerkType.OverclockStyle}\":1}}}}";
        var player = JsonConvert.DeserializeObject<Player>(legacy)!;

        player.SelectedCraftingStyles.Should().NotBeNull().And.BeEmpty();
        CraftingStyleSelection.Selected(player, SkillType.Engineering).Should().Be(PerkType.Invalid);
        CraftingStyleSelection.Reconcile(player, Definitions, out var active).Should().BeFalse("there is nothing to drop");
        active.Should().BeEmpty();
    }

    [Test]
    public void ARecordThatSavedNullForTheSelectionIsTreatedAsEmpty()
    {
        var player = JsonConvert.DeserializeObject<Player>("{\"Id\":\"x\",\"SelectedCraftingStyles\":null}")!;

        CraftingStyleSelection.Selected(player, SkillType.Engineering).Should().Be(PerkType.Invalid);
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.SafeModeStyle).Should().BeTrue();
        player.SelectedCraftingStyles.Should().ContainKey(SkillType.Engineering);
    }

    [Test]
    public void TheSelectionRoundTripsThroughTheSavedRecord()
    {
        var player = Record(PerkType.OverclockStyle);
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.OverclockStyle);

        var restored = JsonConvert.DeserializeObject<Player>(JsonConvert.SerializeObject(player))!;

        CraftingStyleSelection.Selected(restored, SkillType.Engineering).Should().Be(PerkType.OverclockStyle);
    }

    [Test]
    public void SelectingAStyleReplacesTheSkillsPreviousOne_AndLeavesOtherSkillsAlone()
    {
        var player = Record();
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.OverclockStyle).Should().BeTrue();
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.OverclockStyle).Should().BeFalse("nothing changed");
        CraftingStyleSelection.Set(player, SkillType.Smithery, PerkType.SafeModeStyle).Should().BeTrue();

        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.SafeModeStyle).Should().BeTrue();

        CraftingStyleSelection.Selected(player, SkillType.Engineering).Should().Be(PerkType.SafeModeStyle, "one style per skill");
        CraftingStyleSelection.Selected(player, SkillType.Smithery).Should().Be(PerkType.SafeModeStyle);
        player.SelectedCraftingStyles.Should().HaveCount(2);
    }

    [Test]
    public void SelectingNoStyleClearsTheSkillsEntry()
    {
        var player = Record();
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.OverclockStyle);

        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.Invalid).Should().BeTrue();
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.Invalid).Should().BeFalse("it was already clear");

        CraftingStyleSelection.Selected(player, SkillType.Engineering).Should().Be(PerkType.Invalid);
        player.SelectedCraftingStyles.Should().BeEmpty();
    }

    [Test]
    public void AnOwnedSelectedStyleIsRestored()
    {
        var player = Record(PerkType.OverclockStyle, PerkType.SafeModeStyle);
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.SafeModeStyle);

        CraftingStyleSelection.Reconcile(player, Definitions, out var active).Should().BeFalse();

        active.Should().ContainSingle("only the selected style comes back, never both")
            .Which.StatusEffect.Should().Be(StatusEffectKey.SafeMode);
        CraftingStyleSelection.Selected(player, SkillType.Engineering).Should().Be(PerkType.SafeModeStyle);
    }

    [Test]
    public void AStyleWhosePerkWasRefundedIsNotRestored_AndTheEntryIsDropped()
    {
        var player = Record(PerkType.SafeModeStyle);
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.OverclockStyle);

        CraftingStyleSelection.Reconcile(player, Definitions, out var active).Should().BeTrue();

        active.Should().BeEmpty("the crafter no longer owns Overclock");
        player.SelectedCraftingStyles.Should().BeEmpty();
    }

    [Test]
    public void APerkAtLevelZeroDoesNotCountAsOwned()
    {
        var player = Record();
        player.Perks[PerkType.OverclockStyle] = 0;
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.OverclockStyle);

        CraftingStyleSelection.Reconcile(player, Definitions, out var active).Should().BeTrue();

        active.Should().BeEmpty();
    }

    [Test]
    public void AnEntryThatNamesNoStyleOfItsSkillIsDropped()
    {
        var player = Record(PerkType.OverclockStyle);
        CraftingStyleSelection.Set(player, SkillType.Smithery, PerkType.OverclockStyle);
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.Tame);
        player.Perks[PerkType.Tame] = 1;

        CraftingStyleSelection.Reconcile(player, Definitions, out var active).Should().BeTrue();

        active.Should().BeEmpty("neither entry is a registered style of its skill");
        player.SelectedCraftingStyles.Should().BeEmpty();
    }

    [Test]
    public void AFullRebuildClearsEverySelection()
    {
        var player = Record(PerkType.OverclockStyle);
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.OverclockStyle);
        CraftingStyleSelection.Set(player, SkillType.Smithery, PerkType.SafeModeStyle);

        CraftingStyleSelection.ClearAll(player).Should().BeTrue();
        CraftingStyleSelection.ClearAll(player).Should().BeFalse("nothing was left");

        player.SelectedCraftingStyles.Should().BeEmpty();
    }

    // The effect is lost on death and on logout, so these are the paths that have to bring it back or keep the record right.

    [Test]
    public void LoginRestoresTheSelectedStyles()
    {
        var handler = Method(Source("Domain", "Crafting", "CraftDeviceService.cs"), "RestoreCraftingStylesOnEnter");

        handler.AttributeLists.ToString().Should().Contain("NWNEventHandler(ScriptName.OnModuleEnter)");
        Squash(handler).Should().Contain("_craftStyleEffects.Restore(GetEnteringObject())");
    }

    [Test]
    public void EveryReviveRestoresTheSelectedStyles_ThroughTheOneHookEveryReviveCalls()
    {
        Squash(Method(Parse(StaticHelperSource.Read("PlayerTemporaryEffects.cs")), "RestoreGhostAfterRevive"))
            .Should().Contain("RestoreGhostNow(creature)");
        Squash(Method(Parse(StaticHelperSource.Read("PlayerTemporaryEffects.cs")), "RestoreGhostNow"))
            .Should().Contain("Restore(creature)");

        var gameServer = Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server");
        var revives = Directory.EnumerateFiles(gameServer, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(path => (Path: path, Text: File.ReadAllText(path)))
            .Where(file => file.Text.Contains("EffectResurrection()"))
            .ToList();

        revives.Should().NotBeEmpty();
        foreach (var file in revives)
        {
            Regex.Matches(file.Text, Regex.Escape("EffectResurrection()")).Count.Should().Be(
                // A converted service wraps the call in a one-line protected virtual method; that line is not a revive.
                Regex.Matches(string.Join('\n', file.Text.Split('\n').Where(line => !line.Contains("protected virtual"))),
                    Regex.Escape("RestoreGhostAfterRevive(")).Count,
                $"every revive in {Path.GetFileName(file.Path)} must call RestoreGhostAfterRevive, which restores the crafting styles");
        }
    }

    [Test]
    public void ChangingTheStyleInTheWindowRecordsIt_AndARefundedStyleIsForgotten()
    {
        var styles = Parse(StaticHelperSource.Read("CircuitStyles.cs"));

        Squash(Method(styles, "Select")).Should().Contain("Record(player,Skill,PerkOf(style))");
        Squash(Method(styles, "RemoveUnowned")).Should().Contain("ClearIfSelected(player,Skill,PerkOf(style))");
    }

    [Test]
    public void ChangingTheSmitheryStyleInTheWindowRecordsIt_AndARefundedStyleIsForgotten()
    {
        var styles = Parse(StaticHelperSource.Read("ForgeStyles.cs"));

        Squash(Method(styles, "Select")).Should().Contain("Record(player,Skill,PerkOf(style))");
        Squash(Method(styles, "RemoveUnowned")).Should().Contain("ClearIfSelected(player,Skill,PerkOf(style))");
    }

    [Test]
    public void EachStylePerkClearsItsSelectionWhenRefunded()
    {
        var engineering = Source("Feature", "PerkDefinition", "EngineeringPerkDefinition.cs");

        foreach (var perk in new[] { "OverclockStyle", "SafeModeStyle" })
        {
            SquashNormalised(Method(engineering, perk)).Should().Contain(".TriggerRefund(player=>RemoveUnowned(player))", perk);
        }

        var smithery = Source("Feature", "PerkDefinition", "SmitheryPerkDefinition.cs");
        foreach (var perk in new[] { "HotForging", "ColdWorking" })
        {
            SquashNormalised(Method(smithery, perk)).Should().Contain(".TriggerRefund(player=>RemoveUnowned(player))", perk);
        }
    }

    [Test]
    public void TheFullRebuildClearsTheSelectionsWithTheRefundedPerks_BeforeSavingTheRecord()
    {
        var rebuild = Source("Feature", "GuiDefinition", "ViewModel", "CharacterFullRebuildViewModel.cs");
        var refund = rebuild.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(function => function.Identifier.ValueText == "RefundAllPerks");

        var calls = refund.DescendantNodes().OfType<InvocationExpressionSyntax>().ToList();
        var clear = calls.Single(call => call.Expression.ToString() == "CraftingStyleSelection.ClearAll");
        var save = calls.Last(call => call.Expression.ToString() == "DB.Set");

        clear.ArgumentList.Arguments.Single().ToString().Should().Be("dbPlayer");
        clear.Span.End.Should().BeLessThan(save.Span.Start, "the record that is saved must be the one the selections were cleared on");
    }

    [Test]
    public void TheCraftWindowRestoresTheRecordedStyleWhenItOpens()
    {
        var initialize = Method(Source("Feature", "GuiDefinition", "ViewModel", "CircuitCraftViewModel.cs"), "Initialize");

        Squash(initialize).Should().Contain("CraftStyleEffects.Restore(Player)");
    }

    [Test]
    public void ThePlasmaForgeWindowRestoresTheRecordedStyleWhenItOpens_AndBeforeTheCraftStarts()
    {
        var window = Source("Feature", "GuiDefinition", "ViewModel", "ForgeViewModel.cs");

        Squash(Method(window, "Initialize")).Should().Contain("CraftStyleEffects.Restore(Player)");
        SquashNormalised(Method(window, "Initialize")).Should().Contain("RemoveUnowned(Player)");
        SquashNormalised(Method(window, "RefreshStyles")).Should().Contain("Owned(Player)");
    }

    // The Gathering styles share the Gathering skill, so one is selected at a time, and the two windows that offer them go through
    // the same record as the Circuit window.

    [Test]
    public void TheGatheringStylesAreRegisteredWithTheirSkillPerkAndStatusEffect()
    {
        Definitions.Where(definition => definition.Skill == SkillType.Gathering).Should().Equal(
            new CraftingStyleDefinition(SkillType.Gathering, PerkType.StripMiningStyle, StatusEffectKey.StripMining),
            new CraftingStyleDefinition(SkillType.Gathering, PerkType.CarefulHandsStyle, StatusEffectKey.CarefulHands));
        Definitions.Should().Contain(GatheringStylesService.Definitions, "the Gathering helper's list is the registered one");
    }

    [Test]
    public void EveryRegisteredStyleHasItsOwnPerkAndItsOwnStatusEffect()
    {
        Definitions.Select(definition => definition.Perk).Should().OnlyHaveUniqueItems();
        Definitions.Select(definition => definition.StatusEffect).Should().OnlyHaveUniqueItems();
    }

    [TestCase(PerkType.StripMiningStyle, StatusEffectKey.StripMining)]
    [TestCase(PerkType.CarefulHandsStyle, StatusEffectKey.CarefulHands)]
    public void AnOwnedSelectedGatheringStyleIsRestoredAfterARelogOrADeath(PerkType selected, StatusEffectKey effect)
    {
        var player = Record(PerkType.StripMiningStyle, PerkType.CarefulHandsStyle);
        CraftingStyleSelection.Set(player, SkillType.Gathering, selected);

        // The record is all that outlives the effect: a logout drops the effect and a death strips it.
        var reloaded = JsonConvert.DeserializeObject<Player>(JsonConvert.SerializeObject(player))!;

        CraftingStyleSelection.Reconcile(reloaded, Definitions, out var active).Should().BeFalse();
        active.Should().ContainSingle("only the selected style comes back, never both").Which.StatusEffect.Should().Be(effect);
        CraftingStyleSelection.Selected(reloaded, SkillType.Gathering).Should().Be(selected);
    }

    [Test]
    public void SelectingAGatheringStyleReplacesTheOtherOne_AndLeavesTheCircuitSelectionAlone()
    {
        var player = Record();
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.OverclockStyle);
        CraftingStyleSelection.Set(player, SkillType.Gathering, PerkType.StripMiningStyle).Should().BeTrue();

        CraftingStyleSelection.Set(player, SkillType.Gathering, PerkType.CarefulHandsStyle).Should().BeTrue();

        CraftingStyleSelection.Selected(player, SkillType.Gathering).Should().Be(PerkType.CarefulHandsStyle, "one style per skill");
        CraftingStyleSelection.Selected(player, SkillType.Engineering).Should().Be(PerkType.OverclockStyle);
        player.SelectedCraftingStyles.Should().HaveCount(2);
    }

    [Test]
    public void ChoosingNoGatheringStyleClearsTheGatheringEntryOnly()
    {
        var player = Record();
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.SafeModeStyle);
        CraftingStyleSelection.Set(player, SkillType.Gathering, PerkType.StripMiningStyle);

        CraftingStyleSelection.Set(player, SkillType.Gathering, PerkType.Invalid).Should().BeTrue();

        CraftingStyleSelection.Selected(player, SkillType.Gathering).Should().Be(PerkType.Invalid);
        CraftingStyleSelection.Selected(player, SkillType.Engineering).Should().Be(PerkType.SafeModeStyle);
    }

    [Test]
    public void AGatheringStyleWhosePerkWasRefundedIsNotRestored_AndTheEntryIsDropped()
    {
        var player = Record(PerkType.CarefulHandsStyle);
        CraftingStyleSelection.Set(player, SkillType.Gathering, PerkType.StripMiningStyle);

        CraftingStyleSelection.Reconcile(player, Definitions, out var active).Should().BeTrue();

        active.Should().BeEmpty("the gatherer no longer owns Strip Mining, and Careful Hands was never selected");
        CraftingStyleSelection.Selected(player, SkillType.Gathering).Should().Be(PerkType.Invalid);
    }

    [Test]
    public void AGatheringSelectionWhosePerkIsRefundedKeepsAnotherSkillsStyle()
    {
        var player = Record(PerkType.OverclockStyle);
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.OverclockStyle);
        CraftingStyleSelection.Set(player, SkillType.Gathering, PerkType.CarefulHandsStyle);

        CraftingStyleSelection.Reconcile(player, Definitions, out var active).Should().BeTrue();

        active.Should().ContainSingle().Which.Perk.Should().Be(PerkType.OverclockStyle);
        CraftingStyleSelection.Selected(player, SkillType.Gathering).Should().Be(PerkType.Invalid);
    }

    [Test]
    public void AFullRebuildClearsTheGatheringSelectionWithTheRest()
    {
        var player = Record(PerkType.StripMiningStyle);
        CraftingStyleSelection.Set(player, SkillType.Gathering, PerkType.StripMiningStyle);
        CraftingStyleSelection.Set(player, SkillType.Engineering, PerkType.OverclockStyle);

        CraftingStyleSelection.ClearAll(player).Should().BeTrue();

        CraftingStyleSelection.Selected(player, SkillType.Gathering).Should().Be(PerkType.Invalid);
        player.SelectedCraftingStyles.Should().BeEmpty();
    }

    [Test]
    public void ChangingAGatheringStyleInTheWindowRecordsIt_AndARefundedStyleIsForgotten()
    {
        var styles = Parse(StaticHelperSource.Read("GatheringStyles.cs"));

        Squash(Method(styles, "Select")).Should().Contain("Record(player,Skill,PerkOf(style))");
        Squash(Method(styles, "RemoveUnowned")).Should().Contain("ClearIfSelected(player,Skill,PerkOf(style))");
    }

    [Test]
    public void EachGatheringStylePerkClearsItsSelectionWhenRefunded()
    {
        var gathering = Source("Feature", "PerkDefinition", "GatheringPerkDefinition.cs");

        foreach (var perk in new[] { "StripMiningStyle", "CarefulHandsStyle" })
        {
            SquashNormalised(Method(gathering, perk)).Should().Contain(".TriggerRefund(player=>RemoveUnowned(player))", perk);
        }
    }

    [TestCase("ProspectingViewModel.cs")]
    [TestCase("SearchViewModel.cs")]
    public void TheGatheringWindowsRestoreTheRecordedStyleWhenTheyOpen_AndChooseOneThroughTheSameRecord(string window)
    {
        var viewModel = Source("Feature", "GuiDefinition", "ViewModel", window);

        var initialize = SquashNormalised(Method(viewModel, "Initialize"));
        initialize.Should().Contain("Restore(Player)");
        initialize.IndexOf("Restore(Player)", StringComparison.Ordinal)
            .Should().BeLessThan(initialize.IndexOf("RemoveUnowned(Player)", StringComparison.Ordinal),
                "a style comes back before an unowned one is removed, as in the Circuit window");
        SquashNormalised(Method(viewModel, "OnClickStyle")).Should().Contain("Select(Player,_styleRows[row])");
    }

    private static string Squash(SyntaxNode node) => Regex.Replace(node.ToString(), @"\s+", string.Empty);

    // The method as the file holds it with the receivers the moves change dropped, then squashed.
    private static string SquashNormalised(SyntaxNode node) =>
        Regex.Replace(StaticHelperSource.Normalise(node.ToString()), @"\s+", string.Empty);

    private static SyntaxNode Parse(string text) => CSharpSyntaxTree.ParseText(text).GetRoot();

    private static SyntaxNode Source(params string[] path)
    {
        var file = Path.Combine(new[] { FindRepositoryRoot().FullName, "SWLOR.Game.Server" }.Concat(path).ToArray());
        return CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
    }

    private static MethodDeclarationSyntax Method(SyntaxNode root, string name) =>
        root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == name);

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);

        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
        {
            directory = directory.Parent;
        }

        directory.Should().NotBeNull("repository root should be discoverable from the test directory");
        return directory!;
    }
}
