using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A creature a DM possesses passes GetIsPC and fails GetIsDM, but has no player record. Each method here reads the
/// record behind a GetIsPC guard and can be reached by a possessed creature (conversations, items, triggers, area
/// transitions, quests, abilities, ship combat, DM commands aimed at it), so the guard nearest each read must also
/// rule out DM possession. Without it the read returned null and the method threw.
/// </summary>
public class DMPossessedPlayerRecordGuardTests
{
    private static readonly (string File, string Method)[] GuardedReads =
    {
        ("Feature/ChatCommandDefinition/DMChatCommand.cs", "GiveRPXP"),
        ("Feature/ChatCommandDefinition/DMChatCommand.cs", "ResetPerkCooldown"),
        ("Feature/ChatCommandDefinition/DMChatCommand.cs", "ResetAbilityRecastTimers"),
        ("Feature/ChatCommandDefinition/DMChatCommand.cs", "AdjustFactionStanding"),
        ("Feature/ChatCommandDefinition/DMChatCommand.cs", "GetFactionStanding"),
        ("Feature/ChatCommandDefinition/DMChatCommand.cs", "SetXPBonus"),
        ("Feature/ChatCommandDefinition/DMChatCommand.cs", "GetXPBonus"),
        ("Feature/DialogDefinition/MedicalRegistrationDialog.cs", "MainPageInit"),
        ("Feature/DialogDefinition/TaxiTerminalDialog.cs", "MainPageInit"),
        ("Feature/DMActions.cs", "GrantRPXPViaDMCommand"),
        ("Feature/GuiDefinition/ViewModel/CharacterFullRebuildViewModel.cs", "ExitRebuildArea"),
        ("Feature/GuiDefinition/ViewModel/CharacterFullRebuildViewModel.cs", "ExitSpendingArea"),
        ("Feature/GuiDefinition/ViewModel/CharacterSheetViewModel.cs", "RefreshEquipmentStats"),
        ("Feature/GuiDefinition/ViewModel/CharacterSheetViewModel.cs", "RefreshAttributes"),
        ("Feature/GuiDefinition/ViewModel/CharacterSheetViewModel.cs", "Refresh"),
        ("Feature/ItemDefinition/DroidControlItemDefinition.cs", "GetAverageSkillLevel"),
        ("Feature/ItemDefinition/RecipeItemDefinition.cs", "Recipe"),
        ("Feature/ItemDefinition/SaberUpgradeItemDefinition.cs", "CreateKit"),
        ("Feature/AchievementProgression.cs", "LogIn"),
        ("Feature/AchievementProgression.cs", "KillEnemy"),
        ("Feature/AchievementProgression.cs", "BuyPerk"),
        ("Feature/AchievementProgression.cs", "GainSkillPoint"),
        ("Feature/AchievementProgression.cs", "CompleteQuests"),
        ("Feature/AchievementProgression.cs", "CompleteCraftSuccessfully"),
        ("Service/Bank.cs", "GetCityBankAccessFailure"),
        ("Service/Combat.cs", "GetAbilityDamageBonus"),
        ("Service/Faction.cs", "AdjustPlayerFactionStanding"),
        ("Service/Faction.cs", "AdjustPlayerFactionPoints"),
        ("Service/Mimicry.cs", "TryLearnTechniques"),
        ("Service/Mimicry.cs", "GrantAllTechniques"),
        ("Service/Mimicry.cs", "UnequipTechnique"),
        ("Service/Mimicry.cs", "UnequipAllTechniques"),
        ("Service/Mimicry.cs", "ApplyLoadout"),
        ("Service/Perk.cs", "UnlockPerkForPlayer"),
        ("Service/Quest.cs", "ProgressKillTargetObjectives"),
        ("Service/Quest.cs", "TriggerAndPlaceableProgression"),
        ("Service/QuestService/QuestDetail.cs", "Accept"),
        ("Service/QuestService/QuestDetail.cs", "Advance"),
        ("Service/QuestService/QuestDetail.cs", "ForceComplete"),
        ("Service/QuestService/QuestDetail.cs", "Complete"),
        ("Service/Skill.cs", "GiveSkillXP"),
        ("Service/Skill.cs", "GetMaxDistributableXP"),
        ("Service/Skill.cs", "GetCreatureSkillRank"),
        ("Service/Space.cs", "UpdateSpacePosition"),
        ("Service/Space.cs", "ActivateShipModule"),
        ("Service/Space.cs", "GetShipAccuracy"),
        ("Service/Space.cs", "GetShipEvasion"),
        ("Service/Space.cs", "GetShipAttack"),
        ("Service/Space.cs", "GetShipDefense"),
        ("Service/Space.cs", "ApplyShipDamage"),
        ("Service/Space.cs", "ApplyHullDamage"),
        ("Service/Space.cs", "ApplyDeath"),
        ("Service/Stat.cs", "ReapplyFoodHP"),
        ("Service/Taxi.cs", "RegisterTaxiDestination"),
    };

    // Player records are keyed by character, Account records by the CD key a DM-possessed creature shares with its DM.
    private static readonly string[] RecordReads = { "DB.Get<Player>", "DB.Get<Account>" };

    private static IEnumerable<TestCaseData> Cases() =>
        GuardedReads.Select(read => new TestCaseData(read.File, read.Method).SetName($"{read.Method} in {read.File}"));

    [TestCaseSource(nameof(Cases))]
    public void PlayerRecordRead_IsGuardedAgainstDMPossession(string file, string method)
    {
        var methods = CSharpSyntaxTree.ParseText(DMPossessionHarness.ReadServerFile(file)).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(declaration => declaration.Identifier.ValueText == method)
            .Where(declaration => RecordReads.Any(read => declaration.ToString().Contains(read + "(")) && declaration.ToString().Contains("GetIsPC("))
            .ToList();

        methods.Should().NotBeEmpty($"{method} should read the player record behind a GetIsPC guard");
        foreach (var declaration in methods)
        {
            var guards = declaration.DescendantNodes().OfType<IfStatementSyntax>()
                .Where(statement => statement.Condition.ToString().Contains("GetIsPC("))
                .ToList();
            var reads = declaration.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Where(invocation => RecordReads.Contains(invocation.Expression.ToString()));

            foreach (var read in reads)
            {
                // The GetIsPC condition evaluated last before the read decides whether a possessed creature reaches it.
                var guard = guards.LastOrDefault(statement => statement.Condition.SpanStart < read.SpanStart);
                guard.Should().NotBeNull($"{method} reads the player record without a GetIsPC guard before it");
                guard!.Condition.ToString().Should().Contain("GetIsDMPossessed(",
                    $"the guard before {method}'s player record read lets a DM-possessed creature through");
            }
        }
    }
}
