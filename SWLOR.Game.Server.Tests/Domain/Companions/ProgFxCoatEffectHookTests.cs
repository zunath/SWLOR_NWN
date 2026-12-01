using System.Runtime.InteropServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// The hooks on coating visual effects and petrification: the engine function always runs first and its result is returned,
/// and a creature or effect that cannot be read queues no refresh and never reaches the engine as an error.
/// </summary>
[TestFixture]
public unsafe class ProgFxCoatEffectHookTests
{
    private static int _engineCalls;

    [SetUp]
    public void Reset() => _engineCalls = 0;

    [UnmanagedCallersOnly]
    private static int EngineApply(void* handler, void* target, void* effect, int loading)
    {
        _engineCalls++;
        return 21;
    }

    [UnmanagedCallersOnly]
    private static int EngineRemove(void* handler, void* target, void* effect)
    {
        _engineCalls++;
        return 22;
    }

    private static (ProgFxCoatEffectHook Hook, List<string> Coat, List<string> Tint) Build()
    {
        var coat = new List<string>();
        var tint = new List<string>();
        return (new ProgFxCoatEffectHook(ScriptedService.Create<IProgFxCoatService>(coat), ScriptedService.Create<ITintMapApplyService>(tint)), coat, tint);
    }

    [Test]
    public void Applying_a_visual_effect_runs_the_engine_first_and_an_unreadable_effect_asks_nothing()
    {
        delegate* unmanaged<void*, void*, void*, int, int> engine = &EngineApply;
        var (hook, coat, tint) = Build();

        hook.ApplyVisualEffect(null, null, null, 0, (nint)engine).Should().Be(21);

        _engineCalls.Should().Be(1);
        coat.Should().BeEmpty("the effect row could not be read");
        tint.Should().BeEmpty();
    }

    [Test]
    public void Removing_a_visual_effect_runs_the_engine_first_and_an_unreadable_effect_asks_nothing()
    {
        delegate* unmanaged<void*, void*, void*, int> engine = &EngineRemove;
        var (hook, coat, tint) = Build();

        hook.RemoveVisualEffect(null, null, null, (nint)engine).Should().Be(22);

        _engineCalls.Should().Be(1);
        coat.Should().BeEmpty();
        tint.Should().BeEmpty();
    }

    [Test]
    public void Applying_petrification_runs_the_engine_first_and_an_unreadable_creature_queues_no_refresh()
    {
        delegate* unmanaged<void*, void*, void*, int, int> engine = &EngineApply;
        var (hook, _, tint) = Build();

        hook.ApplyPetrify(null, null, null, 1, (nint)engine).Should().Be(21);

        _engineCalls.Should().Be(1);
        tint.Should().BeEmpty();
    }

    [Test]
    public void Removing_petrification_runs_the_engine_first_and_an_unreadable_creature_queues_no_refresh()
    {
        delegate* unmanaged<void*, void*, void*, int> engine = &EngineRemove;
        var (hook, _, tint) = Build();

        hook.RemovePetrify(null, null, null, (nint)engine).Should().Be(22);

        _engineCalls.Should().Be(1);
        tint.Should().BeEmpty();
    }
}
