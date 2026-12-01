using System.Runtime.InteropServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Foundation;

/// <summary>
/// The hook on the engine's validation of a new server character: it records that initial setup is pending only for a
/// character the engine accepted, and always returns the engine's result.
/// </summary>
[TestFixture]
public unsafe class PlayerCreationHookTests
{
    private static uint _result;
    private static int _engineCalls;

    [SetUp]
    public void Reset() => _engineCalls = 0;

    [UnmanagedCallersOnly]
    private static uint EngineValidates(void* server, void* client, void* data, uint size)
    {
        _engineCalls++;
        return _result;
    }

    [Test]
    public void A_rejected_character_returns_the_engines_message_and_touches_no_record()
    {
        _result = 110633;
        var calls = new List<string>();
        delegate* unmanaged<void*, void*, void*, uint, uint> engine = &EngineValidates;

        new PlayerCreationHook(ScriptedService.Create<IDBService>(calls)).Validate(null, null, null, 0, (nint)engine).Should().Be(110633u);

        _engineCalls.Should().Be(1);
        calls.Should().BeEmpty();
    }

    [Test]
    public void An_accepted_character_that_cannot_be_read_returns_success_without_recording_initial_setup()
    {
        _result = 0;
        var calls = new List<string>();
        delegate* unmanaged<void*, void*, void*, uint, uint> engine = &EngineValidates;

        new PlayerCreationHook(ScriptedService.Create<IDBService>(calls)).Validate(null, null, null, 0, (nint)engine).Should().Be(0u,
            "a failure to record is logged and the entry guard refuses setup later; the engine's acceptance stands");

        _engineCalls.Should().Be(1);
        calls.Should().BeEmpty("no player id was read, so nothing was loaded or saved");
    }

    [Test]
    public void A_character_whose_record_exists_is_not_saved_again()
    {
        var saved = new List<string>();
        var record = typeof(PlayerCreationHook).GetMethod("RecordValidatedCreation",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;

        record.Invoke(null, [0u, "known", (Func<Player>)(() => new Player("known")), (Action)(() => saved.Add("file")), (Action<Player>)(_ => saved.Add("player"))]);
        record.Invoke(null, [0u, " ", (Func<Player>)(() => null!), (Action)(() => saved.Add("file")), (Action<Player>)(_ => saved.Add("player"))]);

        saved.Should().BeEmpty("a known player and a blank id are left alone");
    }
}
