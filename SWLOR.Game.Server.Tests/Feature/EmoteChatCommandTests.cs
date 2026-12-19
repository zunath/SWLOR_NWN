using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.ChatCommandDefinition;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

public class EmoteChatCommandTests
{
    [Test]
    public void JumpingJacks_LoopsLikeTheOtherExerciseEmotes()
    {
        var commands = new EmoteChatCommand().BuildChatCommands();

        foreach (var name in new[] { "jumpingjacks", "situp", "squat" })
        {
            commands.Should().ContainKey(name);
            commands[name].IsEmote.Should().BeTrue();
            commands[name].IsEmoteLooping.Should().BeTrue($"/{name} should repeat until the player moves");
        }

        commands["jumpingjacks"].EmoteAnimation.Should().Be(Animation.JumpingJacks);
    }

    [Test]
    public void EveryEmoteUsingALoopingAnimation_IsMarkedLooping()
    {
        // Looping animation constants sit below 100; fire-and-forget ones start at 100.
        // Played without a duration, a looping animation runs once and stops.
        var oneShotLoopingEmotes = new EmoteChatCommand().BuildChatCommands()
            .Where(pair => pair.Value.IsEmote
                           && (int)pair.Value.EmoteAnimation < 100
                           && !pair.Value.IsEmoteLooping)
            .Select(pair => pair.Key)
            .ToList();

        oneShotLoopingEmotes.Should().BeEmpty();
    }
}
