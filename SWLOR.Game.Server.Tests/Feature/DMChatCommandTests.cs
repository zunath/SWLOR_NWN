using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.ChatCommandDefinition;
using Faction = SWLOR.Game.Server.Service.Faction;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

public class DMChatCommandTests
{
    [Test]
    public void TeleportToTarget_AllowsStaffAndTestUsersToTargetCreaturesOrGround()
    {
        var commands = new DMChatCommand().BuildChatCommands();

        commands.Should().ContainKey("tpto");

        var command = commands["tpto"];
        command.Authorization.Should().Be(AuthorizationLevel.DM | AuthorizationLevel.Admin);
        command.AvailableToAllOnTestEnvironment.Should().BeTrue();
        command.RequiresTarget.Should().BeTrue();
        command.ValidTargetTypes.Should().Be(ObjectType.Creature | ObjectType.Tile);
        command.AllowsLocationTarget.Should().BeTrue();
    }

    [Test]
    public void BattleGrid_OpensForDMsAndAdminsWithoutATarget()
    {
        var commands = new DMChatCommand().BuildChatCommands();

        commands.Should().ContainKey("battlegrid");

        var command = commands["battlegrid"];
        command.Authorization.Should().Be(AuthorizationLevel.DM | AuthorizationLevel.Admin);
        command.AvailableToAllOnTestEnvironment.Should().BeFalse("the grid is shown to every player in the area");
        command.RequiresTarget.Should().BeFalse();
        command.ValidateArguments.Should().BeNull("an admin on a player character must not be turned away after passing the permission check");
        // The action opening the window is covered in-engine by DMToolbarEngineTests.BattleGridDrawsAndRemovesSections.
        command.DoAction.Should().NotBeNull();
    }

    [Test]
    public void SpawnBeastEgg_AllowsStaffAndTestUsersToCreateTypedEggs()
    {
        var commands = new DMChatCommand().BuildChatCommands();

        commands.Should().ContainKey("spawnegg");

        var command = commands["spawnegg"];
        command.Authorization.Should().Be(AuthorizationLevel.DM | AuthorizationLevel.Admin);
        command.AvailableToAllOnTestEnvironment.Should().BeTrue();
        command.RequiresTarget.Should().BeFalse();
        command.Description.Should().Contain("/spawnegg help");
        command.ValidateArguments.Should().NotBeNull();
        command.DoAction.Should().NotBeNull();
        command.ValidateArguments(0, "help").Should().BeEmpty();
    }

    [Test]
    public void SpawnBeastEgg_HelpListsConfiguredTypesAndEggsReceiveTheDNATypeProperty()
    {
        var root = FindRepositoryRoot();
        var dmChatCommandSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "ChatCommandDefinition",
            "DMChatCommand.cs"));
        var beastMasterySource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Service",
            "BeastMastery.cs"));

        dmChatCommandSource.Should().Contain("BeastMastery.GetAllBeastTypes()")
            .And.Contain("Usage: /spawnegg <beast type>")
            .And.Contain("[NWNEventHandler(ScriptName.OnModuleCacheAfter)]")
            .And.Contain("_spawnBeastEggHelpMessages = messages.ToArray()")
            .And.Contain("foreach (var message in _spawnBeastEggHelpMessages)")
            .And.Contain("BeastMastery.CreateBeastEgg(beastType, user)");
        beastMasterySource.Should().Contain("ItemPropertyCustom(ItemPropertyType.DNAType, (int)beastType)");
    }

    [Test]
    public void LocationTargeting_IsOptInForChatCommands()
    {
        var root = FindRepositoryRoot();
        var chatCommandSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Service",
            "ChatCommand.cs"));
        var targetingSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Service",
            "Targeting.cs"));
        var dmChatCommandSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "ChatCommandDefinition",
            "DMChatCommand.cs"));

        chatCommandSource.Should().Contain("chatCommand.AllowsLocationTarget");
        targetingSource.Should().Contain("targetingAction.AllowsLocationTarget && targetedLocation != Vector3()");
        targetingSource.Should().Contain("targetingAction.SelectionAction(OBJECT_INVALID);");
        dmChatCommandSource.Should().Contain("_builder.Create(\"tpto\")");
        dmChatCommandSource.Should().Contain(".RequiresTarget(ObjectType.Creature | ObjectType.Tile)");
        dmChatCommandSource.Should().Contain(".AllowsLocationTarget()");
        dmChatCommandSource.Should().Contain("ActionJumpToLocation(location)");
    }

    [Test]
    public void ResetCooldowns_IncludesThePerkRefundTimer()
    {
        var commands = new DMChatCommand().BuildChatCommands();

        commands.Should().ContainKey("resetcooldowns");
        commands["resetcooldown"].Should().BeSameAs(commands["resetcooldowns"]);
        commands["resetcooldowns"].Description.Should().Contain("perk refund");
        commands["resetcooldowns"].Description.Should().Contain("introduction");

        var root = FindRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "ChatCommandDefinition",
            "DMChatCommand.cs"));
        var methodStart = source.IndexOf("private void ResetAbilityRecastTimers()", StringComparison.Ordinal);
        var methodEnd = source.IndexOf("private void AdjustFactionStanding()", methodStart, StringComparison.Ordinal);
        var method = source[methodStart..methodEnd];
        var perksViewModelSource = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ViewModel",
            "PerksViewModel.cs"));

        method.Should().Contain("dbPlayer.DatePerkRefundAvailable = DateTime.UtcNow;");
        method.Should().Contain("dbPlayer.RecastTimes.Clear();");
        method.Should().Contain("Gui.PublishRefreshEvent(target, new PerkRefundCooldownResetRefreshEvent());");
        perksViewModelSource.Should().Contain("IGuiRefreshable<PerkRefundCooldownResetRefreshEvent>");
        perksViewModelSource.Should().Contain("public void Refresh(PerkRefundCooldownResetRefreshEvent payload)");
        perksViewModelSource.Should().Contain("SelectPerkAt(selectedPerkIndex);");
    }

    [TestCase("")]
    [TestCase("1")]
    [TestCase("1 100 extra")]
    public void AdjustFactionStanding_WrongArgumentCount_ShowsUsage(string arguments)
    {
        var args = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // The test server logged IndexOutOfRangeException here: validation read args[0] and args[1] unchecked.
        Faction.LoadFactions();
        var command = new DMChatCommand().BuildChatCommands()["adjustfactionstanding"];

        var error = command.ValidateArguments(0, args);

        error.Should().StartWith("Usage: /adjustfactionstanding <faction id> <amount>.")
            .And.Contain("1 = Republic Military")
            .And.Contain("8 = Mandalorian");
    }

    [TestCase("0", "100", "Invalid faction id.")]
    [TestCase("99", "100", "Invalid faction id.")]
    [TestCase("abc", "100", "Invalid faction id.")]
    [TestCase("1", "abc", "Invalid amount.")]
    [TestCase("1", "5001", "Invalid amount.")]
    [TestCase("1", "-5001", "Invalid amount.")]
    public void AdjustFactionStanding_InvalidArguments_ExplainWhatIsWrong(string factionId, string amount, string expected)
    {
        Faction.LoadFactions();
        var command = new DMChatCommand().BuildChatCommands()["adjustfactionstanding"];

        command.ValidateArguments(0, factionId, amount).Should().StartWith(expected).And.Contain("Usage:");
    }

    [TestCase("1", "100")]
    [TestCase("8", "-5000")]
    public void AdjustFactionStanding_ValidArguments_PassValidation(string factionId, string amount)
    {
        Faction.LoadFactions();
        var command = new DMChatCommand().BuildChatCommands()["adjustfactionstanding"];

        command.ValidateArguments(0, factionId, amount).Should().BeEmpty();
    }

    [TestCase("abc")]
    [TestCase("99999999999")]
    public void SetXPBonus_NonNumericAmount_ShowsRangeInsteadOfThrowing(string amount)
    {
        var command = new DMChatCommand().BuildChatCommands()["setxpbonus"];

        command.ValidateArguments(0, amount).Should().Be("Value must be between 0 and 25.");
    }

    [Test]
    public void SetXPBonus_MissingAmount_ShowsUsage()
    {
        var command = new DMChatCommand().BuildChatCommands()["setxpbonus"];

        command.ValidateArguments(0).Should().Be("Requires a number to be entered. Example: /setxpbonus 10");
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
                return directory;

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the SWLOR_NWN repository root.");
    }
}
