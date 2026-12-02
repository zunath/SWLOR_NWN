using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Tests.Core;

namespace SWLOR.Game.Server.Tests.Deployment;

/// <summary>
/// Every hot reload engine scenario keeps its module variables under its own <c>SWLOR_HR*_</c> prefix. Two scenarios that share one
/// would read and clear each other's variables, so no two engine test files may declare the same prefix.
/// </summary>
[TestFixture]
public class HotReloadEngineTestPrefixTests
{
    private static readonly Regex PrefixDeclaration = new("\"(SWLOR_HR[A-Z]+_)\"", RegexOptions.Compiled);

    [Test]
    public void NoTwoEngineTestFilesDeclareTheSameModuleVariablePrefix()
    {
        var root = ClockSeamSources.FindRepositoryRoot();
        var folder = Path.Combine(root, "SWLOR.Game.Server.EngineTests");
        var declared = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                           && !path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
            .SelectMany(path => PrefixDeclaration.Matches(File.ReadAllText(path))
                .Select(match => (Prefix: match.Groups[1].Value, File: Path.GetFileName(path))))
            .Distinct()
            .ToList();

        declared.Should().NotBeEmpty("the hot reload engine tests declare their prefixes");
        var shared = declared.GroupBy(entry => entry.Prefix)
            .Where(group => group.Count() > 1)
            .Select(group => $"{group.Key} in {string.Join(", ", group.Select(entry => entry.File))}")
            .ToList();
        shared.Should().BeEmpty("each hot reload engine test file needs its own SWLOR_HR*_ prefix");
    }
}
