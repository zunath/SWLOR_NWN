using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AbilityDefinition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service;

public class PistolShotAnimationTests
{
    // The ability definitions read the converted services while they are built, which resolve from the server's registrations.
    private FacadeContainer _facades = null!;
    private IDisposable _facadeScope = null!;

    [OneTimeSetUp]
    public void BuildFacades() => _facades = new FacadeContainer();

    [OneTimeTearDown]
    public void DisposeFacades() => _facades.Dispose();

    [SetUp]
    public void InstallFacades() => _facadeScope = _facades.Install();

    [TearDown]
    public void UninstallFacades() => _facadeScope.Dispose();

    private static Dictionary<FeatType, AbilityDetail> BuildCategory(string category)
    {
        var entries = ActiveAbilityAnimationCatalog.Entries.Where(entry => entry.Category == category).ToList();
        var feats = entries.SelectMany(entry => entry.Feats).ToHashSet();
        var abilities = typeof(IAbilityListDefinition).Assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract && typeof(IAbilityListDefinition).IsAssignableFrom(type))
            .SelectMany(type => ((IAbilityListDefinition)Activator.CreateInstance(type)!).BuildAbilities())
            .Where(pair => feats.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        AbilityAnimationBinding.Apply(abilities, entries);
        return abilities;
    }

    private static IEnumerable<AbilityDetail> PistolShots() =>
        BuildCategory("Pistol").Values.Where(ability => ability.AuthoredImpactAnimation != null);

    [Test]
    public void EveryPistolShotFiresOnItsAuthoredBeats()
    {
        var shots = PistolShots().ToList();
        shots.Select(ability => ability.AuthoredImpactAnimation.Name).Distinct()
            .Should().BeEquivalentTo(AuthoredShotBeats.ClipNames);
        foreach (var ability in shots)
            AuthoredShotBeats.For(ability.AuthoredImpactAnimation).Should().NotBeEmpty(ability.Name);
    }

    [Test]
    public void PistolStancesFireNoBolts()
    {
        BuildCategory("Pistol").Values.Where(ability => ability.UsesImmediateAuthoredAnimation)
            .Should().NotBeEmpty()
            .And.OnlyContain(ability => AuthoredShotBeats.For(ability.AuthoredAnimation).Count == 0);
    }

    [Test]
    public void ShotBeatsMatchTheRecoilBeatsOfTheirChoreography()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "design/animations/pistol/choreographies.json")));
        var choreographies = document.RootElement.EnumerateArray().ToDictionary(motion => motion.GetProperty("Id").GetString()!);
        foreach (var entry in ActiveAbilityAnimationCatalog.Entries.Where(entry => AuthoredShotBeats.ClipNames.Contains(entry.Clip.Name)))
        {
            var firing = choreographies[entry.Id].GetProperty("Beats").EnumerateArray()
                .Where(beat => beat.GetProperty("Label").GetString()!.Contains("recoil", StringComparison.OrdinalIgnoreCase) ||
                               beat.GetProperty("Label").GetString()!.EndsWith(" shot", StringComparison.OrdinalIgnoreCase))
                .Select(beat => (float)beat.GetProperty("Time").GetDouble())
                .ToList();
            foreach (var beat in AuthoredShotBeats.For(entry.Clip))
                firing.Should().Contain(time => Math.Abs(time - beat) < 0.001f, $"{entry.Id} fires at {beat}s");
        }
    }

    [Test]
    public void EveryBeatFiresAndEveryShotIsSeen()
    {
        uint[] Fired(int beatCount, params uint[] shots) =>
            Enumerable.Range(0, beatCount).SelectMany(beat => AuthoredShotBeats.ShotsOnBeat(beat, beatCount, shots)).ToArray();
        Fired(3, 7).Should().Equal(7u, 7u, 7u);
        Fired(2, 1, 2).Should().Equal(1u, 2u);
        Fired(2, 1, 2, 3).Should().Equal(1u, 2u, 3u);
        AuthoredShotBeats.ShotsOnBeat(1, 2, new uint[] { 1, 2, 3 }).Should().Equal(2u, 3u);
        Fired(1).Should().BeEmpty();
        AuthoredShotBeats.ShotsOnBeat(0, 0, new uint[] { 1 }).Should().BeEmpty();
    }

    [Test]
    public void APlayerPistolShotWithoutAPistolPlaysTheHeldWeaponsOwnMotion()
    {
        foreach (var shot in PistolShots())
        {
            AbilityAnimationBinding.ShotFallback(shot, true, false, AnimationWeaponHold.Rifle).Should().Be(PistolShotFallback.RifleShot, shot.Name);
            AbilityAnimationBinding.ShotFallback(shot, true, false, AnimationWeaponHold.None).Should().Be(PistolShotFallback.CastGesture, shot.Name);
            AbilityAnimationBinding.ShotFallback(shot, true, false, AnimationWeaponHold.Shoulder).Should().Be(PistolShotFallback.CastGesture, shot.Name);
            AbilityAnimationBinding.ShotFallback(shot, true, true, AnimationWeaponHold.None).Should().Be(PistolShotFallback.None, "a pistol keeps its authored clip");
            AbilityAnimationBinding.ShotFallback(shot, false, false, AnimationWeaponHold.Rifle).Should().Be(PistolShotFallback.None, "NPCs keep their native impact");
        }
    }

    [Test]
    [TestCase("Rifle")]
    [TestCase("Twin Pistol")]
    public void OtherRangedImpactsKeepTheirFallback(string category)
    {
        foreach (var ability in BuildCategory(category).Values.Where(ability => ability.AuthoredImpactAnimation != null))
        {
            AbilityAnimationBinding.ShotFallback(ability, true, false, AnimationWeaponHold.None).Should().Be(PistolShotFallback.None, ability.Name);
            AuthoredShotBeats.For(ability.AuthoredImpactAnimation).Should().BeEmpty(ability.Name);
        }
    }

    [Test]
    public void MissedShotsStillFireABolt()
    {
        var ability = File.ReadAllText(Path.Combine(RepositoryRoot(), "SWLOR.Game.Server/Domain/Abilities/AbilityHitRollService.cs"));
        var service = File.ReadAllText(Path.Combine(RepositoryRoot(), "SWLOR.Game.Server/Domain/Abilities/AbilityImpactVisualService.cs"));
        var tracker = File.ReadAllText(Path.Combine(RepositoryRoot(), "SWLOR.Game.Server/Domain/Combat/AbilityImpactTracker.cs"));
        var miss = ability.IndexOf("ApplyMissedHostileAbilityEnmity(activator, target);");
        miss.Should().BePositive();
        ability[miss..ability.IndexOf("return false;", miss)].Should().Contain("trackedImpact?.RecordShot(target, false);");
        service.Should().Contain("EffectVisualEffect(VisualEffect.Mirv_StarWars_Bolt2, nMissEffect: !hit)");
        // Double Shot rolls twice at one target; each beat shows its own roll.
        var rolls = new[] { (7u, true), (7u, false) };
        AuthoredShotBeats.ShotsOnBeat(0, 2, rolls).Should().Equal((7u, true));
        AuthoredShotBeats.ShotsOnBeat(1, 2, rolls).Should().Equal((7u, false));
        tracker.Should().Contain("public void RecordShot(uint target, bool hit) => ShotTargets.Add((target, hit));");
    }

    [Test]
    public void RifleShotIsTheNativeRifleAttack()
    {
        AbilityAnimationBinding.RifleShot.Name.Should().Be("xbowshot");
        AbilityAnimationBinding.RifleShot.Duration.Should().Be(1f);
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "design/animations/active-abilities.json"))) return directory.FullName;
        throw new DirectoryNotFoundException("Could not locate the animation manifest.");
    }
}
