using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Core;

/// <summary>
/// Reads <c>tools/Refactor/ClockSeamFiles.txt</c> (the files <c>Apply-ClockSeam.ps1</c> owns) and finds direct reads of
/// the system clock in C# source.
/// </summary>
public static class ClockSeamSources
{
    // What the game project's implicit usings import, so a listed file binds the same way it does in the build.
    private const string ImplicitUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    private static readonly Lazy<MetadataReference[]> References = new(() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToArray());

    public static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        Assert.That(directory, Is.Not.Null, "SWLOR.Game.Server.sln was not found above the test directory.");
        return directory!.FullName;
    }

    public static string ManifestPath(string repositoryRoot) =>
        Path.Combine(repositoryRoot, "tools", "Refactor", "ClockSeamFiles.txt");

    /// <summary>The manifest entries, as written (relative to <c>SWLOR.Game.Server/</c>), without their comments.</summary>
    public static IReadOnlyList<string> ReadEntries(string repositoryRoot) =>
        ReadManifest(repositoryRoot).Select(entry => entry.Path).ToList();

    /// <summary>
    /// The manifest entries and whether each is marked <c># master-only</c>: a file the branch deleted (a removed facade)
    /// that master still has, so the parity copy rewrites master's version but the branch need not have it.
    /// </summary>
    public static IReadOnlyList<(string Path, bool MasterOnly)> ReadManifest(string repositoryRoot) =>
        File.ReadAllLines(ManifestPath(repositoryRoot))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line =>
            {
                var comment = line.IndexOf(" #", StringComparison.Ordinal);
                return comment < 0
                    ? (line, false)
                    : (line[..comment].TrimEnd(), line[(comment + 2)..].Trim().StartsWith("master-only", StringComparison.Ordinal));
            })
            .ToList();

    /// <summary>
    /// Every file the manifest lists, expanding <c>folder/**</c> to the .cs files under it. Every entry must exist,
    /// except a master-only one, which is listed only while the branch still has it.
    /// </summary>
    public static IReadOnlyList<string> ListFiles(string repositoryRoot)
    {
        var serverRoot = Path.Combine(repositoryRoot, "SWLOR.Game.Server");
        var files = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (entry, masterOnly) in ReadManifest(repositoryRoot))
        {
            if (entry.EndsWith("/**", StringComparison.Ordinal))
            {
                var folder = Path.Combine(serverRoot, entry[..^3]);
                if (masterOnly && !Directory.Exists(folder))
                    continue;
                Directory.Exists(folder).Should().BeTrue($"manifest folder {entry} must exist");
                foreach (var file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
                    files.Add(file);
            }
            else
            {
                var file = Path.Combine(serverRoot, entry);
                if (masterOnly && !File.Exists(file))
                    continue;
                File.Exists(file).Should().BeTrue($"manifest file {entry} must exist");
                files.Add(file);
            }
        }

        return files.ToList();
    }

    /// <summary>
    /// Whether the code of a source reads time: a <c>UtcNow</c> or <c>TickCount64</c> name, through <c>Clock</c> or directly.
    /// Comments and string contents are not code.
    /// </summary>
    public static bool ReadsTime(string source) =>
        CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<SimpleNameSyntax>()
            .Any(name => name.Identifier.ValueText is "UtcNow" or "TickCount64");

    /// <summary>
    /// The direct reads of <c>DateTime.UtcNow</c> and <c>Environment.TickCount64</c> in the source, by line. The source is
    /// bound against the framework, so aliases (<c>using UtcClock = System.DateTime;</c>, <c>using Sys = global::System;</c>),
    /// <c>using static</c> and any spelling of the type are all resolved; comments and string contents are ignored.
    /// </summary>
    public static IReadOnlyList<(int Line, string Text)> FindDirectReads(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var compilation = CSharpCompilation.Create(
            "ClockSeamGuard",
            new[] { tree, CSharpSyntaxTree.ParseText(ImplicitUsings) },
            References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var model = compilation.GetSemanticModel(tree);

        var reads = new List<(int, string)>();
        foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var member = name.Identifier.ValueText;
            if (member != "UtcNow" && member != "TickCount64")
                continue;

            if (model.GetSymbolInfo(name).Symbol is not IPropertySymbol property)
                continue;

            var owner = property.ContainingType?.ToDisplayString();
            if ((member == "UtcNow" && owner == "System.DateTime") || (member == "TickCount64" && owner == "System.Environment"))
            {
                SyntaxNode expression = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;
                reads.Add((expression.GetLocation().GetLineSpan().StartLinePosition.Line + 1, expression.WithoutTrivia().ToString()));
            }
        }

        return reads.OrderBy(read => read.Item1).ToList();
    }
}
