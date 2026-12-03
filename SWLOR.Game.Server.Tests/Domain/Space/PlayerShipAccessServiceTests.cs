using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// The ship lists of ship management over the in-memory database. The database filters by the query's fields, which the in-memory one
/// does not read, so these tests hold what the service does with the rows it gets back; the queries themselves are checked by
/// <c>ShipManagementAccessEngineTests</c> against the real index.
/// </summary>
[TestFixture]
public class PlayerShipAccessServiceTests
{
    private const string PlayerId = "player-1";
    private const string OtherPlayerId = "player-2";

    private InMemoryDBService _db = null!;
    private PlayerShipAccessService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _db = new InMemoryDBService();
        _service = new PlayerShipAccessService(_db);
    }

    [Test]
    public void GetOwnedShips_returns_every_row_the_search_finds()
    {
        _db.With(new PlayerShip { OwnerPlayerId = PlayerId, PropertyId = "a" }).With(new PlayerShip { OwnerPlayerId = PlayerId, PropertyId = "b" });

        _service.GetOwnedShips(PlayerId).Select(ship => ship.PropertyId).Should().BeEquivalentTo("a", "b");
    }

    [Test]
    public void GetOwnedShips_asks_the_database_for_nothing_more_when_there_are_no_rows()
    {
        _service.GetOwnedShips(PlayerId).Should().BeEmpty();

        _db.Queries.Should().ContainSingle("the count came back empty, so no page is asked for");
    }

    [Test]
    public void GetSharedPropertyIds_is_empty_without_permission_records()
    {
        _service.GetSharedPropertyIds(PlayerId).Should().BeEmpty();
    }

    [Test]
    public void GetSharedPropertyIds_drops_blank_ids_and_the_properties_of_ships_the_player_owns()
    {
        _db.With(new WorldPropertyPermission { PlayerId = PlayerId, PropertyId = "owned" })
            .With(new WorldPropertyPermission { PlayerId = PlayerId, PropertyId = "shared" })
            .With(new WorldPropertyPermission { PlayerId = PlayerId, PropertyId = " " })
            .With(new WorldPropertyPermission { PlayerId = PlayerId, PropertyId = "shared" })
            .With(new PlayerShip { OwnerPlayerId = PlayerId, PropertyId = "owned" });

        _service.GetSharedPropertyIds(PlayerId).Should().Equal("shared");
    }

    [Test]
    public void GetSharedShipsPage_is_empty_for_no_property_ids_and_never_queries()
    {
        var page = _service.GetSharedShipsPage(Array.Empty<string>(), 0, 10, out var total);

        page.Should().BeEmpty();
        total.Should().Be(0);
        _db.Queries.Should().BeEmpty();
    }

    [Test]
    public void GetSharedShipsPage_pairs_each_listed_starship_with_its_ship_and_skips_other_properties()
    {
        var starship = new WorldProperty { PropertyType = PropertyType.Starship, CustomName = "Ghost" };
        var other = new WorldProperty { PropertyType = PropertyType.Starship, CustomName = "Not listed" };
        var apartment = new WorldProperty { PropertyType = PropertyType.Apartment, CustomName = "Flat" };
        var ship = new PlayerShip { OwnerPlayerId = OtherPlayerId, PropertyId = starship.Id };
        _db.With(starship).With(other).With(apartment).With(ship);

        var page = _service.GetSharedShipsPage(new[] { starship.Id, apartment.Id }, 0, 10, out var total);

        page.Should().ContainSingle().Which.Should().Be((ship, starship));
        total.Should().Be(3, "the count is the database's; the page keeps only the listed starships");
    }

    [Test]
    public void GetSharedShipsPage_leaves_out_a_starship_that_has_no_ship_record()
    {
        var starship = new WorldProperty { PropertyType = PropertyType.Starship };
        _db.With(starship);

        _service.GetSharedShipsPage(new[] { starship.Id }, 0, 10, out _).Should().BeEmpty();
    }

    [Test]
    public void RemoveSharedAccess_does_nothing_for_no_ship_or_for_the_owner()
    {
        var ship = new PlayerShip { OwnerPlayerId = PlayerId, PropertyId = "ship-property" };

        _service.RemoveSharedAccess(PlayerId, null).Should().Be(0);
        _service.RemoveSharedAccess(PlayerId, ship).Should().Be(0);

        _db.Queries.Should().BeEmpty();
        _db.Deleted.Should().BeEmpty();
    }

    [Test]
    public void RemoveSharedAccess_deletes_the_players_records_on_the_ship_and_its_storage_categories_only()
    {
        var ship = new PlayerShip { OwnerPlayerId = OtherPlayerId, PropertyId = "ship-property" };
        var category = new WorldPropertyCategory { ParentPropertyId = "ship-property" };
        var onShip = new WorldPropertyPermission { PlayerId = PlayerId, PropertyId = "ship-property" };
        var onCategory = new WorldPropertyPermission { PlayerId = PlayerId, PropertyId = category.Id };
        var onOtherShip = new WorldPropertyPermission { PlayerId = PlayerId, PropertyId = "other-ship" };
        var ownersOwn = new WorldPropertyPermission { PlayerId = OtherPlayerId, PropertyId = "ship-property" };
        _db.With(category).With(onShip).With(onCategory).With(onOtherShip).With(ownersOwn);

        var removed = _service.RemoveSharedAccess(PlayerId, ship);

        removed.Should().Be(2);
        _db.Deleted.Should().BeEquivalentTo(onShip.Id, onCategory.Id);
    }
}
