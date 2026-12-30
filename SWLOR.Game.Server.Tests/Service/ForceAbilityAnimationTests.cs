using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Service;

public class ForceAbilityAnimationTests
{
    private static float ExpectedCast(string id, int level) => id switch
    {
        "ForcePush" or "HungerOfTheDark" or "ForceLeap" or "ForceIntercept" => 0f,
        "FuryStance" => 2f,
        "CreepingTerror" => level == 3 ? 1.5f : 1f,
        "Benevolence" or "ForceDrain" or "ForceSpark" or "GuardianWard" or "MindTrick" or
            "Renewal" or "WeakenResolve" => 1f,
        _ => 1.5f
    };

    [Test]
    public void EveryForceRankUsesTheIntendedStageWithoutChangingCastTimingOrNpcPlayback()
    {
        var entries = ActiveAbilityAnimationCatalog.Entries.Where(entry => entry.Category == "Force").ToArray();
        entries.Should().HaveCount(25);
        var definitions = typeof(IAbilityListDefinition).Assembly.GetTypes();
        foreach (var entry in entries)
        {
            var type = definitions.Single(type => type.Name == entry.Id + "AbilityDefinition");
            var abilities = ((IAbilityListDefinition)Activator.CreateInstance(type)!).BuildAbilities();
            // A shared entry also binds other skills' Force powers that reuse the motion (Espionage's Cloud Mind
            // uses Mind Trick's), so their definitions must hold the shared ranks and nothing else.
            foreach (var other in definitions.Where(other => other != type && !other.IsAbstract &&
                                                             typeof(IAbilityListDefinition).IsAssignableFrom(other)))
            {
                var shared = ((IAbilityListDefinition)Activator.CreateInstance(other)!).BuildAbilities();
                if (!shared.Keys.Any(entry.Feats.Contains))
                    continue;
                shared.Keys.Should().OnlyContain(feat => entry.Feats.Contains(feat), $"{other.Name} shares the {entry.Id} entry");
                foreach (var (feat, ability) in shared)
                    abilities.Add(feat, ability);
            }
            abilities.Keys.Should().BeEquivalentTo(entry.Feats, "every real Force rank needs a catalog binding");
            var native = abilities.ToDictionary(pair => pair.Key, pair => pair.Value.AnimationType);
            var nativeImpact = abilities.ToDictionary(pair => pair.Key, pair => pair.Value.ImpactAnimationType);
            AbilityAnimationBinding.Apply(abilities, new[] { entry });
            AbilityAnimationBinding.Apply(abilities, new[] { entry });
            foreach (var (feat, ability) in abilities)
            {
                ability.ActivationDelay(0, 0, ability.AbilityLevel).Should().Be(ExpectedCast(entry.Id, ability.AbilityLevel), entry.Id);
                ability.ImpactDelay.Should().Be(entry.Id == "ForceLeap" ? 1f : 0f,
                    "Force Leap resolves its damage when the leap lands");
                ability.IsChanneled.Should().BeFalse("current Force effects are timed effects, not caster channels");
                ability.PreviewAnimation.Should().BeSameAs(entry.Clip);
                ability.QueuedAttackAnimation.Should().BeNull();
                AbilityAnimationBinding.ActivationClip(ability, false, 0).Should().BeNull();
                AbilityAnimationBinding.ImpactClip(ability, false).Should().BeNull();
                // Throw Lightsaber has no native cast gesture of its own, so creatures without its clip borrow the shared one.
                AbilityAnimationBinding.ActivationType(ability, false, 0).Should().Be(
                    entry.Id == "ThrowLightsaber" ? Animation.CastOutAnimation : native[feat]);
                ability.ImpactAnimationType.Should().Be(nativeImpact[feat]);

                if (entry.Id is "ForceLeap" or "ForceIntercept" or "ForceLightning")
                {
                    ability.AuthoredAnimation.Should().BeNull("native movement and Lightning choreography must remain authoritative");
                    ability.AuthoredImpactAnimation.Should().BeNull();
                    ability.UsesImmediateAuthoredAnimation.Should().BeFalse();
                    ability.UsesAuthoredImpactAnimation.Should().BeFalse();
                    if (entry.Id is "ForceLeap" or "ForceIntercept")
                        ability.PreservesNativeAnimationChoreography.Should().BeTrue();
                    if (entry.Id == "ForceLightning")
                    {
                        ability.ImpactAnimationType.Should().Be(Animation.CastOutAnimation);
                        ability.ImmediateNativeImpactAnimationDuration.Should().Be(3f,
                            "master Lightning plays the native CastOut gesture for three seconds at impact");
                    }
                }
                else
                {
                    ability.UsesImmediateAuthoredAnimation.Should().BeTrue(entry.Id);
                    AbilityAnimationBinding.ActivationClip(ability, true, 0).Should().BeSameAs(entry.Clip,
                        "instant and shortened casts still play the one-shot without extending their action queue");
                    ability.AuthoredImpactAnimation.Should().BeNull();
                    ability.UsesAuthoredImpactAnimation.Should().BeFalse();
                }
            }
        }
    }

    private static readonly string[] CastGestures =
    {
        "ForceBurst", "RadiantLance", "ForceJudgment", "EclipseOfResolve", "ForceChoke", "ForceDrain", "ForceSpark",
        "MindTrick", "CloudMind", "NightmareField", "WeakenResolve"
    };

    [TestCase("ForceBurst", 1f)]
    [TestCase("RadiantLance", 1.1f)]
    [TestCase("ForceJudgment", 1.3f)]
    [TestCase("EclipseOfResolve", 1.65f)]
    [TestCase("ForceChoke", 1.45f)]
    [TestCase("ForceDrain", .7f)]
    [TestCase("ForceSpark", .6f)]
    [TestCase("MindTrick", 1.05f)]
    [TestCase("CloudMind", 1.05f)]
    [TestCase("NightmareField", 1.7f)]
    [TestCase("WeakenResolve", 1.35f)]
    public void CastGesturesReleaseWhenTheCastEndsAndNeverReplayAtImpact(string id, float releaseSeconds)
    {
        foreach (var ability in BuildBound(id))
        {
            var cast = ability.ActivationDelay(0, 0, ability.AbilityLevel);
            var clip = AbilityAnimationBinding.ActivationClip(ability, true, cast);
            var speed = clip.PlaybackSpeed(AbilityAnimationBinding.ImmediateDuration(ability, cast)!.Value);

            (releaseSeconds / speed).Should().BeApproximately(cast, .001f, "the release pose must land as the cast ends");
            AbilityAnimationBinding.ImpactClip(ability, true).Should().BeNull();
            AbilityAnimationBinding.ActivationType(ability, false, cast).Should().Be(Animation.CastOutAnimation,
                "NPCs gesture during the cast too");
            AbilityAnimationBinding.OtherGripWindup(ability, true).Should().BeNull("nothing follows this gesture");
            ability.ImpactAnimationType.Should().Be(Animation.Invalid, "the impact must not play a second gesture");
        }

        var impact = ReadSource(id);
        CountOf(impact, "playImpactAnimation: false").Should().Be(CountOf(impact, "Ability.Apply"));
        impact.Should().NotContain("PlayAbilityImpactAnimation");
    }

    // Live modifiers leave at least 80% of a cast (Reload Tempo's 20% Haste): 1.2 of 1.5 seconds and .8 of 1. No other
    // value may release late either.
    [TestCase(3.5f)]
    [TestCase(1.2f)]
    [TestCase(.8f)]
    [TestCase(.5f)]
    [TestCase(.1f)]
    public void ShortenedAndLengthenedCastsStillReleaseExactlyAtTheirEnd(float cast)
    {
        foreach (var ability in CastGestures.Append("ThrowLightsaber").SelectMany(BuildBound))
        {
            var speed = ability.AuthoredAnimation.PlaybackSpeed(AbilityAnimationBinding.ImmediateDuration(ability, cast)!.Value);
            (ability.AuthoredAnimationReleaseSeconds!.Value / speed).Should().BeApproximately(cast, .001f, ability.Name);
            if (ability.ImpactAnimationType == Animation.Invalid)
                AbilityAnimationBinding.NativeGestureDuration(ability, cast).Should().Be(cast, "creatures without the clip gesture for the same cast");
            else
                AbilityAnimationBinding.NativeGestureDuration(ability, cast).Should().BeGreaterThan(cast, "the throw replaces the windup as the cast ends");
        }
    }

    /// <summary>
    /// An instant cast cannot reach its release with the impact, so these casts must never become instant. If this fails
    /// because content gained such a modifier, the instant release needs a design of its own.
    /// </summary>
    [Test]
    public void NoLiveModifierMakesAForceCastInstant()
    {
        var server = Path.Combine(RepositoryRoot(), "SWLOR.Game.Server");
        var sources = Directory.EnumerateFiles(server, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && Path.GetFileName(file) != "StatType.cs")
            .Select(file => (Name: Path.GetFileName(file), Text: File.ReadAllText(file))).ToArray();
        string[] Using(string name) => sources.Where(source => source.Text.Contains(name)).Select(source => source.Name).ToArray();

        // Only the readers name the stats that arm a no-delay ability, so nothing grants them.
        Using("StatType.DeflectionNextSkillAbilityNoDelay").Should().Equal("Stat.cs");
        Using("StatType.DamageTakenRecentTargetNextAbilityNoDelayChance").Should().Equal("Combat.cs");
        Using("GrantNextAbilityNoDelay(").Should().BeEquivalentTo("Combat.cs", "Stat.cs");
        Using("StatType.NextAttackNoDelay").Should().Equal("Combat.cs");
        Using("StatType.ActivationDelayFlatAdjustment").Should().BeEquivalentTo(new[] { "FoggyMindStatusEffect.cs", "UsePerkFeat.cs" },
            "Foggy Mind only lengthens casts");
        Using("new LimitedHasteStatusEffect(").Should().BeEquivalentTo("Combat.cs", "LimitedHasteStatusEffect.cs");

        var grants = sources.SelectMany(source => System.Text.RegularExpressions.Regex.Matches(source.Text,
            @"IncreasesStat\(StatType\.CriticalHitLimitedHastePercentAdjustment, (\d+)\)")).Select(match => int.Parse(match.Groups[1].Value));
        grants.Should().Equal(new[] { 20 }, "Reload Tempo alone shortens a Force cast, to 80%");
    }

    [TestCase(0f)]
    [TestCase(float.NaN)]
    public void InstantCastsPlayTheReleaseQuicklyOrLeaveItToTheThrow(float cast)
    {
        foreach (var ability in CastGestures.SelectMany(BuildBound))
        {
            ability.AuthoredAnimation.PlaybackSpeed(AbilityAnimationBinding.ImmediateDuration(ability, cast)!.Value).Should().BeApproximately(2f, .001f, ability.Name);
            AbilityAnimationBinding.NativeGestureDuration(ability, cast).Should().BeGreaterThan(0f, ability.Name);
        }
        foreach (var ability in BuildBound("ThrowLightsaber"))
        {
            AbilityAnimationBinding.ImmediateDuration(ability, cast).Should().Be(0f, "an instant throw has no windup");
            AbilityAnimationBinding.NativeGestureDuration(ability, cast).Should().Be(0f);
        }
    }

    [Test]
    public void ThrowLightsaberWindsUpDuringTheCastAndThrowsOnlyFromTheCompletedImpact()
    {
        foreach (var ability in BuildBound("ThrowLightsaber"))
        {
            AbilityAnimationBinding.ActivationClip(ability, true, 1.5f).Should().BeSameAs(ability.AuthoredAnimation);
            AbilityAnimationBinding.ActivationType(ability, false, 1.5f).Should().Be(Animation.CastOutAnimation, "creatures without the clip still gesture");
            // CastOutAnimation makes the client play the throw's flight twice, so no player or humanoid may lead into it from there.
            AbilityAnimationBinding.OtherGripWindup(ability, true).Should().BeSameAs(AbilityAnimationBinding.PointingWindup, "other grips still gesture");
            AbilityAnimationBinding.OtherGripWindup(ability, false).Should().BeNull("other models lack the clip");
            ability.ImpactAnimationType.Should().Be(Animation.SaberThrow);
            ability.AnimationEquipmentRequirement.Should().Be(AnimationEquipmentRequirement.OneHandedWithOffHand,
                "dual wielders and shield users wind up too");
        }

        var source = ReadSource("ThrowLightsaber");
        var impact = source.IndexOf("private static void ApplyThrowLightsaber(", StringComparison.Ordinal);
        source.IndexOf("FaceThrowLine(activator, target, targetLocation);", impact, StringComparison.Ordinal)
            .Should().BeInRange(impact, source.IndexOf("GetPathTargets(activator, target, targetLocation, maxTargets)", impact, StringComparison.Ordinal),
                "the throw faces the same positions the damage uses");
        CountOf(source, "PlayThrowLightsaberAnimation").Should().Be(2, "only the completed impact may throw");
        source.Should().MatchRegex(@"NamedAnimation\.ReplaceWindup\(\s*activator, \(\) => ActionPlayAnimation\(Animation\.SaberThrow, 2\), dealtDamage\(\) \? 0f : ThrowSeconds\)",
            "the windup outlasts the cast and would hold the queued throw");
        source.Should().MatchRegex(@"if \(GetIsDead\(activator\) \|\| GetCurrentHitPoints\(activator\) <= 0 \|\| Ability\.IsIncapacitated\(activator\)\)\s*\{\s*NamedAnimation\.EndWindup\(activator\);\s*return;",
            "a caster whom a target's reaction has already knocked down must not throw later");
        source.IndexOf("PlayThrowLightsaberAnimation(activator, () => dealtDamage);", impact, StringComparison.Ordinal)
            .Should().BeInRange(impact, source.IndexOf("Ability.ApplyCombatImpact(", impact, StringComparison.Ordinal),
                "damage that a target's reaction returns to the caster lands after the throw");
    }

    private static IReadOnlyCollection<AbilityDetail> BuildBound(string id)
    {
        var type = typeof(IAbilityListDefinition).Assembly.GetTypes().Single(type => type.Name == id + "AbilityDefinition");
        var abilities = ((IAbilityListDefinition)Activator.CreateInstance(type)!).BuildAbilities();
        // Cloud Mind shares Mind Trick's entry, so bind only the ranks this definition owns.
        var entry = ActiveAbilityAnimationCatalog.Entries.Single(entry => entry.Feats.Intersect(abilities.Keys).Any());
        AbilityAnimationBinding.Apply(abilities, new[] { entry with { Feats = entry.Feats.Intersect(abilities.Keys).ToArray() } });
        return abilities.Values;
    }

    private static int CountOf(string text, string value) => text.Split(value).Length - 1;

    private static string ReadSource(string id) => File.ReadAllText(Directory.GetFiles(
        Path.Combine(RepositoryRoot(), "SWLOR.Game.Server/Feature/AbilityDefinition"),
        id + "AbilityDefinition.cs", SearchOption.AllDirectories).Single());

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln"))) directory = directory.Parent;
        return directory!.FullName;
    }

    [Test]
    public void AllForceMotionsIncludingNativeGameplayExceptionsRemainSearchableInTheTester()
    {
        var entries = ActiveAbilityAnimationCatalog.Entries.Where(entry => entry.Category == "Force").ToArray();
        var previews = AnimationPreviewCatalog.CreateEntries(Array.Empty<AbilityDetail>());
        AnimationPreviewCatalog.Search("", "Force", previews).Select(entry => entry.Id)
            .Should().BeEquivalentTo(entries.Select(entry => entry.Id));
        foreach (var entry in entries)
            AnimationPreviewCatalog.Search(entry.Id, "Force", previews)
                .Should().Contain(preview => preview.Id == entry.Id && ReferenceEquals(preview.Clip, entry.Clip));
    }
}
