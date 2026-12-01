using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>The prop placeable that stands on a resource node: the harvester content and the Prospecting world both destroy it.</summary>
[TestFixture]
public class ProspectingResourcePropsTests
{
    private const uint ObjectInvalid = 0x7F000000;
    private const uint Node = 1001;
    private const uint Prop = 2001;

    private PlayerEngine _engine = null!;

    [SetUp]
    public void SetUp()
    {
        _engine = new PlayerEngine();
        _ = new LocalVariables(_engine.Engine);
        _engine.Engine.SetReturnHandler("GetIsObjectValid", arguments => (uint)arguments[0]! != ObjectInvalid);
    }

    [TearDown]
    public void TearDown() => _engine.Dispose();

    [Test]
    public void DestroyProp_removes_plot_and_kills_the_prop_the_node_points_to()
    {
        _engine.Engine.SetLocalObject(Node, "RESOURCE_PROP_OBJ", Prop);

        ProspectingResourceProps.DestroyProp(Node);

        var plot = _engine.Engine.CallsTo("SetPlotFlag").Should().ContainSingle().Subject;
        plot.Arguments[0].Should().Be(Prop);
        plot.Arguments[1].Should().Be(false);
        var applied = _engine.Engine.CallsTo("ApplyEffectToObject").Should().ContainSingle().Subject;
        applied.Arguments[2].Should().Be(Prop);
        _engine.Engine.CallsTo("EffectDeath").Should().ContainSingle();
    }

    [Test]
    public void DestroyProp_does_nothing_for_a_node_without_a_prop()
    {
        ProspectingResourceProps.DestroyProp(Node);

        _engine.Engine.CallsTo("SetPlotFlag").Should().BeEmpty();
        _engine.Engine.CallsTo("ApplyEffectToObject").Should().BeEmpty();
    }
}
