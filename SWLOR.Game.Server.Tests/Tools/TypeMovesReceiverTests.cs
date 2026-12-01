using System.Text;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.TypeMoves;

namespace SWLOR.Game.Server.Tests.Tools;

/// <summary>
/// Runs <c>tools/Refactor/SWLOR.TypeMoves</c> over a small repository in a temporary folder where a type moves into a
/// namespace whose last segment is the simple name of a static class it uses (<c>Combat</c> the class, <c>Domain.Combat</c> the
/// namespace): the receiver of a member call is qualified with the class's full name and the member name is judged against that
/// qualified receiver, so the move is not refused; <c>var</c> is never qualified.
/// </summary>
/// <remarks>The fixture names its own types; the tool's text rewrite never sees this file (the data excludes it).</remarks>
[TestFixture]
public class TypeMovesReceiverTests
{
    private const string Data = """
        {
          "removeUnusedSourceUsings": false,
          "types": [
            { "type": "Rules", "from": "SWLOR.Game.Server.Feature.AbilityDefinition", "to": "SWLOR.Game.Server.Domain.Combat" }
          ],
          "textExcludes": [ "tools/Refactor/DomainOrderTypeMoves.json" ]
        }
        """;

    private const string Project = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n";

    // The static class Combat of Service: inside Domain.Combat its simple name would bind to the namespace.
    private const string CombatSource = "namespace SWLOR.Game.Server.Service\n{\n    public static class Combat\n    {\n"
        + "        public static bool HasRecent(uint target, float seconds) => seconds > 0;\n    }\n}\n";

    private const string RulesSource = "using System.Collections.Generic;\nusing SWLOR.Game.Server.Service;\n\nnamespace SWLOR.Game.Server.Feature.AbilityDefinition\n{\n"
        + "    public static class Rules\n    {\n        public static bool Check(uint member)\n        {\n"
        + "            var window = new List<int>();\n            var recent = member == 0\n                ? window.Count > 0\n                : Combat.HasRecent(member, 5f);\n"
        + "            return recent;\n        }\n    }\n}\n";

    private string _root = null!;

    [SetUp]
    public void CreateRepository()
    {
        _root = Path.Combine(Path.GetTempPath(), "swlor-type-moves-" + Guid.NewGuid().ToString("N")[..8]);
        Write("SWLOR.Game.Server.sln", string.Empty);
        Write("SWLOR.Game.Server/SWLOR.Game.Server.csproj", Project);
        Write("SWLOR.Game.Server/Service/Combat.cs", CombatSource);
        Write("SWLOR.Game.Server/Feature/AbilityDefinition/Rules.cs", RulesSource);
        Write("tools/Refactor/DomainOrderTypeMoves.json", Data);
    }

    [TearDown]
    public void DeleteRepository()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Test]
    public void A_static_class_whose_name_becomes_a_namespace_is_qualified_with_its_member_call_intact()
    {
        var log = new StringWriter();

        Run(RunMode.Apply, log).Should().Be(TypeMoveRunner.Ok, log.ToString());

        var moved = Text("SWLOR.Game.Server/Domain/Combat/Rules.cs");
        moved.Should().Contain("namespace SWLOR.Game.Server.Domain.Combat")
            .And.Contain(": SWLOR.Game.Server.Service.Combat.HasRecent(member, 5f);");
        log.ToString().Should().Contain("Qualified SWLOR.Game.Server/Feature/AbilityDefinition/Rules.cs line 13: SWLOR.Game.Server.Service.Combat");
        Run(RunMode.Check).Should().Be(TypeMoveRunner.Ok, "the check is clean after an apply");
    }

    [Test]
    public void The_var_keyword_is_never_qualified()
    {
        var log = new StringWriter();

        Run(RunMode.Apply, log).Should().Be(TypeMoveRunner.Ok, log.ToString());

        var moved = Text("SWLOR.Game.Server/Domain/Combat/Rules.cs");
        moved.Should().Contain("var window = new List<int>();").And.Contain("var recent = member == 0")
            .And.NotContain(".var ");
        log.ToString().Should().NotContain(".var ");
    }

    [Test]
    public void A_declared_type_named_var_is_compared_like_any_name()
    {
        // A type named var in Service wins over the keyword; inside Domain.Combat a second type named var of that namespace would
        // win over the one imported from Service, so the moved file's var must be written qualified to keep meaning the first.
        Write("SWLOR.Game.Server/Service/var.cs", "namespace SWLOR.Game.Server.Service\n{\n    public class var\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/Combat/var.cs", "namespace SWLOR.Game.Server.Domain.Combat\n{\n    public class var\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/AbilityDefinition/Rules.cs",
            "using SWLOR.Game.Server.Service;\n\nnamespace SWLOR.Game.Server.Feature.AbilityDefinition\n{\n"
            + "    public static class Rules\n    {\n        public static object Make()\n        {\n"
            + "            var item = new var();\n            return item;\n        }\n    }\n}\n");
        var log = new StringWriter();

        Run(RunMode.Apply, log).Should().Be(TypeMoveRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Domain/Combat/Rules.cs").Should()
            .Contain("SWLOR.Game.Server.Service.var item = new SWLOR.Game.Server.Service.var();");
        Run(RunMode.Check).Should().Be(TypeMoveRunner.Ok, "the check is clean after an apply");
    }

    private int Run(RunMode mode, TextWriter? log = null) =>
        TypeMoveRunner.Run(new RunOptions(mode, _root, Full("tools/Refactor/DomainOrderTypeMoves.json")), log ?? TextWriter.Null);

    private string Full(string relativePath) => Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    private string Text(string relativePath) => File.ReadAllText(Full(relativePath), Encoding.Latin1);

    private void Write(string relativePath, string content)
    {
        var path = Full(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(false));
    }
}
