using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Service;

namespace SWLOR.Game.Server.Tests.Service;

// A Comms message of a lone "[" (DMFI's module chat script lets it through as a doubled lead-in)
// parsed to no components, so the message body was empty and ColorToken.Orange threw from
// on_nwnx_chat. Messages with no visible text are now dropped before any channel colors them.
public class CommunicationEmptyMessageTests
{
    [TestCase("[")]
    [TestCase("[]")]
    [TestCase("[][]")]
    public void RegularStyle_EmptyBrackets_SplitIntoNoComponents(string message)
    {
        // The input from the production error: every piece is empty and stripped.
        Invoke("SplitMessageIntoComponents_Regular", message).Should().BeEmpty();
    }

    [Test]
    public void PartyColor_ThrowsOnAnEmptyMessageBody()
    {
        // The crash: the Comms channel wrapped the empty body in its orange color.
        var act = () => ColorToken.Orange(string.Empty);

        act.Should().Throw<ArgumentException>();
    }

    [TestCase("[", EmoteStyle.Regular)]
    [TestCase("[", EmoteStyle.Novel)]
    [TestCase("[]", EmoteStyle.Regular)]
    [TestCase("[ ]", EmoteStyle.Regular)]
    [TestCase("[][]", EmoteStyle.Regular)]
    [TestCase("[]", EmoteStyle.Novel)]
    [TestCase("[ ]", EmoteStyle.Novel)]
    [TestCase("//", EmoteStyle.Regular)]
    [TestCase("((", EmoteStyle.Regular)]
    [TestCase("(())", EmoteStyle.Regular)]
    [TestCase("(( ))", EmoteStyle.Novel)]
    public void MarkupWithNoText_HasNothingToSend(string message, EmoteStyle style)
    {
        BuildChatComponents(message, style).Should().BeEmpty();
    }

    [TestCase("hello", EmoteStyle.Regular)]
    [TestCase("[[", EmoteStyle.Regular)]
    [TestCase("[waves]", EmoteStyle.Regular)]
    [TestCase("**", EmoteStyle.Regular)]
    [TestCase("hi [] there", EmoteStyle.Regular)]
    [TestCase("\"hello\"", EmoteStyle.Novel)]
    [TestCase("[waves]", EmoteStyle.Novel)]
    [TestCase("// brb", EmoteStyle.Regular)]
    [TestCase("((brb))", EmoteStyle.Novel)]
    public void MessagesWithText_StillSend(string message, EmoteStyle style)
    {
        BuildChatComponents(message, style).Should().NotBeEmpty();
    }

    [Test]
    public void OOCMessage_KeepsItsMarkersAndOOCColor()
    {
        var component = BuildChatComponents("((brb))", EmoteStyle.Regular).Single();
        var type = component.GetType();

        type.GetProperty("Text")!.GetValue(component).Should().Be("((brb))");
        type.GetProperty("IsOOC")!.GetValue(component).Should().Be(true);
        type.GetProperty("IsTranslatable")!.GetValue(component).Should().Be(false);
    }

    [Test]
    public void EmoteComponents_AreMarkedAsEmotes()
    {
        var components = BuildChatComponents("hello [waves]", EmoteStyle.Regular);
        var emote = components.Single(c => (string)c.GetType().GetProperty("Text")!.GetValue(c) == "waves");

        emote.GetType().GetProperty("IsEmote")!.GetValue(emote).Should().Be(true);
    }

    [Test]
    public void BlankMessage_IsSkippedSoTheEngineSendsNoBlankLine()
    {
        var source = File.ReadAllText(Path.Combine(
            FindRepositoryRoot().FullName,
            "SWLOR.Game.Server",
            "Service",
            "Communication.cs")).Replace("\r\n", "\n");

        // Returning without SkipMessage let the engine send "/p" plus spaces as a blank Comms line.
        source.Should().Contain(
            "if (string.IsNullOrWhiteSpace(message))\n" +
            "            {\n" +
            "                // A blank message has nothing to show, so the engine must not send it as a blank line either.\n" +
            "                ChatPlugin.SkipMessage();\n" +
            "                return;\n" +
            "            }");
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
        {
            directory = directory.Parent;
        }

        return directory ?? throw new DirectoryNotFoundException("Repository root not found.");
    }

    private static List<object> BuildChatComponents(string message, EmoteStyle style)
    {
        return Invoke("BuildChatComponents", message, style);
    }

    private static List<object> Invoke(string methodName, params object[] arguments)
    {
        var result = (IEnumerable)typeof(Communication)
            .GetMethod(methodName, BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, arguments)!;

        return result.Cast<object>().ToList();
    }
}
