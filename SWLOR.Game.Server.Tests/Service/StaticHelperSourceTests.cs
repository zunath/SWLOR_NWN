using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The reader of the static helpers (<see cref="StaticHelperSource"/>, <see cref="StaticHelperReader"/>): a member is found in each
/// of its possible homes, each receiver the moves change is dropped, a needle that matches nothing fails with a message that names
/// the file, and a member found in two homes is reported, on small folders built for the test.
/// </summary>
public class StaticHelperSourceTests
{
    private const string Old = "Domain/Combat/Scaling.cs";
    private const string Service = "Domain/Combat/ScalingService.cs";
    private const string Host = "Domain/Combat/AbilityService.cs";

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> ScalingHomes =
        new Dictionary<string, IReadOnlyList<string>> { ["Scaling.cs"] = [Old, Service, Host] };

    private string _root = null!;

    [SetUp]
    public void CreateRepository()
    {
        _root = Path.Combine(Path.GetTempPath(), "static-helper-source-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "SWLOR.Game.Server"));
    }

    [TearDown]
    public void DeleteRepository() => Directory.Delete(_root, recursive: true);

    [Test]
    public void AMemberIsFoundInTheOldFile()
    {
        Write(Old, "static class Scaling { public static int Scale(int x) { return x * 2; } }");

        var reader = new StaticHelperReader(_root, ScalingHomes);

        reader.Member("Scaling.cs", "Scale").Should().Be("public static int Scale(int x) { return x * 2; }");
        reader.HomeOf("Scaling.cs", "Scale").Should().Be(Old);
    }

    [Test]
    public void AMemberIsFoundInTheService()
    {
        Write(Service, "class ScalingService { public int Scale(int x) { return x * 2; } }");

        var reader = new StaticHelperReader(_root, ScalingHomes);

        reader.Member("Scaling.cs", "Scale").Should().Contain("return x * 2;");
        reader.HomeOf("Scaling.cs", "Scale").Should().Be(Service);
    }

    [Test]
    public void AMemberIsFoundInTheFoldHost()
    {
        Write(Host, "class AbilityService { public void Scale(int x) { var y = x; } }");

        var reader = new StaticHelperReader(_root, ScalingHomes);

        reader.Member("Scaling.cs", "Scale").Should().Contain("var y = x;");
        reader.HomeOf("Scaling.cs", "Scale").Should().Be(Host);
    }

    [Test]
    public void AFieldAndAPropertyAreMembers()
    {
        Write(Old, "static class Scaling { public const int Cap = 5; public static int Limit { get; } = 3; }");

        var reader = new StaticHelperReader(_root, ScalingHomes);

        reader.Member("Scaling.cs", "Cap").Should().Contain("Cap = 5");
        reader.Member("Scaling.cs", "Limit").Should().Contain("Limit { get; }");
    }

    [Test]
    public void AMemberThatMovedReadsTheSameInTheOldFileAndInTheService()
    {
        Write(Old, "static class Scaling { public static int Scale(int x) { return Stat.GetFoo(x); } }");
        var before = new StaticHelperReader(_root, ScalingHomes, ["Stat"]).Read("Scaling.cs");

        File.Delete(FullPath(Old));
        Write(Service, "class ScalingService { public int Scale(int x) { return _stat.GetFoo(x); } }");
        var after = new StaticHelperReader(_root, ScalingHomes, ["Stat"]).Read("Scaling.cs");

        before.Should().Contain("return GetFoo(x);");
        after.Should().Contain("return GetFoo(x);");
    }

    [Test]
    public void ANeedleMatchesTheCallBeforeAndAfterAMove()
    {
        Write(Old, "static class Scaling { static void Run() { WeaponDamageService.GetDamageType(weapon); } }");
        var before = new StaticHelperReader(_root, ScalingHomes, ["WeaponDamage"]).Read("Scaling.cs");

        File.Delete(FullPath(Old));
        Write(Service, "class ScalingService { void Run() { _weaponDamage.GetDamageType(weapon); } }");
        var after = new StaticHelperReader(_root, ScalingHomes, ["WeaponDamage"]).Read("Scaling.cs");

        before.Should().Contain("GetDamageType(weapon);");
        after.Should().Contain("GetDamageType(weapon);");
    }

    [Test]
    public void AMemberFoundInTwoHomesIsReportedWithBoth()
    {
        Write(Old, "static class Scaling { public static int Scale(int x) { return x; } }");
        Write(Service, "class ScalingService { public int Scale(int x) { return x; } }");

        var reader = new StaticHelperReader(_root, ScalingHomes);

        var read = () => reader.Member("Scaling.cs", "Scale");
        read.Should().Throw<InvalidOperationException>()
            .WithMessage("*Scale is declared in more than one home of Scaling.cs*" + Old + "*" + Service + "*");
    }

    [Test]
    public void OverloadsInOneHomeReadTogether()
    {
        Write(Old, "static class Scaling { public static int Scale(int x) { return x; } public static int Scale(int x, int y) { return y; } }");

        var reader = new StaticHelperReader(_root, ScalingHomes);

        reader.Member("Scaling.cs", "Scale").Should().Contain("int x)").And.Contain("int x, int y)");
    }

    [Test]
    public void AMissingMemberIsAnErrorThatNamesTheFileAndTheHomesRead()
    {
        Write(Old, "static class Scaling { }");

        var reader = new StaticHelperReader(_root, ScalingHomes);

        var read = () => reader.Member("Scaling.cs", "Scale");
        read.Should().Throw<InvalidOperationException>().WithMessage("No home of Scaling.cs declares Scale*" + Old + "*");
    }

    [Test]
    public void ANeedleThatMatchesNothingFailsWithTheFileAndTheNeedle()
    {
        Write(Old, "static class Scaling { static int Scale(int x) { return x; } }");

        var reader = new StaticHelperReader(_root, ScalingHomes);

        reader.Require("Scaling.cs", "int Scale(int x)").Should().Contain("return x;");
        var require = () => reader.Require("Scaling.cs", "int Scale(int x)", "return x + 1;");
        require.Should().Throw<InvalidOperationException>()
            .WithMessage("The needle \"return x + 1;\" matches nothing in Scaling.cs; homes read: " + Old + ".");
    }

    [Test]
    public void AnUnlistedFileIsAnErrorThatSaysWhereToAddIt()
    {
        var reader = new StaticHelperReader(_root, ScalingHomes);

        var read = () => reader.Read("Other.cs");
        read.Should().Throw<ArgumentException>().WithMessage("Other.cs is not a file the static helpers started in*");
    }

    [Test]
    public void AHomeThatDoesNotExistIsSkipped()
    {
        Write(Service, "class ScalingService { public int Scale(int x) { return x; } }");

        var reader = new StaticHelperReader(_root, ScalingHomes);

        reader.PathsOf("Scaling.cs").Should().Equal(FullPath(Service));
        reader.Read("Scaling.cs").Should().Contain("class ScalingService");
    }

    [Test]
    public void TheHomesReadOnceInOrderAndRepeatsAreDropped()
    {
        Write(Old, "class A { }");
        Write(Service, "class B { }");
        Write(Host, "class C { }");

        var reader = new StaticHelperReader(_root, ScalingHomes);

        reader.PathsOf("Scaling.cs", "Scaling.cs").Should().Equal(FullPath(Old), FullPath(Service), FullPath(Host));
        reader.Read("Scaling.cs").IndexOf("class A", StringComparison.Ordinal)
            .Should().BeLessThan(reader.Read("Scaling.cs").IndexOf("class C", StringComparison.Ordinal));
    }

    [TestCase("WeaponDamage.GetFoo(x);", "GetFoo(x);")]
    [TestCase("GameServices.WeaponDamage.GetFoo(x);", "GetFoo(x);")]
    [TestCase("WeaponDamageService.GetFoo(x);", "GetFoo(x);")]
    [TestCase("_weaponDamage.GetFoo(x);", "GetFoo(x);")]
    [TestCase("_aiTarget.GetFoo(x);", "GetFoo(x);")]
    [TestCase("_aITarget.GetFoo(x);", "GetFoo(x);")]
    [TestCase("AITarget.GetFoo(x);", "GetFoo(x);")]
    [TestCase("AITargetService.GetFoo(x);", "GetFoo(x);")]
    [TestCase("_dmActions.GetFoo(x);", "GetFoo(x);")]
    [TestCase("var y = requirement.RequiredRank;", "var y = RequiredRank;")]
    [TestCase("var state = detail.GetState(1);", "var state = GetState(1);")]
    [TestCase("var y = a + WeaponDamage.Max;", "var y = a + Max;")]
    public void EachReceiverTheMovesChangeIsDropped(string text, string expected)
    {
        var reader = new StaticHelperReader(_root, ScalingHomes, ["WeaponDamage", "AITarget", "DMActions"]);

        reader.Normalise("class X { void Run() { " + text + " } }").Should().Be("class X { void Run() { " + expected + " } }");
    }

    [Test]
    public void EveryKeyOfTheTableIsAReceiverWithoutBeingListedTwice()
    {
        Write(Old, "class X { void Run() { Scaling.Scale(1); ScalingService.Scale(1); _scaling.Scale(1); } }");

        var text = new StaticHelperReader(_root, ScalingHomes).Read("Scaling.cs");

        text.Should().Contain("{ Scale(1); Scale(1); Scale(1); }");
    }

    [TestCase("class X { void Run() { var s = \"WeaponDamage.GetFoo(x)\"; } }")]
    [TestCase("class X { void Run() { var c = 'W'; /* WeaponDamage.GetFoo(x) */ } }")]
    [TestCase("class X { void Run() { // WeaponDamage.GetFoo(x)\n } }")]
    [TestCase("class X { void Run() { var s = $\"{y} WeaponDamage.GetFoo(x)\"; } }")]
    [TestCase("class X { void Run() { var s = \"\"\"WeaponDamage.GetFoo(x)\"\"\"; } }")]
    [TestCase("class X { void Run() { Other.WeaponDamage.GetFoo(x); } }")]
    [TestCase("class X { void Run() { xWeaponDamage.GetFoo(x); } }")]
    [TestCase("class X { void Run() { WeaponDamageRules.GetFoo(x); } }")]
    [TestCase("class X { void Run() { attacker.requirement.GetFoo(x); } }")]
    [TestCase("class X { void Run() { var f = \"WeaponDamage.cs\"; } }")]
    public void TextThatIsNotACallOnAReceiverStaysAsItIs(string text)
    {
        var reader = new StaticHelperReader(_root, ScalingHomes, ["WeaponDamage"]);

        reader.Normalise(text).Should().Be(text);
    }

    [Test]
    public void AFileNameKeepsItsExtension()
    {
        var reader = new StaticHelperReader(_root, ScalingHomes, ["WeaponDamage"]);

        reader.Normalise("var path = Path.Combine(WeaponDamage.cs);").Should().Be("var path = Path.Combine(WeaponDamage.cs);");
    }

    [Test]
    public void ReadRawKeepsTheReceiversForAHarnessThatSuppliesThem()
    {
        Write(Old, "static class Scaling { static int Scale(int x) { return Stat.GetFoo(x); } }");

        var reader = new StaticHelperReader(_root, ScalingHomes, ["Stat"]);

        reader.ReadRaw("Scaling.cs").Should().Contain("Stat.GetFoo(x)");
        reader.Read("Scaling.cs").Should().Contain("return GetFoo(x);").And.NotContain("Stat.GetFoo");
    }

    [Test]
    public void NodesOfReadsEveryHomeWithTheReceiversDropped()
    {
        Write(Old, "static class Scaling { static int A() { return Stat.GetFoo(1); } }");
        Write(Service, "class ScalingService { int B() { return _stat.GetFoo(2); } }");

        var reader = new StaticHelperReader(_root, ScalingHomes, ["Stat"]);

        reader.NodesOf<MethodDeclarationSyntax>("Scaling.cs").Select(method => method.Identifier.ValueText)
            .Should().Equal("A", "B");
        reader.NodesOf<MethodDeclarationSyntax>("Scaling.cs").Select(method => method.Body!.ToString())
            .Should().OnlyContain(body => body.Contains("GetFoo(") && !body.Contains("Stat.") && !body.Contains("_stat."));
    }

    [TestCase("public static int Foo(uint x)", "int Foo(uint x)")]
    [TestCase("private static void Foo()", "void Foo()")]
    [TestCase("internal sealed class Foo", "class Foo")]
    [TestCase("int Foo()", "int Foo()")]
    [TestCase("public const int Foo = 1;", "const int Foo = 1;")]
    public void ADeclarationNeedleLosesItsModifiers(string declaration, string expected) =>
        StaticHelperSource.WithoutModifiers(declaration).Should().Be(expected);

    [Test]
    public void EveryFileOfTheTableHasAHomeThatExists()
    {
        foreach (var (file, homes) in StaticHelperSource.Homes)
        {
            file.Should().EndWith(".cs");
            StaticHelperSource.PathsOf(file).Should().NotBeEmpty($"{file} lists a home that exists: {string.Join(", ", homes)}");
        }
    }

    [Test]
    public void TheFirstHomeOfEachFileIsTheFileItself()
    {
        foreach (var (file, homes) in StaticHelperSource.Homes)
            Path.GetFileName(homes[0]).Should().Be(file, $"the table starts with the file {file} as it is today");
    }

    [Test]
    public void TheRealSourceReadsAFileOfTheTableWithItsReceiversDropped()
    {
        StaticHelperSource.Read("QuestDetail.cs").Should().Contain("RefreshVisibilityForPlayer(player);")
            .And.NotContain("QuestEncounter.RefreshVisibilityForPlayer");
        StaticHelperSource.ReadRaw("QuestDetail.cs").Should().Contain("_questEncounter.RefreshVisibilityForPlayer(player);");
        StaticHelperSource.Member("AITarget.cs", "SelfCenteredHostileArea").Should().Contain("CountHostilesNearTarget(");
        StaticHelperSource.HomeOf("AITarget.cs", "SelfCenteredHostileArea").Should().Be("Domain/Creatures/AITargetService.cs");
    }

    private string FullPath(string relative) => Path.GetFullPath(Path.Combine(_root, "SWLOR.Game.Server", relative));

    private void Write(string relative, string text)
    {
        var path = FullPath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
