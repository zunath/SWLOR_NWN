using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The flights terminal buys tickets from its conversation window, whose callbacks run with the module as
/// OBJECT_SELF. TakeGoldFromCreature does nothing there, so the purchase is queued on the player, and the queued
/// step takes the fare plus tax as a saved payment (CreditPayments.TryTakeSaved, run by the paying creature per
/// CreditChargeContextTests). The ShuttleTicket engine filter checks the credits in the engine.
/// </summary>
public class ShuttleTicketChargeTests
{
    [Test]
    public void TicketPurchaseTakesTheFareAsThePlayer()
    {
        var root = FindRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(root.FullName, "SWLOR.Game.Server", "Service", "Shuttle.cs"));
        var methods = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes()
            .OfType<MethodDeclarationSyntax>().ToList();

        var purchase = methods.Single(method => method.Identifier.ValueText == "TryPurchaseTicket" &&
                                                method.ParameterList.Parameters[1].Type!.ToString() == "ShuttleRoute");
        var queued = purchase.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(invocation => invocation.Expression.ToString() == "CompleteTicketPurchase")
            .ToList();
        queued.Should().ContainSingle("the purchase is completed once");
        var assign = queued[0].Ancestors().OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(invocation => invocation.Expression.ToString() == "AssignCommand");
        assign.Should().NotBeNull("TakeGoldFromCreature only removes credits when a creature runs it");
        assign!.ArgumentList.Arguments[0].ToString().Should().Be("player");

        var complete = methods.Single(method => method.Identifier.ValueText == "CompleteTicketPurchase");
        var invocations = complete.DescendantNodes().OfType<InvocationExpressionSyntax>().ToList();
        invocations.Should().NotContain(invocation => invocation.Expression.ToString() == "TakeGoldFromCreature",
            "the fare is taken as a saved payment");
        invocations.Where(invocation => invocation.Expression.ToString() == "CreditPayments.TryTakeSaved")
            .Should().ContainSingle("the purchase takes the fare plus tax once")
            .Which.ArgumentList.Arguments[0].ToString().Should().Be("player");
        invocations.Single(invocation => invocation.Expression.ToString() == "CreditPayments.NewMark")
            .ArgumentList.Arguments.Select(argument => argument.ToString())
            .Should().Equal("CreditPaymentKind.ShuttleTicket", "ride.Id", "fare + tax");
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
