using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// TakeGoldFromCreature takes nothing when the module runs it. Conversation responses and NUI events run with
/// the module as OBJECT_SELF, so every payment must be run by the paying creature: AssignCommand(player, () =>
/// TakeGoldFromCreature(amount, player, true)). The CreditCharge engine filter checks the credits in the engine.
/// </summary>
public class CreditChargeContextTests
{
    /// <summary>
    /// Calls that are not player payments, keyed by file and method.
    /// </summary>
    private static readonly Dictionary<string, string> NotPayments = new()
    {
        // Clears the gold a new character brings from character creation.
        ["Feature/PlayerInitialization.cs:ClearInventory"] = "new-character setup",
        // Strips the gold from the plot-flagged pilot clone left sitting in the ship.
        ["Domain/Space/SpacePilotAppearanceService.cs:ClonePlayerAndSit"] = "pilot clone",
        // Moves a dying NPC's gold to its corpse container.
        ["Domain/Items/LootService.cs:ProcessCorpse"] = "NPC corpse",
        // The flights terminal ticket purchase is guarded by ShuttleTicketChargeTests.
        ["Domain/World/ShuttleTicketService.cs:TryPurchaseTicket"] = "shuttle ticket",
    };

    [Test]
    public void EveryPaymentIsTakenByThePayingCreature()
    {
        var root = Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server");
        var unguarded = new List<string>();
        var payments = 0;

        foreach (var path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (relative.StartsWith("bin/") || relative.StartsWith("obj/"))
                continue;

            var source = File.ReadAllText(path);
            if (!source.Contains("TakeGoldFromCreature"))
                continue;

            var takes = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Where(invocation => invocation.Expression.ToString() == "TakeGoldFromCreature");

            foreach (var take in takes)
            {
                var method = take.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText ?? "?";
                if (NotPayments.ContainsKey($"{relative}:{method}"))
                    continue;

                payments++;
                var payer = take.ArgumentList.Arguments.Count > 1 ? take.ArgumentList.Arguments[1].ToString() : string.Empty;
                var runByPayer = take.Ancestors().OfType<InvocationExpressionSyntax>()
                    .Any(invocation => invocation.Expression.ToString() == "AssignCommand" &&
                                       invocation.ArgumentList.Arguments.Count > 0 &&
                                       invocation.ArgumentList.Arguments[0].ToString() == payer);
                if (!runByPayer)
                {
                    var line = take.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    unguarded.Add($"{relative}:{line} ({method})");
                }
            }
        }

        payments.Should().BeGreaterThan(10, "the scan finds the server's credit payments");
        string.Join("; ", unguarded).Should().BeEmpty("TakeGoldFromCreature takes nothing when the module runs it");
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
