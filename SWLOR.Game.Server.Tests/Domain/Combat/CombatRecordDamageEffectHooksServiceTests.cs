#nullable enable
using System.Runtime.InteropServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The damage and heal hook bodies of the combat recorder without an engine. A hook must run the engine function exactly
/// once whatever the recorder does, and must write nothing to the recorder when it cannot read the object, so these
/// call it with null pointers (every engine read fails) and a stand-in for the engine function.
/// </summary>
[TestFixture]
public unsafe class CombatRecordDamageEffectHooksServiceTests
{
    private static int _calls;

    [SetUp]
    public void ResetCalls() => _calls = 0;

    [UnmanagedCallersOnly]
    private static int Engine(void* handler, void* target, void* effect, int loading)
    {
        _calls++;
        return 7;
    }

    private static CombatRecordDamageEffectHooksService Build(
        bool isRecording, out ScriptedProxy recorder, out ScriptedProxy session, out ScriptedProxy damage)
    {
        var recorderContract = ScriptedProxy.Create<ICombatRecorderService>(out recorder);
        recorder.On("get_" + nameof(ICombatRecorderService.IsRecording), _ => isRecording);
        var sessionContract = ScriptedProxy.Create<ICombatRecordSession>(out session);
        var damageContract = ScriptedProxy.Create<ICombatRecordDamageService>(out damage);
        return new CombatRecordDamageEffectHooksService(recorderContract, sessionContract, damageContract);
    }

    [Test]
    public void While_nothing_is_recorded_each_hook_only_asks_the_recorder_and_runs_the_engine_function()
    {
        delegate* unmanaged<void*, void*, void*, int, int> engine = &Engine;
        var hooks = Build(false, out var recorder, out var session, out var damage);

        hooks.ApplyDamage(null, null, null, 0, (nint)engine).Should().Be(7);
        hooks.ApplyHeal(null, null, null, 0, (nint)engine).Should().Be(7);

        _calls.Should().Be(2);
        recorder.Calls.Select(call => call.Member).Should().Equal("get_IsRecording", "get_IsRecording");
        session.Calls.Should().BeEmpty();
        damage.Calls.Should().BeEmpty();
    }

    [Test]
    public void A_file_that_is_loading_is_never_recorded_even_while_a_recording_runs()
    {
        delegate* unmanaged<void*, void*, void*, int, int> engine = &Engine;
        var hooks = Build(true, out _, out var session, out var damage);

        hooks.ApplyDamage(null, null, null, 1, (nint)engine).Should().Be(7);
        hooks.ApplyHeal(null, null, null, 1, (nint)engine).Should().Be(7);

        _calls.Should().Be(2);
        session.Calls.Should().BeEmpty();
        damage.Calls.Should().BeEmpty();
    }

    [Test]
    public void An_object_that_cannot_be_read_runs_the_engine_function_once_and_records_nothing()
    {
        delegate* unmanaged<void*, void*, void*, int, int> engine = &Engine;
        var hooks = Build(true, out _, out var session, out var damage);

        hooks.ApplyDamage(null, null, null, 0, (nint)engine).Should().Be(7);
        _calls.Should().Be(1, "a failed read of the target must not stop the engine from applying the hit");

        hooks.ApplyHeal(null, null, null, 0, (nint)engine).Should().Be(7);
        _calls.Should().Be(2, "a failed read of the target must not stop the engine from applying the heal");
        session.Calls.Should().BeEmpty();
        damage.Calls.Should().BeEmpty();
    }
}
