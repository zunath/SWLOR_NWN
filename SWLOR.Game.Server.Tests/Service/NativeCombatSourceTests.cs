using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.EngineTests.Framework;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The reader of the native combat hooks (<see cref="NativeCombatSource"/>, <see cref="NativeCombatReader"/>): a member is found in
/// each of its possible homes, and each receiver the moves change is dropped, on small folders built for the test.
/// </summary>
public class NativeCombatSourceTests
{
    private const string Hook = "Native/Roll.cs";
    private const string Sink = "NativeSinks/RollSink.cs";
    private const string Part = "Domain/Combat/CombatRollService.cs";

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> RollHomes =
        new Dictionary<string, IReadOnlyList<string>> { ["Roll.cs"] = [Hook, Sink, Part] };

    private string _root = null!;

    [SetUp]
    public void CreateRepository()
    {
        _root = Path.Combine(Path.GetTempPath(), "native-combat-source-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "SWLOR.Game.Server"));
    }

    [TearDown]
    public void DeleteRepository() => Directory.Delete(_root, recursive: true);

    [Test]
    public void AMemberIsFoundInTheHookFile()
    {
        Write(Hook, "class Roll { static int Score(int x) { return Stat.GetFoo(x); } }");

        var reader = new NativeCombatReader(_root, RollHomes);

        reader.Member("Score").Should().Be("static int Score(int x) { return GetFoo(x); }");
        reader.HomeOf("Score").Should().Be(Hook);
    }

    [Test]
    public void AMemberIsFoundInTheSink()
    {
        Write(Hook, "class Roll { }");
        Write(Sink, "class RollSink { int Score(int x) { var y = x + 1; return y; } }");

        var reader = new NativeCombatReader(_root, RollHomes);

        reader.Member("Score").Should().Contain("var y = x + 1;");
        reader.HomeOf("Score").Should().Be(Sink);
    }

    [Test]
    public void AMemberIsFoundInThePartWhenTheOtherHomesAreGone()
    {
        Write(Part, "class CombatRollService { public int Score(int x) { var y = x + 1; return y; } }");

        var reader = new NativeCombatReader(_root, RollHomes);

        reader.Member("Score").Should().Contain("var y = x + 1;");
        reader.HomeOf("Score").Should().Be(Part);
    }

    [Test]
    public void AMemberThatMovedReadsTheSameInTheHookFileAndInThePart()
    {
        // The code of the move: the receiver of the call changes and the rest of the line stays.
        Write(Hook, "class Roll { static int Score(int x) { return GameServices.Stat.GetFoo(x) + AttackRollAccuracy.Bar(x); } }");
        var before = new NativeCombatReader(_root, RollHomes).Member("Score");
        File.Delete(Path.Combine(_root, "SWLOR.Game.Server", Hook));
        Write(Part,
            """
            class CombatRollService
            {
                private readonly IStatService _stat;
                private readonly ICombatAttackAccuracyService _accuracy;
                public int Score(int x) { return _stat.GetFoo(x) + _accuracy.Bar(x); }
            }
            """);

        var after = new NativeCombatReader(_root, RollHomes).Member("Score");

        after.Replace("public int", "static int").Should().Be(before);
    }

    [Test]
    public void ASinkMemberThatOnlyForwardsGivesWayToTheHandlerThatHoldsTheCode()
    {
        Write(Sink, "class RollSink { public int Score(int x) => _roll.Score(x); }");
        Write(Part, "class CombatRollService { public int Score(int x) { var y = x + 1; return y; } }");

        var reader = new NativeCombatReader(_root, RollHomes);

        reader.Member("Score").Should().Contain("var y = x + 1;");
        reader.HomeOf("Score").Should().Be(Part);
    }

    [Test]
    public void AForwardingBlockBodyGivesWayToo()
    {
        Write(Sink, "class RollSink { public int Score(int x) { return _roll.Score(x); } }");
        Write(Part, "class CombatRollService { public int Score(int x) { var y = x + 1; return y; } }");

        new NativeCombatReader(_root, RollHomes).HomeOf("Score").Should().Be(Part);
    }

    [Test]
    public void AForwarderIsReturnedWhenItIsTheOnlyDeclaration()
    {
        Write(Sink, "class RollSink { public int Score(int x) => _roll.Score(x); }");

        var reader = new NativeCombatReader(_root, RollHomes);

        reader.Member("Score").Should().Be("public int Score(int x) => _roll.Score(x);");
        reader.HomeOf("Score").Should().Be(Sink);
    }

    [TestCase("public int Score(int x) { return x + 1; }")]
    [TestCase("public int Score(int x) => x + 1;")]
    [TestCase("public int Score(int x) => Bonus(x);")]
    public void AShortBodyThatCallsNoMemberOfItsNameIsNotAForwarder(string part)
    {
        Write(Sink, "class RollSink { public int Score(int x) => _roll.Score(x); }");
        Write(Part, "class CombatRollService { " + part + " }");

        new NativeCombatReader(_root, RollHomes).HomeOf("Score").Should().Be(Part);
    }

    [Test]
    public void AFieldAndAPropertyAreMembersToo()
    {
        Write(Hook, "class Roll { internal const int Cap = 7; static int Total { get; } }");
        Write(Part, "class CombatRollService { public int Limit => 3; }");

        var reader = new NativeCombatReader(_root, RollHomes);

        reader.Member("Cap").Should().Contain("Cap = 7");
        reader.Member("Total").Should().Contain("Total");
        reader.Member("Limit").Should().Contain("=> 3");
    }

    [Test]
    public void AMemberNoHomeDeclaresIsAnError()
    {
        Write(Hook, "class Roll { }");

        var find = () => new NativeCombatReader(_root, RollHomes).Member("Missing");

        find.Should().Throw<InvalidOperationException>().WithMessage("*Missing*");
    }

    [Test]
    public void AHomeThatDoesNotExistIsSkipped()
    {
        Write(Part, "class CombatRollService { public int Score(int x) { return x; } }");

        var reader = new NativeCombatReader(_root, RollHomes);

        reader.PathsOf(["Roll.cs"]).Should().ContainSingle().Which.Should().EndWith("CombatRollService.cs");
        reader.Read("Roll.cs").Should().Contain("Score");
    }

    [Test]
    public void TheHomesOfAFileAreReadInReadingOrderOnce()
    {
        Write(Hook, "// hook\n");
        Write(Sink, "// sink\n");
        Write(Part, "// part\n");

        var text = new NativeCombatReader(_root, RollHomes).Read("Roll.cs", "Roll.cs");

        text.Replace("\r\n", "\n").Should().Be("// hook\n// sink\n// part\n");
    }

    [Test]
    public void AFileNameNoHomeTableListsIsAnError()
    {
        var find = () => new NativeCombatReader(_root, RollHomes).HomesOf("Other.cs");

        find.Should().Throw<ArgumentException>().WithMessage("*Other.cs*");
    }

    [Test]
    public void TheNodesOfAFileKeepTheirReceiversAndCalledNameFindsTheMember()
    {
        Write(Hook, "class Roll { static void Run() { GameServices.Stat.GetFoo(1); Local(2); } }");
        Write(Part, "class CombatRollService { void Run() { _stat.GetFoo(1); Local(2); } }");

        var calls = new NativeCombatReader(_root, RollHomes).NodesOf<InvocationExpressionSyntax>("Roll.cs").ToArray();

        calls.Select(call => call.Expression.ToString()).Should()
            .Equal("GameServices.Stat.GetFoo", "Local", "_stat.GetFoo", "Local");
        calls.Select(NativeCombatReader.CalledName).Should().Equal("GetFoo", "Local", "GetFoo", "Local");
    }

    [TestCase("var x = GameServices.Stat.GetFoo(a);", "var x = GetFoo(a);")]
    [TestCase("var x = Stat.GetFoo(a);", "var x = GetFoo(a);")]
    [TestCase("var x = CombatRating.GetAccuracyNative(a, b);", "var x = GetAccuracyNative(a, b);")]
    [TestCase("var x = GameServices.CombatQueries.GetFoo<int>(a);", "var x = GetFoo<int>(a);")]
    [TestCase("var x = AI.TryStartCombatLeashEvade(a, b);", "var x = TryStartCombatLeashEvade(a, b);")]
    [TestCase("var x = DB.Get<Foo>(id);", "var x = Get<Foo>(id);")]
    public void AGameServicesPropertyIsDroppedAsAReceiver(string text, string expected) =>
        NativeCombatReader.Normalise(text).Should().Be(expected);

    [TestCase("var h = AttackRollAccuracy.GetHitChanceModifier(a);", "var h = GetHitChanceModifier(a);")]
    [TestCase("AttackRollSettlement.SettleAttackRoll(a);", "SettleAttackRoll(a);")]
    [TestCase("GetDamageRoll.PrepareForceConversionStanceAttack(a, b);", "PrepareForceConversionStanceAttack(a, b);")]
    [TestCase("NativeResolveAttackRoll.ResolveWeaponRoll(thisPtr, pTarget)", "ResolveWeaponRoll(thisPtr, pTarget)")]
    [TestCase("var w = WeaponAttackCycle.GetAttackWeapon(a, 0);", "var w = GetAttackWeapon(a, 0);")]
    [TestCase("RangedWeaponAttackContext.IsSimulated(x)", "IsSimulated(x)")]
    [TestCase("PairedRangedPresentation.Park(a);", "Park(a);")]
    [TestCase("DamageRollHitEffects.ApplyLandedHitEffects(a);", "ApplyLandedHitEffects(a);")]
    public void AMovedStaticClassIsDroppedAsAReceiver(string text, string expected) =>
        NativeCombatReader.Normalise(text).Should().Be(expected);

    [Test]
    public void AnInjectedFieldOfTheSameFileIsDroppedAsAReceiver()
    {
        const string text = """
            class CombatAttackRollService
            {
                private readonly IStatService _stat;
                private readonly ICombatAttackAccuracyService _accuracy = null;
                void Run() { var x = _stat.GetFoo(a) + _accuracy.GetBar(b); _other.Keep(c); }
            }
            """;

        NativeCombatReader.Normalise(text).Should().Contain("var x = GetFoo(a) + GetBar(b); _other.Keep(c);");
    }

    [Test]
    public void TheMovementPartsPropertiesReadAsTheFieldsTheyWere()
    {
        const string text = """
            class CombatAttackRoundService
            {
                private readonly ICombatAttackMovementService _movement;
                void Run() { _movement.CreatureAttackDelays.Remove(id); _movement.RangedRepositionDirections[id] = 1f; }
            }
            """;

        NativeCombatReader.Normalise(text).Should().Contain(
            "_creatureAttackDelays.Remove(id); _rangedRepositionDirections[id] = 1f;");
    }

    [TestCase("var x = CombatRules.GetWeaponEngagementRange(skill);")]
    [TestCase("UsePerkFeat.HasQueuedWeaponAbility(a, b, c);")]
    [TestCase("var x = attacker.Stat.GetFoo(a);")]
    [TestCase("var x = StatType.Attack;")]
    [TestCase("var x = Statistics.Compute(a);")]
    [TestCase("var x = MyStat.GetFoo(a);")]
    [TestCase("_creatureAttackDelays.Remove(id);")]
    [TestCase("var x = GameServices.Missing.GetFoo(a);")]
    [TestCase("// Native/GetDamageRoll.cs and Native/AttackRollDefense.cs hold it")]
    [TestCase("var x = AttackRollAccuracy;")]
    [TestCase("Report(\"AttackRollAccuracy.GetFoo(a)\");")]
    [TestCase("var c = 'x'; /* Stat.GetFoo(a) */")]
    [TestCase("/// <see cref=\"GameServices.Stat.GetFoo\"/>\nvoid Run() { }")]
    [TestCase("var s = \"\"\"\n    Stat.GetFoo(a)\n    \"\"\";")]
    [TestCase("var s = \"\"\"Stat.GetFoo(a)\"\"\";")]
    [TestCase("var s = \"Stat.GetFoo(a)\"u8;")]
    [TestCase("var s = \"\"\"AttackRollAccuracy.GetFoo(a)\"\"\"u8;")]
    [TestCase("var s = \"\"\"\n    AttackRollAccuracy.GetFoo(a)\n    \"\"\"u8;")]
    [TestCase("var s = @\"Stat.GetFoo(a)\";")]
    public void NothingElseIsRewritten(string text) =>
        NativeCombatReader.Normalise(text).Should().Be(text);

    [Test]
    public void LiteralsAndCommentsKeepTheirReceiversBetweenCodeThatLosesThem()
    {
        const string text = "var x = Stat.GetFoo(a); Report(\"Stat.GetFoo(b)\", $\"{AttackRollAccuracy.GetBar(c)} Stat.X\"); // Stat.GetFoo(d)\nStat.Done();";

        NativeCombatReader.Normalise(text).Should().Be(
            "var x = GetFoo(a); Report(\"Stat.GetFoo(b)\", $\"{GetBar(c)} Stat.X\"); // Stat.GetFoo(d)\nDone();");
    }

    [Test]
    public void AFieldThatIsNotAnInjectedInterfaceKeepsItsReceiver()
    {
        const string text = """
            class OnAIActionAttackObject
            {
                internal static readonly Dictionary<uint, DateTime> _creatureAttackDelays = new();
                void Run() { _creatureAttackDelays.Remove(id); }
            }
            """;

        NativeCombatReader.Normalise(text).Should().Be(text);
    }

    [Test]
    public void BeforeAndAfterTheMoveTheSameNeedleMatches()
    {
        const string before = "var weapon = WeaponAttackCycle.GetAttackWeapon(attacker, bOffHand != 0 ? 2 : 0);";
        const string after = "var weapon = _attackWeapon.GetAttackWeapon(attacker, bOffHand != 0 ? 2 : 0);";
        const string field = "private readonly ICombatAttackWeaponService _attackWeapon;\n";

        NativeCombatReader.Normalise(before).Should().Contain("var weapon = GetAttackWeapon(attacker, bOffHand != 0 ? 2 : 0);");
        NativeCombatReader.Normalise(field + after).Should().Contain("var weapon = GetAttackWeapon(attacker, bOffHand != 0 ? 2 : 0);");
    }

    [Test]
    public void EveryHookFileHasAHomeThatExists()
    {
        foreach (var fileName in NativeCombatSource.Homes.Keys)
            NativeCombatSource.Homes[fileName].Select(home => Path.Combine(RepositoryRoot(), "SWLOR.Game.Server", home))
                .Should().Contain(path => File.Exists(path), $"{fileName} or the parts that hold its code exist");
    }

    [Test]
    public void TheRollSourcesAreNotEmptyAndTheMembersTheTestsNeedAreFound()
    {
        NativeCombatSource.AttackRoll().Should().Contain("ResolveWeaponRoll");
        NativeCombatSource.DamageRoll().Should().Contain("ResolveWeaponDamage");
        NativeCombatSource.AttackAction().Should().Contain("ResolveReadyAttack");
        NativeCombatSource.Member("AttackObject").Should().Contain("ExecuteInScriptContext");
        NativeCombatSource.Member("ResolveWeaponRoll").Should().Contain("PrepareForceConversionStanceAttack(");
        NativeCombatSource.Members("ResolvePendingAttack", "ResolveSwing").Should().Contain("ResolveAttack(");
        NativeCombatSource.AttackRollPaths().Should().NotBeEmpty();
        NativeCombatSource.DamageRollPaths().Should().NotBeEmpty();
    }

    [Test]
    public void EveryPartTheHomesNameIsAHookPartTheCombatSourceLeavesOut()
    {
        var parts = NativeCombatSource.Homes.Values
            .SelectMany(homes => homes)
            .Where(home => home.StartsWith("Domain/Combat/Combat", StringComparison.Ordinal))
            .Select(home => Path.GetFileNameWithoutExtension(home))
            .Distinct()
            .ToArray();

        parts.Should().NotBeEmpty();
        parts.Should().OnlyContain(part => CombatParts.HookParts.Contains(part!), "a part of the hooks is listed in CombatParts.HookParts");
    }

    [Test]
    public void TheHookPartsAreTwentySixAndNoneIsAPartOfCombat()
    {
        // The native hooks split's 26 parts and the paired ranged cycle split from the off-hand cycle (the name keeps its count: test
        // names stay).
        CombatParts.HookParts.Should().HaveCount(27);
        foreach (var name in CombatParts.HookParts)
        {
            CombatParts.IsPartTypeName(name).Should().BeFalse($"{name} holds hook code, not combat code");
            CombatSource.Paths().Should().NotContain(path => Path.GetFileNameWithoutExtension(path) == name);
        }
    }

    [Test]
    public void AHookPartInTheCombatFolderIsNotReadAsCombatSource()
    {
        Write("Domain/Combat/CombatQueriesService.cs", "class CombatQueriesService { public int Query() => 1; }");
        foreach (var name in CombatParts.HookParts)
            Write($"Domain/Combat/{name}.cs", $"class {name} {{ public int HookCode() => 2; }}");

        var files = CombatSource.Load(_root);

        files.Select(file => Path.GetFileName(file.FullPath)).Should().Equal("CombatQueriesService.cs");
        CombatSource.Combine(files).Should().Contain("Query").And.NotContain("HookCode");
    }

    [TestCase("CombatAttackActionService")]
    [TestCase("CombatWeaponHitEffectsService")]
    [TestCase("CombatRecordDamageEffectHooksService")]
    public void AHookPartIsNotAPartTypeEvenThoughItsNameFollowsThePattern(string name) =>
        CombatParts.IsPartTypeName(name).Should().BeFalse();

    [TestCase("CombatQueriesService")]
    [TestCase("CombatAttackTimingService")]
    [TestCase("CombatRules")]
    public void ThePartsOfCombatAreStillParts(string name) =>
        CombatParts.IsPartTypeName(name).Should().BeTrue();

    private void Write(string relative, string text)
    {
        var path = Path.Combine(_root, "SWLOR.Game.Server", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository root.");
    }
}
