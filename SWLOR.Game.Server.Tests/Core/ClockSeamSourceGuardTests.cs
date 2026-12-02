using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Core;

/// <summary>
/// Keeps the locked systems reading time through <c>Clock</c>. Code merged from master that reads the system clock
/// directly in a listed file fails here; <c>tools/Refactor/Apply-ClockSeam.ps1</c> fixes it.
/// </summary>
[TestFixture]
public class ClockSeamSourceGuardTests
{
    private static readonly string[] LockedSystemEntries =
    [
        "Service/Combat.cs",
        "Domain/Combat/CombatService.cs",
        "Domain/Combat/BossCreature.cs",
        "Service/CombatPoint.cs",
        "Domain/Combat/OrdinaryAttackTraitsService.cs",
        "Domain/Combat/PairedRangedTraitsService.cs",
        "Service/StatusEffect.cs",
        .. StatusEffectSource.PartFiles.Select(file => file["SWLOR.Game.Server/".Length..]),
        "Service/Stat.cs",
        "Domain/Character/StatService.cs",
        "Service/Perk.cs",
        "Domain/Character/PerkService.cs",
        "Domain/Character/PerkRefundService.cs",
        "Domain/Abilities/AbilityBuilder.cs",
        "Service/Craft.cs",
        "Domain/Crafting/CraftService.cs",
        "Domain/Crafting/CraftDeviceService.cs",
    ];

    // The native hooks that read the clock, by the file each started in. Whichever of its homes (the hook file, the sink, or the
    // parts the hook split moves its code to) reads time must be listed.
    private static readonly string[] NativeHookFamilies = ["PairedRangedPresentation.cs", "OnAIActionAttackObjectSink.cs"];

    // The locked static helpers, by the file each started in. Whichever of its homes (the file itself, or the service the static
    // helper conversion moves its code to) holds the code must be listed.
    private static readonly string[] StaticHelperFiles = ["CreatureStatusEffect.cs"];

    [Test]
    public void ManifestListsTheLockedSystemsAndEveryEntryExists()
    {
        var root = ClockSeamSources.FindRepositoryRoot();

        var entries = ClockSeamSources.ReadEntries(root);
        entries.Should().Contain(LockedSystemEntries);
        foreach (var family in NativeHookFamilies)
        {
            var readers = NativeCombatSource.HomesOf(family)
                .Where(home => File.Exists(Path.Combine(root, "SWLOR.Game.Server", home)))
                .Where(home => ClockSeamSources.ReadsTime(File.ReadAllText(Path.Combine(root, "SWLOR.Game.Server", home))))
                .ToArray();
            readers.Should().NotBeEmpty($"a home of {family} reads the clock");
            entries.Should().Contain(readers, $"each home of {family} that reads time must be listed");
        }
        foreach (var file in StaticHelperFiles)
        {
            var homes = StaticHelperSource.HomesOf(file)
                .Where(home => File.Exists(Path.Combine(root, "SWLOR.Game.Server", home)))
                .ToArray();
            homes.Should().NotBeEmpty($"{file} has a home");
            entries.Should().Contain(entry => homes.Contains(entry), $"a home of {file} must be listed");
        }
        ClockSeamSources.ListFiles(root).Should().HaveCountGreaterThan(LockedSystemEntries.Length + StaticHelperFiles.Length);
    }

    [Test]
    public void AMasterOnlyEntryNeedNotExistOnTheBranchButEveryOtherEntryMust()
    {
        var root = Path.Combine(Path.GetTempPath(), "clock-seam-manifest-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "tools", "Refactor"));
            Directory.CreateDirectory(Path.Combine(root, "SWLOR.Game.Server", "Service"));
            File.WriteAllText(Path.Combine(root, "SWLOR.Game.Server", "Service", "Kept.cs"), "class Kept { }\n");
            File.WriteAllText(ClockSeamSources.ManifestPath(root),
                "# header\nService/Kept.cs  # why\nService/Gone.cs  # master-only (P2-Z)\nService/GoneFolder/**  # master-only\n");

            ClockSeamSources.ReadManifest(root).Should().Equal(
                ("Service/Kept.cs", false), ("Service/Gone.cs", true), ("Service/GoneFolder/**", true));
            ClockSeamSources.ReadEntries(root).Should().Equal("Service/Kept.cs", "Service/Gone.cs", "Service/GoneFolder/**");
            ClockSeamSources.ListFiles(root).Select(Path.GetFileName).Should().Equal("Kept.cs");

            File.WriteAllText(ClockSeamSources.ManifestPath(root), "Service/Kept.cs\nService/Gone.cs\n");
            var missing = () => ClockSeamSources.ListFiles(root);
            missing.Should().Throw<Exception>().WithMessage("*manifest file Service/Gone.cs must exist*");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public void ListedFilesReadTimeOnlyThroughClock()
    {
        var root = ClockSeamSources.FindRepositoryRoot();

        var directReads = new List<string>();
        foreach (var file in ClockSeamSources.ListFiles(root))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            foreach (var (line, text) in ClockSeamSources.FindDirectReads(File.ReadAllText(file)))
                directReads.Add($"{relative}:{line} {text}");
        }

        directReads.Should().BeEmpty(
            "these files must read time through SWLOR.Game.Server.Core.Clock; run tools/Refactor/Apply-ClockSeam.ps1");
    }

    [Test]
    public void ProductionCodeNeverCallsTheClockOverride()
    {
        var root = ClockSeamSources.FindRepositoryRoot();
        var serverRoot = Path.Combine(root, "SWLOR.Game.Server");
        var clockFile = Path.Combine(serverRoot, "Core", "Clock.cs");

        var callers = Directory.EnumerateFiles(serverRoot, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(serverRoot, file) && !string.Equals(file, clockFile, StringComparison.OrdinalIgnoreCase))
            .Where(file => File.ReadAllText(file).Contains("OverrideForTests", StringComparison.Ordinal))
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .ToList();

        callers.Should().BeEmpty("only tests may override the clock, and a scope left active would freeze the server's time");
    }

    [TestCase("var now = Clock.UtcNow;", true)]
    [TestCase("var now = Clock.TickCount64 + 5;", true)]
    [TestCase("var now = DateTime.UtcNow;", true)]
    [TestCase("// Clock.UtcNow\nvar text = \"Clock.TickCount64\";", false)]
    [TestCase("var now = Clock.Now();", false)]
    public void ATimeReadIsFoundThroughTheClockOrDirectlyInCodeOnly(string statement, bool reads) =>
        ClockSeamSources.ReadsTime("class Sample { void Run() { " + statement + " } }").Should().Be(reads);

    [Test]
    public void DirectReadsAreFoundInCodeButNotInCommentsStringsOrOtherTypes()
    {
        const string source = """
            using System;
            class Sample
            {
                // DateTime.UtcNow in a comment
                string text = "Environment.TickCount64 in a string";
                void Run()
                {
                    var a = DateTime.UtcNow;
                    var b = System.DateTime.UtcNow.AddSeconds(1);
                    var c = global::System.DateTime.UtcNow;
                    var d = Environment.TickCount64;
                    var e = System.Environment.TickCount64;
                    var e2 = global::System.Environment.TickCount64;
                    var f = Clock.UtcNow;
                    var g = Clock.TickCount64;
                    var h = DateTimeOffset.UtcNow;
                    var i = Other.DateTime.UtcNow;
                    var j = DateTime.Now;
                }
            }
            """;

        var reads = ClockSeamSources.FindDirectReads(source);

        reads.Select(read => read.Line).Should().Equal(8, 9, 10, 11, 12, 13);
    }

    [Test]
    public void DirectReadsThroughAnAliasOrUsingStaticAreFound()
    {
        const string source = """
            using UtcClock = System.DateTime;
            using Sys = global::System;
            using static System.Environment;
            class Sample
            {
                void Run()
                {
                    var a = UtcClock.UtcNow;
                    var b = TickCount64;
                    var c = Clock.UtcNow;
                    var d = other.TickCount64;
                    var e = Sys.DateTime.UtcNow;
                    var f = Sys.Environment.TickCount64;
                }
            }
            """;

        var reads = ClockSeamSources.FindDirectReads(source);

        reads.Select(read => read.Line).Should().Equal(8, 9, 12, 13);
    }

    private static bool IsBuildOutput(string serverRoot, string file)
    {
        var relative = Path.GetRelativePath(serverRoot, file).Replace('\\', '/');
        return relative.StartsWith("bin/", StringComparison.Ordinal) || relative.StartsWith("obj/", StringComparison.Ordinal);
    }
}
