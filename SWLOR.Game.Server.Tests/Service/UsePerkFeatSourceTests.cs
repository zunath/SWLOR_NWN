using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The reader of the <c>UsePerkFeat</c> code (<see cref="UsePerkFeatSource"/>, <see cref="UsePerkFeatReader"/>): a member is found in
/// each of its possible homes, each receiver the split changes is dropped, a needle that matches nothing fails with a message that
/// names it, and the table holds a key for every member of the real file, on small folders built for the test.
/// </summary>
public class UsePerkFeatSourceTests
{
    private const string Content = "Feature/UsePerkFeat.cs";
    private const string Steps = "Domain/Abilities/AbilityActivationStepsService.cs";
    private const string Start = "Domain/Abilities/AbilityCastStartService.cs";
    private const string Impact = "Domain/Abilities/AbilityCastImpactService.cs";

    private static readonly string[] Receivers = ["Stealth", "AbilityImpactState", "AbilityActivationSteps", "AIAttackResume", "UsePerkFeat"];

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Homes =
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["Scale"] = [Content, Steps],
            ["Cast"] = [Content, Start],
            ["Finish"] = [Content, Start, Impact + "#FinishImpact"],
            ["Pick"] = [Content]
        };

    private string _root = null!;

    [SetUp]
    public void CreateRepository()
    {
        _root = Path.Combine(Path.GetTempPath(), "use-perk-feat-source-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "SWLOR.Game.Server"));
    }

    [TearDown]
    public void DeleteRepository() => Directory.Delete(_root, recursive: true);

    [Test]
    public void AMemberIsFoundInTheFileItIsDeclaredInToday()
    {
        Write(Content, "static class UsePerkFeat { public static int Scale(int x) { return x * 2; } }");

        var reader = Reader();

        reader.Member("Scale").Should().Be("public static int Scale(int x) { return x * 2; }");
        reader.HomeOf("Scale").Should().Be(Content);
    }

    [Test]
    public void AMemberIsFoundInThePartItMovedTo()
    {
        Write(Steps, "class AbilityActivationStepsService { public int Scale(int x) { return x * 2; } }");

        var reader = Reader();

        reader.Member("Scale").Should().Contain("return x * 2;");
        reader.HomeOf("Scale").Should().Be(Steps);
    }

    [Test]
    public void ALocalFunctionOfTheCastIsFoundByItsNameInTheFileAndAsAMethodOfAPart()
    {
        Write(Content, "static class UsePerkFeat { static void Run() { void Cast(int x) { var y = x; } } }");
        var before = Reader().Member("Cast");

        File.Delete(FullPath(Content));
        Write(Start, "class AbilityCastStartService { public void Cast(int x) { var y = x; } }");
        var after = Reader().Member("Cast");

        before.Should().Contain("var y = x;");
        after.Should().Contain("var y = x;");
        Reader().HomeOf("Cast").Should().Be(Start);
    }

    [Test]
    public void AMemberTheSplitCutsAcrossTwoPartsReadsAsItsPiecesInTheOrderOfTheHomes()
    {
        Write(Start, "class AbilityCastStartService { public void Finish() { First(); } }");
        Write(Impact, "class AbilityCastImpactService { public void FinishImpact() { Second(); } }");

        var text = Reader().Member("Finish");

        text.IndexOf("First();", StringComparison.Ordinal).Should().BeLessThan(text.IndexOf("Second();", StringComparison.Ordinal));
    }

    [Test]
    public void AHomeNamedWithAHashHoldsTheMemberUnderTheOtherName()
    {
        Write(Impact, "class AbilityCastImpactService { public void FinishImpact() { Second(); } void Other() { Third(); } }");

        var reader = Reader();

        reader.Member("Finish").Should().Contain("Second();").And.NotContain("Third();");
        reader.HomeOf("Finish").Should().Be(Impact);
    }

    [Test]
    public void OverloadsReadTogetherAndOneOverloadIsFoundByItsDeclaration()
    {
        Write(Content, "static class UsePerkFeat { public static bool Pick(uint a) { return true; } private static bool Pick(uint a, string b) { return false; } }");

        var reader = Reader();

        reader.Member("Pick").Should().Contain("uint a)").And.Contain("uint a, string b)");
        reader.Overload("Pick", "bool Pick(uint a, string b)").Should().Contain("return false;").And.NotContain("return true;");
        var missing = () => reader.Overload("Pick", "bool Pick(string c)");
        missing.Should().Throw<InvalidOperationException>().WithMessage("No overload of Pick starts with*");
    }

    [Test]
    public void AFieldAnEnumAndAPropertyAreMembers()
    {
        Write(Content, "static class UsePerkFeat { private const string Name = \"X\"; private enum Pick { A, B } public static int Scale { get; } }");

        var reader = new UsePerkFeatReader(
            _root,
            new Dictionary<string, IReadOnlyList<string>> { ["Name"] = [Content], ["Pick"] = [Content], ["Scale"] = [Content] },
            Receivers);

        reader.Member("Name").Should().Contain("Name = \"X\"");
        reader.Member("Pick").Should().Contain("enum Pick");
        reader.Member("Scale").Should().Contain("Scale { get; }");
    }

    [Test]
    public void AMissingMemberIsAnErrorThatNamesTheHomesRead()
    {
        Write(Content, "static class UsePerkFeat { }");

        var read = () => Reader().Member("Scale");

        read.Should().Throw<InvalidOperationException>().WithMessage("No home of Scale declares it*" + Content + "*");
    }

    [Test]
    public void AnUnlistedMemberIsAnErrorThatSaysWhereToAddIt()
    {
        var read = () => Reader().Member("Other");

        read.Should().Throw<ArgumentException>().WithMessage("Other is not a member of UsePerkFeat*");
    }

    [Test]
    public void AHomeThatDoesNotExistIsSkippedAndTheHomesReadOnceInOrder()
    {
        Write(Content, "class A { }");
        Write(Steps, "class B { }");
        Write(Start, "class C { }");

        var reader = Reader();

        reader.Paths().Should().Equal(FullPath(Content), FullPath(Steps), FullPath(Start));
        reader.Read().IndexOf("class A", StringComparison.Ordinal).Should().BeLessThan(reader.Read().IndexOf("class C", StringComparison.Ordinal));
    }

    [Test]
    public void ANeedleThatMatchesNothingFailsWithTheNeedle()
    {
        Write(Content, "static class UsePerkFeat { static int Scale(int x) { return x; } }");

        var reader = Reader();

        reader.Require("int Scale(int x)").Should().Contain("return x;");
        var require = () => reader.Require("int Scale(int x)", "return x + 1;");
        require.Should().Throw<InvalidOperationException>()
            .WithMessage("The needle \"return x + 1;\" matches nothing in UsePerkFeat; homes read: " + Content + ".");
    }

    [TestCase("UsePerkFeat.GetFoo(x);", "GetFoo(x);")]
    [TestCase("GameServices.Stealth.GetFoo(x);", "GetFoo(x);")]
    [TestCase("Stealth.GetFoo(x);", "GetFoo(x);")]
    [TestCase("StealthService.GetFoo(x);", "GetFoo(x);")]
    [TestCase("_stealth.GetFoo(x);", "GetFoo(x);")]
    [TestCase("AbilityImpactState.GetFoo(x);", "GetFoo(x);")]
    [TestCase("_abilityImpactState.GetFoo(x);", "GetFoo(x);")]
    [TestCase("_impactState.GetFoo(x);", "GetFoo(x);")]
    [TestCase("_activationSteps.GetFoo(x);", "GetFoo(x);")]
    [TestCase("AbilityActivationSteps.GetFoo(x);", "GetFoo(x);")]
    [TestCase("_aiAttackResume.GetFoo(x);", "GetFoo(x);")]
    [TestCase("_attackResume.GetFoo(x);", "GetFoo(x);")]
    [TestCase("AIAttackResume.GetFoo(x);", "GetFoo(x);")]
    [TestCase("var y = a + Stealth.Max;", "var y = a + Max;")]
    public void EachReceiverTheSplitChangesIsDropped(string text, string expected)
    {
        Reader().Normalise("class X { void Run() { " + text + " } }").Should().Be("class X { void Run() { " + expected + " } }");
    }

    [TestCase("class X { void Run() { var s = \"Stealth.GetFoo(x)\"; } }")]
    [TestCase("class X { void Run() { var c = 'S'; /* Stealth.GetFoo(x) */ } }")]
    [TestCase("class X { void Run() { // UsePerkFeat.GetFoo(x)\n } }")]
    [TestCase("class X { void Run() { var s = $\"{y} Stealth.GetFoo(x)\"; } }")]
    [TestCase("class X { void Run() { Other.Stealth.GetFoo(x); } }")]
    [TestCase("class X { void Run() { xStealth.GetFoo(x); } }")]
    [TestCase("class X { void Run() { StealthRules.GetFoo(x); } }")]
    [TestCase("class X { void Run() { attacker._stealth.GetFoo(x); } }")]
    [TestCase("class X { void Run() { var f = \"UsePerkFeat.cs\"; } }")]
    [TestCase("class X { void Run() { AbilityAnimationBinding.GetFoo(x); } }")]
    public void TextThatIsNotACallOnAReceiverStaysAsItIs(string text)
    {
        Reader().Normalise(text).Should().Be(text);
    }

    [Test]
    public void ACallBeforeAndAfterAMoveReadsTheSame()
    {
        Write(Content, "static class UsePerkFeat { static void Run() { Stealth.IsConcealed(activator); } }");
        var before = Reader().Read();

        File.Delete(FullPath(Content));
        Write(Steps, "class AbilityActivationStepsService { void Run() { _stealth.IsConcealed(activator); } }");
        var after = Reader().Read();

        before.Should().Contain("{ IsConcealed(activator); }");
        after.Should().Contain("{ IsConcealed(activator); }");
    }

    [Test]
    public void NodesAndDeclarationsAreReadWithTheReceiversDropped()
    {
        Write(Content, "static class UsePerkFeat { static int A() { return Stealth.GetFoo(1); } }");
        Write(Steps, "class AbilityActivationStepsService { int Scale() { return _stealth.GetFoo(2); } }");

        var reader = Reader();

        reader.NodesOf<MethodDeclarationSyntax>().Select(method => method.Identifier.ValueText).Should().Equal("A", "Scale");
        reader.NodesOf<MethodDeclarationSyntax>().Select(method => method.Body!.ToString())
            .Should().OnlyContain(body => body.Contains("GetFoo(") && !body.Contains("Stealth.") && !body.Contains("_stealth."));
        reader.DeclarationsOf("Scale").Should().ContainSingle().Which.ToString().Should().NotContain("Stealth");
    }

    [Test]
    public void WhitespaceIsFlattenedForANeedleThatSpansLines()
    {
        UsePerkFeatSource.Flatten("if (x)\n                return;").Should().Be(UsePerkFeatSource.Flatten("if (x)\r\n            return;"));
        UsePerkFeatSource.Flatten("a  b\n\n c").Should().Be("a b c");
    }

    [TestCase("public static int Foo(uint x)", "int Foo(uint x)")]
    [TestCase("private static void Foo()", "void Foo()")]
    [TestCase("int Foo()", "int Foo()")]
    [TestCase("private const string Foo = \"x\";", "const string Foo = \"x\";")]
    public void ADeclarationNeedleLosesItsModifiers(string declaration, string expected) =>
        UsePerkFeatSource.WithoutModifiers(declaration).Should().Be(expected);

    [Test]
    public void EveryMemberOfTheRealFileHasAKeyAndEveryKeyIsFound()
    {
        var path = UsePerkFeatSource.Paths().Single(file => file.EndsWith("UsePerkFeat.cs", StringComparison.Ordinal));
        var declared = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot()
            .DescendantNodes().OfType<TypeDeclarationSyntax>().Single(type => type.Identifier.ValueText == "UsePerkFeat");
        var names = declared.Members.SelectMany(member => member switch
        {
            MethodDeclarationSyntax method => new[] { method.Identifier.ValueText },
            FieldDeclarationSyntax field => field.Declaration.Variables.Select(variable => variable.Identifier.ValueText),
            EnumDeclarationSyntax enumeration => new[] { enumeration.Identifier.ValueText },
            PropertyDeclarationSyntax property => new[] { property.Identifier.ValueText },
            _ => []
        }).Distinct().ToArray();
        var locals = declared.DescendantNodes().OfType<LocalFunctionStatementSyntax>().Select(local => local.Identifier.ValueText).Distinct();

        UsePerkFeatSource.Keys().Should().Contain(names, "every member of UsePerkFeat has a key");
        if (locals.Any())
            UsePerkFeatSource.Keys().Should().Contain(locals, "every local function of the cast has a key");
        foreach (var member in UsePerkFeatSource.Keys())
            UsePerkFeatSource.Member(member).Should().NotBeNullOrEmpty($"{member} is found in a home");
    }

    [Test]
    public void TheFirstHomeOfEachMemberIsTheFileItIsDeclaredInToday()
    {
        foreach (var (member, homes) in UsePerkFeatSource.Homes)
            homes[0].Should().Be(Content, $"the table starts with {member} where the file holds it today");
    }

    [Test]
    public void TheRealSourceReadsTheCastWithItsReceiversDropped()
    {
        UsePerkFeatSource.Read().Should().Contain("ApplyAbilityActivatedEffects(activator, target, feat, ability, summary);")
            .And.NotContain("GameServices.CombatAbilityActivation.");
        // The cast is in its parts since P5-16u5: CancelActivation is a method of the impact part, and CompleteActivation reads as the
        // completion part followed by the impact part (which holds the local ResolveImpact).
        UsePerkFeatSource.Member("CancelActivation").Should().Contain("void CancelActivation(uint activator, string activationId");
        UsePerkFeatSource.Member("CompleteActivation").Should().Contain("void CompleteActivation(")
            .And.Contain("void ResolveActivationImpact(")
            .And.Contain("void ResolveImpact()");
        UsePerkFeatSource.HomeOf("ActivateAbility").Should().Be("Domain/Abilities/AbilityCastStartService.cs");
    }

    private UsePerkFeatReader Reader() => new(_root, Homes, Receivers);

    private string FullPath(string relative) => Path.GetFullPath(Path.Combine(_root, "SWLOR.Game.Server", relative.Split('#')[0]));

    private void Write(string relative, string text)
    {
        var path = FullPath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
