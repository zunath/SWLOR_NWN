using System.Collections;
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Native;

/// <summary>
/// The muzzle anchors when a hot reload quiesces the old build: the pools are this build's memory, so every
/// actor's anchors, an NPC's as well as a player's, are destroyed rather than left in the world for good.
/// </summary>
[TestFixture]
[NonParallelizable]
public class PairedRangedPresentationReloadTests
{
    private const uint Gunner = 701;
    private const uint Player = 702;

    private CombatPairedRangedPresentationService _presentation = null!;
    private IDictionary _anchors = null!;

    [SetUp]
    public void BuildPresentation()
    {
        _presentation = new CombatPairedRangedPresentationService(ScriptedService.Failing<ITwinPistolEquipmentService>());
        _anchors = (IDictionary)typeof(CombatPairedRangedPresentationService)
            .GetField("Anchors", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_presentation)!;
    }

    [Test]
    public void A_reload_destroys_the_anchors_of_every_actor_not_only_the_players_online()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsObjectValid", _ => true);
        using var scope = NWScriptRuntime.Override(engine);
        _anchors[Gunner] = (new uint[] { 801, 802 }, new long[2], 0L, 900u);
        _anchors[Player] = (new uint[] { 803 }, new long[1], 0L, 900u);

        _presentation.ReleaseAllForReload(new[] { Player });

        engine.CallsTo("DestroyObject").Select(call => (uint)call.Arguments[0]!).Should().BeEquivalentTo(new uint[] { 801, 802, 803 });
        _anchors.Count.Should().Be(0);
    }
}
