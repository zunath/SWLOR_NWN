using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of the pilot's appearance, a part of the space service: the seated stand-in left in the ship's interior, the
/// character's own appearance, height, head scale and tints put back, and the stand-in destroyed. The engine is a fake; the
/// ship appearance check, the race table and the tint refresh are scripted.
/// </summary>
[TestFixture]
public class SpacePilotAppearanceServiceTests
{
    private const uint Pilot = 101;
    private const uint Stand = 301;
    private const uint Chair = 401;
    private const uint Bag = 501;

    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private ScriptedProxy _space = null!;
    private ScriptedProxy _race = null!;
    private ScriptedProxy _tint = null!;
    private SpacePilotAppearanceService _appearance = null!;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is not (0 or 0x7F000000));
        _scope = NWScriptRuntime.Override(_engine);

        var space = ScriptedProxy.Create<ISpaceService>(out _space);
        _space.On("IsShipAppearance", args => (AppearanceType)args[0]! == AppearanceType.SWLORDewback);
        var race = ScriptedProxy.Create<IRaceService>(out _race);
        _race.On("GetDefaultAppearance", _ => new RacialAppearance { AppearanceType = AppearanceType.Human });
        var tint = ScriptedProxy.Create<ITintMapService>(out _tint);
        _tint.On("QueueRefresh", _ => null);
        _appearance = new SpacePilotAppearanceService(race, space, tint, new HelmetModelRendererService(ScriptedProxy.Create<IRacialHeadScaleLimits>(out _)));
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    [Test]
    public void ClonePlayerAndSit_LeavesAnUnarmedPlotCopyNamedPilotAndRecordsItOnThePlayer()
    {
        _engine.SetReturn("CopyObject", Stand);
        _engine.SetReturn("GetNearestObjectByTag", Chair);
        _engine.SetReturn("GetGold", 250);
        _engine.SetReturn("GetMaxHitPoints", 40);
        var items = new Queue<uint>(new uint[] { Bag, 0 });
        _engine.SetReturnHandler("GetFirstItemInInventory", _ => items.Dequeue());
        _engine.SetReturnHandler("GetNextItemInInventory", _ => items.Dequeue());

        _appearance.ClonePlayerAndSit(Pilot, EngineStructures.Create<Location>(7));

        _engine.CallsTo("CopyObject").Should().ContainSingle().Which.Arguments[3].Should().Be("spaceship_copy");
        _engine.CallsTo("GetNearestObjectByTag").Should().ContainSingle().Which.Arguments.Take(2).Should().Equal("pilot_chair", Stand);
        _engine.CallsTo("SetName").Should().ContainSingle().Which.Arguments.Should().Equal(Stand, "Pilot");
        _engine.CallsTo("ChangeToStandardFaction").Should().ContainSingle().Which.Arguments.Should().Equal(Stand, StandardFaction.Defender);
        _engine.CallsTo("TakeGoldFromCreature").Should().ContainSingle().Which.Arguments.Should().Equal(250, Stand, true);
        _engine.CallsTo("SetDroppableFlag").Should().ContainSingle().Which.Arguments.Should().Equal(Bag, false);
        _engine.CallsTo("DestroyObject").Should().ContainSingle().Which.Arguments[0].Should().Be(Bag);
        _engine.CallsTo("SetPlotFlag").Should().ContainSingle().Which.Arguments.Should().Equal(Stand, true);
        _engine.CallsTo("SetLocalObject").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, "SPACE_PILOT_CLONE", Stand);
    }

    [Test]
    public void RestoreCharacterAppearance_PutsBackTheStoredAppearanceHeightAndTints()
    {
        var dbPlayer = new Player("uuid-101")
        {
            OriginalAppearanceType = AppearanceType.Wookiee,
            AppearanceScale = 1.2f,
            HeadAppearanceScale = 0.9f
        };

        _appearance.RestoreCharacterAppearance(Pilot, dbPlayer);

        dbPlayer.OriginalAppearanceType.Should().Be(AppearanceType.Wookiee);
        _engine.CallsTo("SetCreatureAppearanceType").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, AppearanceType.Wookiee);
        _engine.CallsTo("SetObjectVisualTransform").Select(call => (call.Arguments[0], call.Arguments[2]))
            .Should().Contain((Pilot, 1.2f)).And.Contain((Pilot, 0.9f));
        _tint.Calls.Should().ContainSingle().Which.Arguments[0].Should().Be(Pilot);
        _race.Calls.Should().BeEmpty();
    }

    [TestCase(AppearanceType.Invalid)]
    [TestCase(AppearanceType.SWLORDewback)]
    public void RestoreCharacterAppearance_RepairsAnUnusableAppearanceFromTheRacialDefault(AppearanceType stored)
    {
        var dbPlayer = new Player("uuid-101") { OriginalAppearanceType = stored };

        _appearance.RestoreCharacterAppearance(Pilot, dbPlayer);

        dbPlayer.OriginalAppearanceType.Should().Be(AppearanceType.Human, "the entity carries the repair for the caller to save");
        _engine.CallsTo("SetCreatureAppearanceType").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, AppearanceType.Human);
        _race.Calls.Should().ContainSingle();
    }

    [Test]
    public void RestoreCharacterAppearance_FallsBackToTheNormalHeightWhenNoneIsStored()
    {
        var dbPlayer = new Player("uuid-101")
        {
            OriginalAppearanceType = AppearanceType.Human,
            AppearanceScale = 0f,
            HeadAppearanceScale = 0f
        };

        _appearance.RestoreCharacterAppearance(Pilot, dbPlayer);

        _engine.CallsTo("SetObjectVisualTransform").Select(call => call.Arguments[2]).Should().OnlyContain(scale => (float)scale! == 1.0f);
    }

    [Test]
    public void DestroyPilotClone_DestroysTheStandInAndForgetsIt()
    {
        _engine.SetReturn("GetLocalObject", Stand);

        _appearance.DestroyPilotClone(Pilot);

        _engine.CallsTo("GetLocalObject").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, "SPACE_PILOT_CLONE");
        _engine.CallsTo("DestroyObject").Should().ContainSingle().Which.Arguments[0].Should().Be(Stand);
        _engine.CallsTo("DeleteLocalObject").Should().ContainSingle().Which.Arguments.Should().Equal(Pilot, "SPACE_PILOT_CLONE");
    }

    [Test]
    public void DestroyPilotClone_WithNoStandInOnlyClearsTheVariable()
    {
        _appearance.DestroyPilotClone(Pilot);

        _engine.CountOf("DestroyObject").Should().Be(0);
        _engine.CallsTo("DeleteLocalObject").Should().ContainSingle();
    }
}
