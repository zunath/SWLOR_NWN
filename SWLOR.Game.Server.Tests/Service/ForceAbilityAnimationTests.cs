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
                AbilityAnimationBinding.ActivationType(ability, false, 0).Should().Be(native[feat]);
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
            ability.ImpactAnimationType.Should().Be(Animation.Invalid, "the impact must not play a second gesture");
        }

        var impact = ReadSource(id);
        CountOf(impact, "playImpactAnimation: false").Should().Be(CountOf(impact, "Ability.Apply"));
        impact.Should().NotContain("PlayAbilityImpactAnimation");
    }

    [TestCase(.75f, .75f)]
    [TestCase(.1f, .5f)]
    [TestCase(0f, .5f)]
    [TestCase(float.NaN, .5f)]
    public void ShortenedCastsReleaseWithThemUpToDoubleSpeed(float cast, float expectedRelease)
    {
        var ability = BuildBound("ForceBurst").Single();
        var speed = ability.AuthoredAnimation.PlaybackSpeed(AbilityAnimationBinding.ImmediateDuration(ability, cast)!.Value);
        (1f / speed).Should().BeApproximately(expectedRelease, .001f);
    }

    [Test]
    public void ThrowLightsaberWindsUpDuringTheCastAndThrowsJustBeforeItEnds()
    {
        foreach (var ability in BuildBound("ThrowLightsaber"))
        {
            const float cast = 1.5f;
            ability.CastReleaseAction.Should().NotBeNull();
            ability.CastReleaseLeadSeconds.Should().Be(.2f);
            var clip = AbilityAnimationBinding.ActivationClip(ability, true, cast);
            var speed = clip.PlaybackSpeed(AbilityAnimationBinding.ImmediateDuration(ability, cast)!.Value);
            (ability.AuthoredAnimationReleaseSeconds!.Value / speed).Should().BeApproximately(
                cast - ability.CastReleaseLeadSeconds, .001f, "the cocked pose hands over to the native throw");
            AbilityAnimationBinding.ImmediateDuration(ability, .2f).Should().Be(0f, "a cast this short only throws");
            ability.ImpactAnimationType.Should().Be(Animation.SaberThrow);
        }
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

    private static string ReadSource(string id)
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln"))) directory = directory.Parent;
        return File.ReadAllText(Directory.GetFiles(
            Path.Combine(directory!.FullName, "SWLOR.Game.Server/Feature/AbilityDefinition"),
            id + "AbilityDefinition.cs", SearchOption.AllDirectories).Single());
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
