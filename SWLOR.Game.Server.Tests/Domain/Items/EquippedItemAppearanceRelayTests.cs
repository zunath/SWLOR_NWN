using System;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Items;

namespace SWLOR.Game.Server.Tests.Domain.Items;

/// <summary>
/// The relay behind Items' <see cref="IEquippedItemAppearance"/>: it takes no service and answers every member with
/// the service registered from the refresh service's module cache handler.
/// </summary>
[TestFixture]
public class EquippedItemAppearanceRelayTests
{
    private sealed class Recorder : IEquippedItemAppearance
    {
        public readonly System.Collections.Generic.List<string> Calls = new();

        public void Refresh(uint creature, uint item) => Calls.Add($"Refresh {creature} {item}");

        public void Refresh(uint creature, uint item, bool resetShaderOverrides) =>
            Calls.Add($"Refresh {creature} {item} {resetShaderOverrides}");

        public void ApplyOutfit(uint creature, uint clothes, uint template) => Calls.Add($"ApplyOutfit {creature} {clothes} {template}");

        public void ApplyHelmet(uint creature, uint helmet, uint template) => Calls.Add($"ApplyHelmet {creature} {helmet} {template}");
    }

    [Test]
    public void The_relay_takes_no_service()
    {
        typeof(EquippedItemAppearanceRelay).GetConstructors().Should().ContainSingle()
            .Which.GetParameters().Should().BeEmpty();
    }

    [Test]
    public void Every_member_reaches_the_registered_service_with_its_arguments()
    {
        var target = new Recorder();
        IEquippedItemAppearanceRelay relay = new EquippedItemAppearanceRelay();
        relay.Register(target);

        relay.Refresh(1, 2);
        relay.Refresh(1, 2, false);
        relay.ApplyOutfit(1, 2, 3);
        relay.ApplyHelmet(1, 2, 3);

        target.Calls.Should().Equal("Refresh 1 2", "Refresh 1 2 False", "ApplyOutfit 1 2 3", "ApplyHelmet 1 2 3");
    }

    [Test]
    public void A_call_before_a_service_registers_says_so()
    {
        IEquippedItemAppearance relay = new EquippedItemAppearanceRelay();

        var act = () => relay.Refresh(1, 2);

        act.Should().Throw<InvalidOperationException>();
    }

    [Test]
    public void A_later_registration_replaces_the_service_and_none_is_refused()
    {
        var first = new Recorder();
        var second = new Recorder();
        var relay = new EquippedItemAppearanceRelay();
        relay.Register(first);
        relay.Register(second);

        ((IEquippedItemAppearance)relay).Refresh(1, 2);

        first.Calls.Should().BeEmpty();
        second.Calls.Should().Equal("Refresh 1 2");
        var act = () => relay.Register(null!);
        act.Should().Throw<ArgumentNullException>();
    }
}
