using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The placeable that carries a Field Engineer pulse effect: when it is created, what it is made with and when it is refused.
/// The engine is a recording fake.
/// </summary>
[TestFixture]
public class FieldEngineerMarkersTests
{
    private const uint ObjectInvalid = 0x7F000000;
    private const uint Area = 70;
    private const uint Marker = 71;

    private readonly List<IDisposable> _scopes = new();
    private FakeNWScript _engine = null!;
    private bool _areaValid;
    private uint _created;

    [SetUp]
    public void SetUp()
    {
        _areaValid = true;
        _created = Marker;
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetAreaFromLocation", _ => _areaValid ? Area : ObjectInvalid);
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! != ObjectInvalid);
        _engine.SetReturnHandler("CreateObject", _ => _created);
        _scopes.Add(NWScriptRuntime.Override(_engine));
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var scope in _scopes)
            scope.Dispose();
        _scopes.Clear();
    }

    [Test]
    public void TheSharedMarkerNamesAreTheOnesTheEmitterAndTheTrapKitsUse()
    {
        FieldEngineerMarkers.FieldEngineerPulseMarkerResref.Should().Be("_mdrn_pl_emitter");
        FieldEngineerMarkers.FieldEngineerPulseMarkerTag.Should().Be("field_engineer_pulse_marker");
        FieldEngineerMarkers.FieldEngineerVisualMinimumDurationSeconds.Should().Be(0.1f);
    }

    [TestCase(VisualEffect.None, 3f)]
    [TestCase(VisualEffect.Vfx_Dur_Aura_Pulse_Red_Orange, 0f)]
    [TestCase(VisualEffect.Vfx_Dur_Aura_Pulse_Red_Orange, -1f)]
    public void NoVisualOrNoDuration_CreatesNothing(VisualEffect visual, float seconds)
    {
        FieldEngineerMarkers.CreateTemporaryFieldEngineerMarker(default, visual, 1f, seconds).Should().Be(ObjectInvalid);

        _engine.CountOf("CreateObject").Should().Be(0);
    }

    [Test]
    public void ALocationOutsideAnyArea_CreatesNothing()
    {
        _areaValid = false;

        FieldEngineerMarkers.CreateTemporaryFieldEngineerMarker(
            default, VisualEffect.Vfx_Dur_Aura_Pulse_Red_Orange, 1f, 3f).Should().Be(ObjectInvalid);

        _engine.CountOf("CreateObject").Should().Be(0);
    }

    [Test]
    public void APlaceableTheEngineRefuses_ReturnsInvalidAndLeavesTheMarkerEffectsAlone()
    {
        _created = ObjectInvalid;

        FieldEngineerMarkers.CreateTemporaryFieldEngineerMarker(
            default, VisualEffect.Vfx_Dur_Aura_Pulse_Red_Orange, 1f, 3f, "missing_resref").Should().Be(ObjectInvalid);

        _engine.CountOf("CreateObject").Should().Be(1);
        _engine.CountOf("SetPlotFlag").Should().Be(0);
        _engine.CountOf("DestroyObject").Should().Be(0);
    }

    [Test]
    public void AMarker_IsAPlotPlaceableWithAPermanentVisualThatIsDestroyedWhenTheDurationEnds()
    {
        var marker = FieldEngineerMarkers.CreateTemporaryFieldEngineerMarker(
            default, VisualEffect.Vfx_Dur_Aura_Pulse_Red_Orange, 2f, 3f);

        marker.Should().Be(Marker);
        var create = _engine.CallsTo("CreateObject").Single();
        create.Arguments[0].Should().Be(ObjectType.Placeable);
        create.Arguments[1].Should().Be(FieldEngineerMarkers.FieldEngineerPulseMarkerResref);
        create.Arguments[4].Should().Be(FieldEngineerMarkers.FieldEngineerPulseMarkerTag);
        _engine.CallsTo("SetPlotFlag").Single().Arguments.Should().Equal(Marker, true);
        _engine.CallsTo("ApplyEffectToObject").Single().Arguments[0].Should().Be(DurationType.Permanent);
        _engine.CallsTo("DestroyObject").Single().Arguments.Should().Equal(Marker, 3f);
    }

    [Test]
    public void AMarkerForAnotherPlaceable_UsesTheResrefItWasGiven()
    {
        FieldEngineerMarkers.CreateTemporaryFieldEngineerMarker(
            default, VisualEffect.Vfx_Dur_Aura_Pulse_Red_Orange, 0.01f, 3f, "other_marker");

        _engine.CallsTo("CreateObject").Single().Arguments[1].Should().Be("other_marker");
    }
}
