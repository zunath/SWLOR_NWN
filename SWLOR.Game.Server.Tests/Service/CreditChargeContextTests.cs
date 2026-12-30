using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// TakeGoldFromCreature takes nothing when the module runs it. Conversation responses and NUI events run with
/// the module as OBJECT_SELF, so every payment must be run by the paying creature: AssignCommand(player, () =>
/// TakeGoldFromCreature(amount, player, true)), directly or through a helper only ever called that way. The
/// CreditCharge engine filter checks the credits in the engine.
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
        ["Service/Space.cs:ClonePlayerAndSit"] = "pilot clone",
        // Moves a dying NPC's gold to its corpse container.
        ["Service/Loot.cs:ProcessCorpse"] = "NPC corpse",
        // Strips the gold from the crew console copy left sitting at a ship station.
        ["Service/SpaceCrewStations.cs:CreateCrewCopy"] = "crew copy",
    };

    [Test]
    public void EveryPaymentIsTakenByThePayingCreature()
    {
        var root = Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server");
        var trees = new Dictionary<string, SyntaxNode>();
        foreach (var path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (relative.StartsWith("bin/") || relative.StartsWith("obj/"))
                continue;

            trees[relative] = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot();
        }

        var calls = trees.Values.SelectMany(tree => tree.DescendantNodes().OfType<InvocationExpressionSyntax>()).ToArray();
        var unguarded = new List<string>();
        var payments = 0;

        foreach (var (relative, tree) in trees)
        {
            var takes = tree.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Where(invocation => invocation.Expression.ToString() == "TakeGoldFromCreature");

            foreach (var take in takes)
            {
                var method = take.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText ?? "?";
                if (NotPayments.ContainsKey($"{relative}:{method}"))
                    continue;

                payments++;
                var payer = take.ArgumentList.Arguments.Count > 1 ? take.ArgumentList.Arguments[1].ToString() : string.Empty;
                if (!IsRunByCaller(take, payer, calls, new HashSet<string>()))
                {
                    var line = take.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    unguarded.Add($"{relative}:{line} ({method})");
                }
            }
        }

        payments.Should().BeGreaterThan(10, "the scan finds the server's credit payments");
        string.Join("; ", unguarded).Should().BeEmpty("TakeGoldFromCreature takes nothing when the module runs it");
    }

    /// <summary>
    /// True when the call sits in AssignCommand(creature, ...) with the creature it names, or in a helper whose every call in
    /// the server is itself run that way (a payment helper such as CreditPayments.TryTakeSaved, run from a step queued on the payer).
    /// </summary>
    private static bool IsRunByCaller(InvocationExpressionSyntax call, string creature, IReadOnlyList<InvocationExpressionSyntax> calls, HashSet<string> seen)
    {
        if (call.Ancestors().OfType<InvocationExpressionSyntax>().Any(invocation =>
                invocation.Expression.ToString() == "AssignCommand" &&
                invocation.ArgumentList.Arguments.Count > 0 &&
                invocation.ArgumentList.Arguments[0].ToString() == creature))
            return true;

        var helper = call.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        if (helper == null)
            return false;

        var parameter = helper.ParameterList.Parameters.Select(p => p.Identifier.ValueText).ToList().IndexOf(creature);
        var name = helper.Identifier.ValueText;
        if (parameter < 0 || !seen.Add(name))
            return false;

        var callers = calls.Where(invocation => CalledName(invocation) == name &&
                                                invocation.ArgumentList.Arguments.Count == helper.ParameterList.Parameters.Count).ToArray();
        return callers.Length > 0 && callers.All(caller =>
            IsRunByCaller(caller, caller.ArgumentList.Arguments[parameter].ToString(), calls, new HashSet<string>(seen)));
    }

    private static string CalledName(InvocationExpressionSyntax invocation) => invocation.Expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        _ => string.Empty
    };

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
