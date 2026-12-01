using System.Runtime.InteropServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Social;

/// <summary>
/// The hook on every chat line the engine sends to one client: it tells the portrait tells service which speaker the
/// recipient's chat log now holds, and always lets the engine send the line.
/// </summary>
[TestFixture]
public unsafe class ChatPortraitSpeakersHookTests
{
    private static int _engineCalls;
    private static int _recordedWhenEngineRan;
    private static List<string> _calls = new();

    [SetUp]
    public void Reset()
    {
        _engineCalls = 0;
        _recordedWhenEngineRan = -1;
        _calls = new List<string>();
    }

    [UnmanagedCallersOnly]
    private static int EngineChatLine(void* message, uint recipient, uint speaker, void* text)
    {
        _engineCalls++;
        _recordedWhenEngineRan = _calls.Count;
        return 5;
    }

    [Test]
    public void A_chat_line_records_its_speaker_for_the_recipient_before_the_engine_sends_it()
    {
        delegate* unmanaged<void*, uint, uint, void*, int> engine = &EngineChatLine;
        var hook = new ChatPortraitSpeakersHook(ScriptedService.Create<IChatPortraitTellsService>(_calls));

        hook.Send(null, 7, 9, null, (nint)engine).Should().Be(5, "the engine's result is the hook's result");

        _calls.Should().Equal("RecordChatLine(7, 9)");
        _recordedWhenEngineRan.Should().Be(1, "the speaker is recorded before the engine function runs");
        _engineCalls.Should().Be(1);
    }

    [Test]
    public void A_failure_to_record_the_speaker_never_keeps_the_line_from_the_client()
    {
        delegate* unmanaged<void*, uint, uint, void*, int> engine = &EngineChatLine;
        var hook = new ChatPortraitSpeakersHook(ScriptedService.Failing<IChatPortraitTellsService>(_calls));

        hook.Send(null, 1, 2, null, (nint)engine).Should().Be(5);

        _engineCalls.Should().Be(1);
        _calls.Should().Equal("RecordChatLine(1, 2)");
    }
}
