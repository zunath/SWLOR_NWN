using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.VisualEffect;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The presentation of a cast (P5-16u5), through the part's public member over scripted neighbours and the engine fake: the stealth
/// break, the cleared actions, the facing, the sound and casting effect, each way the cast animation is played and the telegraphs
/// the part hands back.
/// </summary>
[TestFixture]
public class AbilityCastPresentationServiceTests
{
    private const uint Activator = 1101;
    private const uint Target = 1102;
    private const uint Invalid = 0x7F000000;

    private readonly List<string> _log = new();
    private FakeNWScript _engine = null!;
    private IDisposable _engineScope = null!;
    private AbilityCastPresentationService _service = null!;
    private bool _concealed;
    private bool _isPlayer;
    private bool _stealthMode;
    private bool _areaValid;

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _concealed = false;
        _isPlayer = false;
        _stealthMode = false;
        _areaValid = false;
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is Activator or Target);
        _engine.SetReturnHandler("GetIsPC", args => _isPlayer);
        _engine.SetReturnHandler("GetActionMode", args => _stealthMode);
        _engine.SetReturnHandler("GetAreaFromLocation", args => _areaValid ? Activator : Invalid);
        _engineScope = NWScriptRuntime.Override(_engine);

        var animation = ScriptedProxy.Create<INamedAnimationService>(out var animationProxy);
        animationProxy
            .On("ReleaseForNativePlayback", args => Log("Release"))
            .On("Play", args =>
            {
                _log.Add($"Play:{((AnimationClip)args[1]!).Name}:{((float?)args[2])?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}");
                return "play-token";
            })
            .On("Queue", args => Log($"Queue:{((AnimationClip)args[1]!).Name}:{((float?)args[2])?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}"));

        var stealth = ScriptedProxy.Create<IStealthService>(out var stealthProxy);
        stealthProxy.On("IsConcealed", args => _concealed);

        var steps = ScriptedProxy.Create<IAbilityActivationStepsService>(out var stepsProxy);
        stepsProxy.On("DisplayActivationTargetingTelegraphs", args =>
        {
            _log.Add($"Telegraphs:{args[4]}");
            return new List<string> { "telegraph-1" };
        });

        var impactRun = ScriptedProxy.Create<IAbilityImpactRunService>(out var impactRunProxy);
        impactRunProxy.On("PlayAbilitySound", args => Log($"Sound:{args[1]}"));

        // The pistol animation service as the static remap reached its services before it folded in: through the container.
        var pistolAnimation = new PistolAnimationService(FacadeForwarder.For<IItemService>(), FacadeForwarder.For<INamedAnimationService>(),
            FacadeForwarder.For<ITwinPistolEquipmentService>(), FacadeForwarder.For<ICombatPairedRangedPresentationService>());
        _service = new AbilityCastPresentationService(animation, stealth, steps, impactRun, pistolAnimation);
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    private object? Log(string entry)
    {
        _log.Add(entry);
        return null;
    }

    private static Location Place() => EngineStructures.Create<Location>(1);

    private static AbilityDetail Ability() => new() { Name = "Probe", ActivationSound = "probe_cast" };

    private List<string> Present(AbilityDetail ability, float delay = 2f, uint target = Invalid) =>
        _service.ProcessAnimationAndVisualEffects(Activator, target, ability, Place(), delay);

    [Test]
    public void The_telegraphs_the_steps_part_displays_come_back_with_the_cast_delay()
    {
        Present(Ability(), 2.5f).Should().Equal("telegraph-1");

        _log.Should().Equal("Sound:probe_cast", "Telegraphs:2.5");
    }

    [Test]
    public void A_cast_breaks_stealth_unless_the_ability_keeps_it_for_its_impact()
    {
        _stealthMode = true;

        Present(Ability());

        _engine.CallsTo("SetActionMode").Should().ContainSingle()
            .Which.Arguments.Should().Equal(Activator, ActionMode.Stealth, false);

        _engine.ClearCalls();
        var keeper = Ability();
        keeper.PreservesStealthDuringActivation = true;

        Present(keeper);

        _engine.CallsTo("SetActionMode").Should().BeEmpty();
    }

    [Test]
    public void A_creature_not_in_stealth_is_left_alone()
    {
        Present(Ability());

        _engine.CallsTo("SetActionMode").Should().BeEmpty();
    }

    [TestCase(true, false)]
    [TestCase(false, true)]
    public void The_activator_stops_what_it_was_doing_and_an_npc_also_drops_its_combat_actions(bool isPlayer, bool expectedFlag)
    {
        _isPlayer = isPlayer;

        Present(Ability());
        var assigned = _engine.CallsTo("AssignCommand").First(call => (uint)call.Arguments[0]! == Activator);
        ((Action)assigned.Arguments[1]!)();

        var cleared = _engine.CallsTo("ClearAllActions").Should().ContainSingle().Subject;
        cleared.Arguments[0].Should().Be(expectedFlag);
    }

    [Test]
    public void The_activator_turns_to_face_another_target_or_else_the_location_it_targets()
    {
        Present(Ability(), target: Target);

        _engine.CallsTo("AssignCommand").Should().HaveCount(2, "the clear and the turn toward the target");
        _engine.ClearCalls();

        _areaValid = true;
        Present(Ability(), target: Activator);
        _engine.CallsTo("AssignCommand").Should().HaveCount(2, "the clear and the turn toward the location");
        _engine.ClearCalls();

        _areaValid = false;
        Present(Ability(), target: Invalid);
        _engine.CallsTo("AssignCommand").Should().HaveCount(1, "only the clear: nothing to face");
    }

    [Test]
    public void A_casting_effect_lasts_the_delay_and_a_little_more_and_a_hidden_caster_shows_none()
    {
        var ability = Ability();
        ability.ActivationVisualEffect = VisualEffect.Vfx_Dur_Aura_Blue;

        Present(ability, 3f);

        _engine.CallsTo("ApplyEffectToObject").Should().ContainSingle()
            .Which.Arguments[3].Should().BeOfType<float>().Which.Should().BeApproximately(3.2f, 0.001f);

        _engine.ClearCalls();
        _concealed = true;
        Present(ability, 3f);
        _engine.CallsTo("ApplyEffectToObject").Should().BeEmpty();
    }

    [Test]
    public void An_ability_that_is_not_casted_plays_no_cast_animation()
    {
        var ability = Ability();
        ability.ActivationType = AbilityActivationType.Weapon;
        ability.AnimationType = Animation.CastOutAnimation;

        Present(ability);

        _log.Should().NotContain(entry => entry.StartsWith("Play", StringComparison.Ordinal) || entry.StartsWith("Queue", StringComparison.Ordinal) || entry == "Release");
        _engine.CallsTo("AssignCommand").Should().HaveCount(1, "only the clear");
    }

    [Test]
    public void A_casted_ability_without_an_animation_plays_none()
    {
        var ability = Ability();
        ability.ActivationType = AbilityActivationType.Casted;
        ability.AnimationType = Animation.Invalid;

        Present(ability);

        _log.Should().NotContain("Release");
        _engine.CallsTo("AssignCommand").Should().HaveCount(1);
    }

    [Test]
    public void A_native_animation_is_played_on_the_activator_after_the_authored_pose_is_released()
    {
        var ability = Ability();
        ability.ActivationType = AbilityActivationType.Casted;
        ability.AnimationType = Animation.CastOutAnimation;

        Present(ability);

        _log.Should().Contain("Release");
        _engine.CallsTo("AssignCommand").Should().HaveCount(2, "the clear and the native animation");
    }

    [Test]
    public void A_native_animation_with_replacement_names_is_played_through_the_temporary_replacement()
    {
        var ability = Ability();
        ability.ActivationType = AbilityActivationType.Casted;
        ability.AnimationType = Animation.CastOutAnimation;
        ability.AnimationSourceAnimationName = "source";
        ability.AnimationReplacementAnimationName = "replacement";
        ability.AnimationRestoreDelaySeconds = 0.5f;

        Present(ability);

        _log.Should().Contain("Release");
        _engine.CallsTo("AssignCommand").Should().HaveCount(2, "the clear and the replacement animation");
    }

    [Test]
    public void A_skipped_gesture_with_no_native_animation_falls_back_without_occupying_the_action_queue()
    {
        var ability = Ability();
        ability.ActivationType = AbilityActivationType.Casted;
        ability.AnimationType = Animation.CastOutAnimation;
        ability.UsesImmediateAuthoredAnimation = true;
        ability.HasGeneratedAnimationBinding = true;
        ability.NativeAnimationType = Animation.Invalid;
        ability.AuthoredAnimation = new AnimationClip("gesture", 3f);
        // A player whose hands do not fit the gesture: no grip is wielded, and a two-handed gesture needs one.
        ability.AnimationEquipmentRequirement = AnimationEquipmentRequirement.TwoHanded;
        _isPlayer = true;

        Present(ability, 0.1f);

        _log.Should().Contain("Release");
        _engine.CallsTo("AssignCommand").Should().HaveCount(2, "the clear and the fallback gesture");
    }

    [Test]
    public void An_authored_clip_that_fits_the_cast_window_is_queued_for_its_own_length_or_the_window()
    {
        var ability = Ability();
        ability.ActivationType = AbilityActivationType.Casted;
        ability.AnimationType = Animation.CastOutAnimation;
        ability.AuthoredAnimation = new AnimationClip("clip", 1.5f);

        Present(ability, 3f);

        _log.Should().Contain("Queue:clip:2.8");
        _log.Should().NotContain("Release");
    }

    [Test]
    public void An_authored_clip_longer_than_the_window_is_queued_for_its_own_length()
    {
        var ability = Ability();
        ability.ActivationType = AbilityActivationType.Casted;
        ability.AnimationType = Animation.CastOutAnimation;
        ability.AuthoredAnimation = new AnimationClip("clip", 4f);

        Present(ability, 3f);

        _log.Should().Contain("Queue:clip:4");
    }

    [Test]
    public void An_immediate_authored_gesture_plays_once_for_the_part_of_the_window_it_fits()
    {
        var ability = Ability();
        ability.ActivationType = AbilityActivationType.Casted;
        ability.AnimationType = Animation.CastOutAnimation;
        ability.AuthoredAnimation = new AnimationClip("gesture", 3f);
        ability.UsesImmediateAuthoredAnimation = true;
        ability.FitsAuthoredAnimationToCastWindow = true;

        Present(ability, 2f);

        _log.Should().ContainSingle(entry => entry.StartsWith("Play:gesture:2", StringComparison.Ordinal));
    }

    [Test]
    public void An_immediate_gesture_on_an_instant_cast_releases_the_pose_for_native_playback()
    {
        var ability = Ability();
        ability.ActivationType = AbilityActivationType.Casted;
        ability.AnimationType = Animation.CastOutAnimation;
        ability.AuthoredAnimation = new AnimationClip("gesture", 3f);
        ability.UsesImmediateAuthoredAnimation = true;
        ability.FitsAuthoredAnimationToCastWindow = true;

        Present(ability, 0f);

        _log.Should().Contain("Release");
        _log.Should().NotContain(entry => entry.StartsWith("Play:", StringComparison.Ordinal));
    }
}
