using SWLOR.Game.Server.Domain.Character;
using System.Numerics;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.ChatCommandDefinition;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Tests.Service;

public class ChatCommandAuditTests
{
    // The staff and player command sets, which the branch splits across several definitions.
    private static Dictionary<string, ChatCommandDetail> DMCommands() => new IChatCommandListDefinition[]
        {
            new DMVariableChatCommand(), new DMWorldChatCommand(), new DMSpawnChatCommand(), new DMPlayerChatCommand(),
            new DMToolsChatCommand(), new DMShipChatCommand(), new DMCommunicationChatCommand(),
        }
        .SelectMany(definition => definition.BuildChatCommands())
        .ToDictionary(command => command.Key, command => command.Value);

    private static IEnumerable<KeyValuePair<string, ChatCommandDetail>> CharacterCommands() => new IChatCommandListDefinition[]
        {
            new CharacterInfoChatCommand(), new CharacterSocialChatCommand(), new CharacterAppearanceChatCommand(),
            new CharacterCompanionChatCommand(),
        }
        .SelectMany(definition => definition.BuildChatCommands());

    [Test]
    public void IsAudited_EveryStaffCommandIsRecorded()
    {
        var commands = DMCommands();

        commands.Should().ContainKey("kill");
        commands.Values
            .Where(command => !command.Authorization.HasFlag(AuthorizationLevel.Player))
            .Should().NotBeEmpty()
            .And.OnlyContain(command => ChatCommandAudit.IsAudited(command));
        ChatCommandAudit.IsAudited(commands["kill"]).Should().BeTrue();
    }

    [Test]
    public void IsAudited_StaffCommandOpenToEveryoneOnTheTestServerIsStillRecorded()
    {
        var kill = DMCommands()["kill"];

        kill.AvailableToAllOnTestEnvironment.Should().BeTrue();
        ChatCommandAudit.IsAudited(kill).Should().BeTrue();
    }

    [Test]
    public void IsAudited_CommandsPlayersCanRunAreNotRecorded()
    {
        var commands = CharacterCommands()
            .Concat(new DiceChatCommand().BuildChatCommands())
            .ToList();

        commands.Should().Contain(command => command.Value.Authorization == AuthorizationLevel.All);
        commands.Should().Contain(command => command.Value.Authorization == AuthorizationLevel.Player);
        commands.Where(command => command.Value.Authorization.HasFlag(AuthorizationLevel.Player))
            .Should().OnlyContain(command => !ChatCommandAudit.IsAudited(command.Value));
    }

    [Test]
    public void FormatCommand_WithoutArguments_IsTheSlashCommand()
    {
        ChatCommandAudit.FormatCommand("kill", Array.Empty<string>()).Should().Be("/kill");
    }

    [Test]
    public void FormatCommand_WithArguments_KeepsThemInOrder()
    {
        ChatCommandAudit.FormatCommand("spawngold", new[] { "5000", "now" }).Should().Be("/spawngold 5000 now");
    }

    [Test]
    public void DescribePosition_UsesTwoDecimalsWhateverTheCulture()
    {
        var culture = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");

            AuditDescription.DescribePosition(new Vector3(12.345f, -4f, 0.5f)).Should().Be("(12.35, -4.00, 0.50)");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }
    }
}
