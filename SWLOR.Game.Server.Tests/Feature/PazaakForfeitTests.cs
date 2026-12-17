using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// Exercises the production modal callback and forfeit guard without an NWN client.
/// </summary>
public class PazaakForfeitTests
{
    private Type _harness = null!;

    [OneTimeSetUp]
    public void CompileProductionForfeit()
    {
        var onClickForfeit = ReadMethod("Feature/GuiDefinition/ViewModel/PazaakViewModel.cs", "OnClickForfeit");
        var forfeit = ReadMethod("Service/PazaakService/Pazaak.cs", "Forfeit");
        var source = $$"""
            using System;

            public class PazaakMatch
            {
                public bool IsFinished { get; private set; }
                public void Forfeit(int seat) => IsFinished = true;
            }

            public static class Pazaak
            {
                public static PazaakMatch Current;
                public static PazaakMatch GetMatch(uint player) => Current;
                private static int GetSeatIndex(PazaakMatch match, uint player) => 0;
                private static void AnnounceMatchEnd(PazaakMatch match) { }
                private static void RefreshWindows(PazaakMatch match) { }

                {{forfeit}}
            }

            public class ViewModel
            {
                private uint Player = 1;
                private bool _isModalOpen;
                public Action Confirm;
                private void ShowModal(string text, Action confirm) => Confirm = confirm;

                {{onClickForfeit}}
            }

            public static class Harness
            {
                public static bool Run(bool replaceMatch)
                {
                    var first = new PazaakMatch();
                    Pazaak.Current = first;
                    var model = new ViewModel();
                    model.OnClickForfeit()();
                    if (replaceMatch)
                    {
                        first.Forfeit(1);
                        Pazaak.Current = new PazaakMatch();
                    }
                    model.Confirm();
                    return Pazaak.Current.IsFinished;
                }
            }
            """;
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        var references = paths.Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("PazaakForfeitHarness", [CSharpSyntaxTree.ParseText(source)],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        result.Success.Should().BeTrue(string.Join(Environment.NewLine, result.Diagnostics));
        _harness = Assembly.Load(stream.ToArray()).GetType("Harness")!;
    }

    [TestCase(false, true, TestName = "CurrentMatchConfirmationForfeits")]
    [TestCase(true, false, TestName = "OldConfirmationCannotForfeitNewMatch")]
    public void ConfirmationOnlyForfeitsOriginalMatch(bool replaceMatch, bool expectedFinished)
    {
        var finished = (bool)_harness.GetMethod("Run")!.Invoke(null, [replaceMatch])!;
        finished.Should().Be(expectedFinished);
    }

    private static string ReadMethod(string path, string name)
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        var root = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(directory!.FullName,
            "SWLOR.Game.Server", path))).GetRoot();
        return root.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(method => method.Identifier.ValueText == name)
            .ToFullString();
    }
}
