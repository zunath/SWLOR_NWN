using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Feature.MigrationDefinition.ServerMigration;
using SWLOR.Game.Server.Service.ShuttleService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The flights terminal buys tickets from its conversation window, whose callbacks run with the module as
/// OBJECT_SELF. TakeGoldFromCreature does nothing there, so the fare must be taken by the player itself.
/// The ShuttleTicket engine filter checks the credits in the engine.
/// </summary>
public class ShuttleTicketChargeTests
{
    [Test]
    public void TicketPurchaseTakesTheFareAsThePlayer()
    {
        var root = FindRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(root.FullName, "SWLOR.Game.Server", "Service", "Shuttle.cs"));
        var purchase = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Single(method => method.Identifier.ValueText == "TryPurchaseTicket");

        var takes = purchase.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(invocation => invocation.Expression.ToString() == "TakeGoldFromCreature")
            .ToList();

        takes.Should().ContainSingle("the purchase takes the fare plus tax once");
        var take = takes[0];
        take.ArgumentList.Arguments.Select(argument => argument.ToString())
            .Should().Equal("price", "player", "true");

        var assign = take.Ancestors().OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(invocation => invocation.Expression.ToString() == "AssignCommand");
        assign.Should().NotBeNull("TakeGoldFromCreature only removes credits when a creature runs it");
        assign!.ArgumentList.Arguments[0].ToString().Should().Be("player");
    }

    [Test]
    public void Migration32_ClearsTheUnpaidFareOnASavedTicket()
    {
        var ride = new ShuttleRide("passenger")
        {
            Status = ShuttleRideStatus.Ticketed, Origin = PlanetType.Viscara, Destination = PlanetType.MonCala, FarePaid = 245, TaxPaid = 12
        };

        _32_NextReleaseServerMigration.ClearUnpaidTicketFare(ride).Should().BeTrue();
        ride.FarePaid.Should().Be(0);
        ride.TaxPaid.Should().Be(0);
        ride.Status.Should().Be(ShuttleRideStatus.Ticketed, "the ticket stays valid");
        ride.Destination.Should().Be(PlanetType.MonCala);
        _32_NextReleaseServerMigration.ClearUnpaidTicketFare(ride).Should().BeFalse("a second run changes nothing");
    }

    [Test]
    public void Migration32_LeavesRidesInTheAirAlone()
    {
        var ride = new ShuttleRide("passenger")
        {
            Status = ShuttleRideStatus.InTransit, Origin = PlanetType.Viscara, Destination = PlanetType.MonCala, FarePaid = 245, TaxPaid = 12
        };

        _32_NextReleaseServerMigration.ClearUnpaidTicketFare(ride).Should().BeFalse("only an unboarded ticket can be refunded");
        ride.FarePaid.Should().Be(245);
        ride.TaxPaid.Should().Be(12);
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")) &&
                Directory.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server")))
            {
                return directory;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the SWLOR_NWN repository root.");
    }
}
