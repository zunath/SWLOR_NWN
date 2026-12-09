using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The reader of the <c>SpaceService</c> code (<see cref="SpaceSource"/>, <see cref="SpaceReader"/>): a member is found in each of
/// its possible homes, each receiver the split changes is dropped and nothing else is, a needle that matches nothing fails with a
/// message that names it, and the table holds a key for every member of the real file, on small folders built for the test.
/// </summary>
public class SpaceSourceTests
{
    private const string Stay = "Domain/Space/SpaceService.cs";
    private const string Activation = "Domain/Space/SpaceModuleActivationService.cs";
    private const string Launch = "Domain/Space/SpaceLaunchService.cs";

    // The parts of the map, one file each in Domain/Space, named after the GameServices property the part gets.
    private static readonly string[] PartFiles = SpaceSource.PropertyReceivers.Select(name => $"Domain/Space/{name}Service.cs").ToArray();

    private string _root = null!;

    [SetUp]
    public void CreateRepository()
    {
        _root = Path.Combine(Path.GetTempPath(), "space-source-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "SWLOR.Game.Server"));
    }

    [TearDown]
    public void DeleteRepository() => Directory.Delete(_root, recursive: true);

    [Test]
    public void AMemberIsFoundInTheFileItIsDeclaredInToday()
    {
        Write(Stay, "class SpaceService { public int GetFeatSlotNumber(int feat) { return feat - 1; } }");

        var reader = Reader(("GetFeatSlotNumber", [Stay, Activation]));

        reader.Member("GetFeatSlotNumber").Should().Be("public int GetFeatSlotNumber(int feat) { return feat - 1; }");
        reader.HomeOf("GetFeatSlotNumber").Should().Be(Stay);
    }

    [TestCaseSource(nameof(PartFiles))]
    public void AMemberIsFoundInEachPartItCanMoveTo(string part)
    {
        Write(part, "class Part { public void Fire(uint activator) { GetShipStatus(activator); } }");

        var reader = Reader(("Fire", [Stay, part]));

        reader.Member("Fire").Should().Be("public void Fire(uint activator) { GetShipStatus(activator); }");
        reader.HomeOf("Fire").Should().Be(part);
    }

    [Test]
    public void TheMapHasThirteenPartsAndEachHasItsOwnFile()
    {
        PartFiles.Should().HaveCount(13).And.OnlyHaveUniqueItems().And.Contain(Activation).And.Contain(Launch);
    }

    [Test]
    public void AMemberTheSplitCutsAcrossTwoHomesReadsAsItsPiecesInTheOrderOfTheHomes()
    {
        Write(Stay, "class SpaceService { public void ActivateShipModule() { Validate(); } }");
        Write(Activation, "class SpaceModuleActivationService { private void FireShipModule() { Fire(); } private void Other() { Third(); } }");

        var reader = Reader(("ActivateShipModule", [Stay, Activation + "#FireShipModule"]));
        var text = reader.Member("ActivateShipModule");

        text.IndexOf("Validate();", StringComparison.Ordinal).Should().BeLessThan(text.IndexOf("Fire();", StringComparison.Ordinal));
        text.Should().NotContain("Third();");
        reader.HomeOf("ActivateShipModule").Should().Be(Stay);
    }

    [Test]
    public void AHomeNamedWithAHashHoldsTheMemberUnderTheOtherName()
    {
        Write(Activation, "class SpaceModuleActivationService { private void FireShipModule() { Fire(); } }");

        var reader = Reader(("ActivateShipModule", [Stay, Activation + "#FireShipModule"]));

        reader.Member("ActivateShipModule").Should().Contain("Fire();");
        reader.HomeOf("ActivateShipModule").Should().Be(Activation);
    }

    [Test]
    public void OverloadsReadTogether()
    {
        Write(Stay, "class SpaceService { public void ApplyDeath() { ApplyDeath(GetLastPlayerDied()); } public void ApplyDeath(uint creature) { Forget(creature); } }");

        var text = Reader(("ApplyDeath", [Stay])).Member("ApplyDeath");

        text.Should().Contain("void ApplyDeath()").And.Contain("void ApplyDeath(uint creature)");
    }

    [Test]
    public void AFieldAConstantAPropertyAndTheConstructorAreMembers()
    {
        Write(Stay, "class SpaceService { public const int MaxRegisteredShips = 10; private readonly int _db; public int ShipModuleFeats { get; } = 3; public SpaceService(int db) { _db = db; } }");

        var reader = Reader(("MaxRegisteredShips", [Stay]), ("_db", [Stay]), ("ShipModuleFeats", [Stay]), ("SpaceService", [Stay]));

        reader.Member("MaxRegisteredShips").Should().Contain("MaxRegisteredShips = 10");
        reader.Member("_db").Should().Be("private readonly int _db;");
        reader.Member("ShipModuleFeats").Should().Contain("ShipModuleFeats { get; } = 3;");
        reader.Member("SpaceService").Should().Contain("_db = db;");
    }

    [Test]
    public void AMissingMemberIsAnErrorThatNamesTheHomesRead()
    {
        Write(Stay, "class SpaceService { }");

        var read = () => Reader(("ApplyDeath", [Stay, Launch])).Member("ApplyDeath");

        read.Should().Throw<InvalidOperationException>().WithMessage("No home of ApplyDeath declares it*" + Stay + "*");
    }

    [Test]
    public void AnUnlistedMemberIsAnErrorThatSaysWhereToAddIt()
    {
        var read = () => Reader(("ApplyDeath", [Stay])).Member("FireShipModule");

        read.Should().Throw<ArgumentException>().WithMessage("FireShipModule is not a member of SpaceService; add it to SpaceSource.Homes*");
    }

    [Test]
    public void AHomeThatDoesNotExistIsSkippedAndTheHomesReadOnceInOrder()
    {
        Write(Stay, "class A { }");
        Write(Launch, "class C { }");

        var reader = Reader(("UseShipComputer", [Stay, Launch]), ("ApplyDeath", [Stay, Activation, Launch]));

        reader.Paths().Should().Equal(FullPath(Stay), FullPath(Launch));
        reader.Read().IndexOf("class A", StringComparison.Ordinal).Should().BeLessThan(reader.Read().IndexOf("class C", StringComparison.Ordinal));
    }

    [Test]
    public void ANeedleThatMatchesNothingFailsWithTheNeedle()
    {
        Write(Stay, "class SpaceService { int GetFeatSlotNumber(int x) { return x; } }");

        var reader = Reader(("GetFeatSlotNumber", [Stay]));

        reader.Require("int GetFeatSlotNumber(int x)").Should().Contain("return x;");
        var require = () => reader.Require("int GetFeatSlotNumber(int x)", "return x + 1;");
        require.Should().Throw<InvalidOperationException>()
            .WithMessage("The needle \"return x + 1;\" matches nothing in SpaceService; homes read: " + Stay + ".");
    }

    [TestCase("_space.GetShipStatus(x);")]
    [TestCase("_target.GetShipStatus(x);")]
    [TestCase("_recast.GetShipStatus(x);")]
    [TestCase("_appearance.GetShipStatus(x);")]
    [TestCase("_entry.GetShipStatus(x);")]
    [TestCase("_exit.GetShipStatus(x);")]
    [TestCase("_launch.GetShipStatus(x);")]
    [TestCase("GameServices.GetShipStatus(x);")]
    public void EachFieldReceiverAndGameServicesIsDropped(string text)
    {
        Reader().Normalise("class X { void Run() { " + text + " } }").Should().Be("class X { void Run() { GetShipStatus(x); } }");
    }

    [TestCaseSource(nameof(SplitPropertyNames))]
    public void EachPartPropertyIsDroppedWithAndWithoutGameServices(string property)
    {
        var reader = Reader();

        reader.Normalise($"class X {{ void Run() {{ {property}.GetShipStatus(x); }} }}").Should().Be("class X { void Run() { GetShipStatus(x); } }");
        reader.Normalise($"class X {{ void Run() {{ GameServices.{property}.GetShipStatus(x); }} }}").Should().Be("class X { void Run() { GetShipStatus(x); } }");
    }

    [TestCase("_space.PlayersInSpace.Remove(creature);", "PlayersInSpace.Remove(creature);")]
    [TestCase("var y = _target.GetCurrentTarget(a).Item1;", "var y = GetCurrentTarget(a).Item1;")]
    [TestCase("_recast.ApplyRecastDelay(player, feat.RecastGroup);", "ApplyRecastDelay(player, feat.RecastGroup);")]
    [TestCase("GameServices.Space.GetShipStatus(x);", "Space.GetShipStatus(x);")]
    [TestCase("_exit.WarpPlayerInsideShip(_entry.Get(x));", "WarpPlayerInsideShip(Get(x));")]
    public void AReceiverIsDroppedWhereverItStandsInTheCode(string text, string expected)
    {
        Reader().Normalise("class X { void Run() { " + text + " } }").Should().Be("class X { void Run() { " + expected + " } }");
    }

    [TestCase("class X { void Run() { var s = \"_space.GetShipStatus(x)\"; } }")]
    [TestCase("class X { void Run() { var c = 'S'; /* SpaceDamage.ApplyShipDamage(x) */ } }")]
    [TestCase("class X { void Run() { // _launch.ExitServer()\n } }")]
    [TestCase("class X { void Run() { var s = $\"{y} GameServices.SpaceTarget.GetCurrentTarget(x)\"; } }")]
    [TestCase("class X { void Run() { other._space.GetShipStatus(x); } }")]
    [TestCase("class X { void Run() { _spaceObjects.ContainsKey(x); } }")]
    [TestCase("class X { void Run() { _db.Get(x); _gui.IsWindowOpen(x); _messaging.Send(x); } }")]
    [TestCase("class X { void Run() { Space.GetShipStatus(x); } }")]
    [TestCase("class X { void Run() { SpaceObjectBuilder.Build(x); } }")]
    [TestCase("class X { void Run() { xSpaceDamage.ApplyShipDamage(x); } }")]
    [TestCase("class X { void Run() { Composition.GameServices.Space.GetShipStatus(x); } }")]
    [TestCase("class X { void Run() { var f = nameof(SpaceDamage); } }")]
    [TestCase("class X { void Run() { _shipNPCs[target] = status; } }")]
    public void TextThatIsNotAReceiverTheSplitChangesStaysAsItIs(string text)
    {
        Reader().Normalise(text).Should().Be(text);
    }

    [Test]
    public void ACallBeforeAndAfterAMoveReadsTheSame()
    {
        Write(Stay, "class SpaceService { void ApplyDeath(uint creature) { ClearCurrentTarget(creature); RestoreCharacterAppearance(creature); } }");
        var before = Reader(("ApplyDeath", [Stay, "Domain/Space/SpaceDeathService.cs"])).Member("ApplyDeath");

        File.Delete(FullPath(Stay));
        Write("Domain/Space/SpaceDeathService.cs",
            "class SpaceDeathService { void ApplyDeath(uint creature) { _target.ClearCurrentTarget(creature); _appearance.RestoreCharacterAppearance(creature); } }");
        var after = Reader(("ApplyDeath", [Stay, "Domain/Space/SpaceDeathService.cs"])).Member("ApplyDeath");

        after.Should().Be(before);
    }

    [Test]
    public void WhitespaceIsFlattenedForANeedleThatSpansLines()
    {
        SpaceSource.Flatten("if (x)\n                return;").Should().Be(SpaceSource.Flatten("if (x)\r\n            return;"));
        SpaceSource.Flatten("a  b\n\n c").Should().Be("a b c");
    }

    [TestCase("public void RegisterLandingPoint(uint waypoint)", "void RegisterLandingPoint(uint waypoint)")]
    [TestCase("private void ClonePlayerAndSit(uint player, Location pilotLocation)", "void ClonePlayerAndSit(uint player, Location pilotLocation)")]
    [TestCase("protected virtual void ScheduleShipLaunchCheck()", "void ScheduleShipLaunchCheck()")]
    [TestCase("bool IsShipAppearance()", "bool IsShipAppearance()")]
    public void ADeclarationNeedleLosesItsModifiers(string declaration, string expected) =>
        SpaceSource.WithoutModifiers(declaration).Should().Be(expected);

    [Test]
    public void EveryMemberOfTheRealFileHasAKeyAndEveryKeyIsFound()
    {
        var path = SpaceSource.Paths().Single(file => file.Replace('\\', '/').EndsWith(Stay, StringComparison.Ordinal));
        var declared = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot()
            .DescendantNodes().OfType<TypeDeclarationSyntax>().Single(type => type.Identifier.ValueText == "SpaceService");
        var names = declared.Members.SelectMany(member => member switch
        {
            MethodDeclarationSyntax method => new[] { method.Identifier.ValueText },
            ConstructorDeclarationSyntax constructor => new[] { constructor.Identifier.ValueText },
            FieldDeclarationSyntax field => field.Declaration.Variables.Select(variable => variable.Identifier.ValueText),
            PropertyDeclarationSyntax property => new[] { property.Identifier.ValueText },
            _ => []
        }).Distinct().ToArray();

        SpaceSource.Keys().Should().Contain(names, "every member of SpaceService has a key");
        foreach (var member in SpaceSource.Keys())
            SpaceSource.Member(member).Should().NotBeNullOrEmpty($"{member} is found in a home");
    }

    [Test]
    public void TheFirstHomeOfEachMemberIsTheFileItIsDeclaredInToday()
    {
        foreach (var (member, homes) in SpaceSource.Homes)
            homes[0].Should().Be(Stay, $"the table starts with {member} where the file holds it today");
    }

    [Test]
    public void TheRealSourceReadsTheRecastWithItsReceiverDropped()
    {
        // The recast part publishes through the recast service's field, which the stay part held before the split moved it; the
        // needle reads the call alone, so it matches under either field.
        SpaceSource.Member("ApplyShipModuleRecast")
            .Should().Contain("ApplyRecastDelay(player, feat.RecastGroup, startedAt, module.RecastTime, feat.TextureName, detail.Texture);")
            .And.NotContain("_recast.");
        SpaceSource.HomeOf("ActivateShipModule").Should().Be(Activation);
        SpaceSource.Member("ApplyDeath").Should().Contain("void ApplyDeath()").And.Contain("void ApplyDeath(uint creature)");
    }

    private static IEnumerable<string> SplitPropertyNames() => SpaceSource.PropertyReceivers;

    private SpaceReader Reader(params (string Member, string[] Homes)[] homes) =>
        new(_root,
            homes.ToDictionary(entry => entry.Member, entry => (IReadOnlyList<string>)entry.Homes),
            SpaceSource.PropertyReceivers,
            SpaceSource.FieldReceivers);

    private string FullPath(string relative) => Path.GetFullPath(Path.Combine(_root, "SWLOR.Game.Server", relative.Split('#')[0]));

    private void Write(string relative, string text)
    {
        var path = FullPath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
