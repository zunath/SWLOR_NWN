using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Economy;

namespace SWLOR.Game.Server.Tests.Domain.Economy;

/// <summary>
/// The bank terminal waypoints of each property bank area: each waypoint is kept once, in the order it was recorded, apart from
/// the other areas'.
/// </summary>
[TestFixture]
public class BankWaypointServiceTests
{
    private const uint BankArea = 100;
    private const uint OtherBankArea = 200;

    [Test]
    public void A_new_service_holds_no_waypoint()
    {
        new BankWaypointService().GetBankWaypoints(BankArea).Should().BeEmpty();
    }

    [Test]
    public void AddBankWaypoint_keeps_each_waypoint_once_in_the_order_it_was_recorded()
    {
        var service = new BankWaypointService();

        service.AddBankWaypoint(BankArea, 11);
        service.AddBankWaypoint(BankArea, 12);
        service.AddBankWaypoint(BankArea, 11);

        service.GetBankWaypoints(BankArea).Should().Equal(11u, 12u);
    }

    [Test]
    public void Each_area_keeps_its_own_waypoints()
    {
        var service = new BankWaypointService();

        service.AddBankWaypoint(BankArea, 11);
        service.AddBankWaypoint(OtherBankArea, 21);

        service.GetBankWaypoints(BankArea).Should().Equal(11u);
        service.GetBankWaypoints(OtherBankArea).Should().Equal(21u);
    }
}
