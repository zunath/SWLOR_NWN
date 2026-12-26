using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A terminal's NUI event runs as the module. A queued debit could execute after the character
/// snapshot, and a direct TakeGoldFromCreature would silently fail in this context.
/// The ShuttleTicket engine filter also checks the actual balance change.
/// </summary>
public class ShuttleTicketChargeTests
{
    [Test]
    public void ShuttleChangesThePlayersBalanceSynchronously()
    {
        var root = FindRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(root.FullName, "SWLOR.Game.Server", "Service", "Shuttle.cs"));
        var methods = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .ToLookup(method => method.Identifier.ValueText);

        foreach (var name in new[] { "TryPurchaseTicket", "RefundTicket", "TryPay" })
        {
            var calls = methods[name].Single().DescendantNodes().OfType<InvocationExpressionSyntax>().ToList();
            calls.Select(call => call.Expression.ToString()).Should().NotIntersectWith(
                new[] { "AssignCommand", "DelayCommand", "TakeGoldFromCreature", "GiveGoldToCreature" });
            if (name != "TryPay")
            {
                calls.Count(call => call.Expression.ToString() == "TryPay").Should().Be(1);
                continue;
            }

            var start = calls.Single(call => call.Expression.ToString() == "ShuttlePayment.Start");
            var setter = start.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Single(call => call.Expression.ToString() == "CreaturePlugin.SetGold");
            setter.ArgumentList.Arguments.Select(arg => arg.ToString()).Should().Equal("player", "amount");
        }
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
