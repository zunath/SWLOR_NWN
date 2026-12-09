using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>Character's head scale port, answered by Companions: it sets the head the way <see cref="HelmetModelRendererService"/> does.</summary>
[TestFixture]
public class HeadScaleAppearanceTests
{
    private const uint Creature = 11;

    [Test]
    public void The_adapter_is_the_Character_port()
    {
        typeof(IHeadScaleAppearance).IsAssignableFrom(typeof(HelmetModelRendererService)).Should().BeTrue();
        typeof(IHeadScaleAppearance).Namespace.Should().Be("SWLOR.Game.Server.Domain.Character");
    }

    [Test]
    public void Setting_the_head_scale_of_a_creature_without_a_helmet_render_scales_its_head()
    {
        using var facades = new FacadeContainer();
        using var facadeScope = facades.Install();
        var engine = new FakeNWScript();
        using var engineScope = NWScriptRuntime.Override(engine);

        IHeadScaleAppearance port = new HelmetModelRendererService(ScriptedProxy.Create<IRacialHeadScaleLimits>(out _));
        port.SetHeadScale(Creature, 1.25f);

        var call = engine.CallsTo("SetObjectVisualTransform").Should().ContainSingle().Subject;
        call.Arguments[0].Should().Be(Creature);
        call.Arguments[2].Should().Be(1.25f);
    }
}
