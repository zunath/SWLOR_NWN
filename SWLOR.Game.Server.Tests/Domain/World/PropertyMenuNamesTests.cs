using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Feature.DialogDefinition;

namespace SWLOR.Game.Server.Tests.Domain.World;

/// <summary>The property logic starts its menus by name without naming the dialog types; each name is the type name the dialog is registered under.</summary>
[TestFixture]
public class PropertyMenuNamesTests
{
    [Test]
    public void PlaceCityHall_equals_the_name_of_its_dialog()
    {
        PropertyMenuNames.PlaceCityHall.Should().Be(nameof(PlaceCityHallDialog));
    }
}
