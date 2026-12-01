using System.Runtime.InteropServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The hook on the engine's quickbar loading: the engine loads the quickbar first, then the hook applies the saved targeting
/// preferences, and a failure to apply them never reaches the engine.
/// </summary>
[TestFixture]
public unsafe class QuickbarFeatLoadingHookTests
{
    private static int _engineCalls;

    [SetUp]
    public void Reset() => _engineCalls = 0;

    [UnmanagedCallersOnly]
    private static void EngineQuickButtons(void* creature, void* resource, void* structure) => _engineCalls++;

    [Test]
    public void The_engine_loads_the_quickbar_and_an_unreadable_creature_gets_no_preferences()
    {
        var calls = new List<string>();
        delegate* unmanaged<void*, void*, void*, void> engine = &EngineQuickButtons;

        new QuickbarFeatLoadingHook(ScriptedService.Create<IQuickCastService>(calls)).LoadQuickButtons(null, null, null, (nint)engine);

        _engineCalls.Should().Be(1);
        calls.Should().BeEmpty("the creature's id could not be read, so no preferences were applied");
    }
}
