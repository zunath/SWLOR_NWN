using System;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// Items' port for a worn item's look, answered by Companions: each member is one call into the static
/// <c>EquippedItemAppearance</c>.
/// </summary>
[TestFixture]
public class ItemAppearanceRefreshServiceTests
{
    private const uint Creature = 11;
    private const uint Item = 12;
    private const uint Template = 13;

    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", _ => false);
        _scope = NWScriptRuntime.Override(_engine);
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    [Test]
    public void The_service_is_the_Items_port_and_the_container_interface_extends_it()
    {
        typeof(IEquippedItemAppearance).Namespace.Should().Be("SWLOR.Game.Server.Domain.Items");
        typeof(IItemAppearanceRefreshService).GetInterfaces().Should().Contain(typeof(IEquippedItemAppearance));
        typeof(IItemAppearanceRefreshService).IsAssignableFrom(typeof(ItemAppearanceRefreshService)).Should().BeTrue();
        typeof(ItemAppearanceRefreshService).GetConstructors().Single().GetParameters().Should().BeEmpty();
    }

    [Test]
    public void Refresh_with_a_creature_that_is_gone_stops_at_the_first_validity_check()
    {
        IEquippedItemAppearance port = new ItemAppearanceRefreshService();

        port.Refresh(Creature, Item);

        _engine.CallsTo("GetIsObjectValid").Select(call => call.Arguments[0]).Should().Equal(Creature);
    }

    [Test]
    public void ApplyOutfit_with_a_creature_that_is_gone_stops_at_the_first_validity_check()
    {
        IEquippedItemAppearance port = new ItemAppearanceRefreshService();

        port.ApplyOutfit(Creature, Item, Template);

        _engine.CallsTo("GetIsObjectValid").Select(call => call.Arguments[0]).Should().Equal(Creature);
    }

    [Test]
    public void ApplyHelmet_with_a_creature_that_is_gone_stops_at_the_first_validity_check()
    {
        IEquippedItemAppearance port = new ItemAppearanceRefreshService();

        port.ApplyHelmet(Creature, Item, Template);

        _engine.CallsTo("GetIsObjectValid").Select(call => call.Arguments[0]).Should().Equal(Creature);
    }
}
