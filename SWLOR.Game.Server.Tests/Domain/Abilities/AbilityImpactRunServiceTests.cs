using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The impact run of an ability and its sound (P5-16u5), through the part's public members over scripted neighbours: who hears the
/// sound, the order of the impact's steps, who is told the creature used an ability, and what is released when the impact fails.
/// </summary>
[TestFixture]
public class AbilityImpactRunServiceTests
{
    private const uint Activator = 1001;
    private const uint Target = 1002;
    private const uint Hearer = 1003;
    private const uint Far = 1004;
    private const uint Invalid = 0x7F000000;

    private readonly List<string> _log = new();
    private FakeNWScript _engine = null!;
    private FakePlayerPlugin _plugin = null!;
    private IDisposable _engineScope = null!;
    private IDisposable _pluginScope = null!;
    private AbilityImpactRunService _service = null!;
    private bool _recording;
    private bool _concealed;
    private bool _isPlayer;

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _recording = false;
        _concealed = false;
        _isPlayer = false;
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! != Invalid);
        _engine.SetReturnHandler("GetIsPC", args => _isPlayer || (uint)args[0]! is Hearer or Far);
        _engine.SetReturnHandler("GetDistanceBetween", args => (uint)args[1]! == Far || (uint)args[0]! == Far ? 50f : 5f);
        _engineScope = NWScriptRuntime.Override(_engine);
        _plugin = new FakePlayerPlugin();
        _pluginScope = PlayerPluginRuntime.Override(_plugin);

        var recorder = ScriptedProxy.Create<ICombatRecorderService>(out var recorderProxy);
        recorderProxy
            .On("get_IsRecording", args => _recording)
            .On("BeginAbilityAttribution", args =>
            {
                _log.Add("Attribution");
                return default(CombatRecordAttributionScope);
            });

        var stealth = ScriptedProxy.Create<IStealthService>(out var stealthProxy);
        stealthProxy.On("IsConcealed", args => _concealed);

        var lifecycle = ScriptedProxy.Create<IAbilityImpactLifecycleService>(out var lifecycleProxy);
        lifecycleProxy
            .On("BeginAbilityImpact", args => Log("Begin"))
            .On("EndAbilityImpact", args =>
            {
                _log.Add("End");
                return null;
            })
            .On("AbortAbilityImpact", args => Log("Abort"));

        var recordAbility = ScriptedProxy.Create<ICombatRecordAbilityService>(out var recordProxy);
        recordProxy.On("RecordAbilityImpact", args => Log("RecordImpact"));

        var activation = ScriptedProxy.Create<ICombatAbilityActivationService>(out var activationProxy);
        activationProxy.On("ApplyAbilityActivatedEffects", args => Log("ActivatedEffects"));

        var riders = ScriptedProxy.Create<ICombatAbilityHitRidersService>(out var ridersProxy);
        ridersProxy.On("ApplyAbilityImpactEffects", args => Log("Riders"));

        var mimicry = ScriptedProxy.Create<IMimicryWitnessService>(out var mimicryProxy);
        mimicryProxy.On("OnCreatureAbilityUsed", args => Log($"Witness:{args[0]}:{args[1]}"));

        var resources = ScriptedProxy.Create<ICombatResourcesService>(out var resourcesProxy);
        resourcesProxy.On("CompleteAbilityStaminaCostContext", args => Log("CompleteStamina"));

        var melee = ScriptedProxy.Create<IMeleeTechniqueService>(out var meleeProxy);
        meleeProxy.On("AbortActivation", args => Log("AbortTechnique"));

        _service = new AbilityImpactRunService(recorder, stealth, lifecycle, recordAbility, activation, riders, mimicry, resources, melee);
    }

    [TearDown]
    public void TearDown()
    {
        _pluginScope.Dispose();
        _engineScope.Dispose();
    }

    private object? Log(string entry)
    {
        _log.Add(entry);
        return null;
    }

    private AbilityDetail Ability(Action? impact = null) => new()
    {
        Name = "Probe",
        ImpactSound = "probe_hit",
        ImpactAction = (_, _, _, _) =>
        {
            _log.Add("Impact");
            impact?.Invoke();
        }
    };

    [TestCase(Invalid, "probe_hit")]
    [TestCase(Activator, "")]
    [TestCase(Activator, "  ")]
    [TestCase(Activator, null)]
    public void No_sound_plays_for_an_invalid_activator_or_a_blank_sound(uint activator, string? resref)
    {
        _service.PlayAbilitySound(activator, resref!);

        _plugin.CallsTo("PlaySound").Should().BeEmpty();
        _engine.CountOf("GetNearestCreature").Should().Be(0);
    }

    [Test]
    public void A_player_hears_its_own_ability_and_a_hidden_player_is_heard_by_nobody_else()
    {
        _isPlayer = true;
        _concealed = true;

        _service.PlayAbilitySound(Activator, "probe_hit");

        _plugin.CallsTo("PlaySound").Select(call => (uint)call.Arguments[0]!).Should().Equal(Activator);
        _engine.CountOf("GetNearestCreature").Should().Be(0);
    }

    [Test]
    public void Players_within_hearing_range_hear_the_sound_and_the_walk_stops_at_the_first_one_out_of_range()
    {
        _isPlayer = false;
        _engine.SetReturnSequence("GetNearestCreature", Activator, Hearer, Far, Hearer);

        _service.PlayAbilitySound(Activator, "probe_hit");

        // The activator is not a player here, so it does not hear itself; the nearest player in range does, and the one 50 m away ends the walk.
        _plugin.CallsTo("PlaySound").Select(call => (uint)call.Arguments[0]!).Should().Equal(Hearer);
        _plugin.CallsTo("PlaySound").Single().Arguments[2].Should().Be(Activator);
        _engine.CountOf("GetNearestCreature").Should().Be(3);
    }

    [Test]
    public void The_walk_ends_when_no_player_is_left()
    {
        _engine.SetReturnSequence("GetNearestCreature", Hearer, Invalid);

        _service.PlayAbilitySound(Activator, "probe_hit");

        _plugin.CallsTo("PlaySound").Should().HaveCount(1);
        _engine.CountOf("GetNearestCreature").Should().Be(2);
    }

    [Test]
    public void An_impact_plays_its_sound_runs_through_its_lifecycle_and_applies_the_completion_effects_in_order()
    {
        _engine.SetReturnSequence("GetNearestCreature", Invalid);

        _service.ExecuteAbilityImpact(Activator, Target, FeatType.Flash1, Ability(), default);

        _log.Should().Equal(
            "Attribution", "Begin", "Impact", "End", "ActivatedEffects", "Riders", $"Witness:{Activator}:{FeatType.Flash1}", "CompleteStamina", "AbortTechnique");
    }

    [Test]
    public void A_recorded_impact_is_written_to_the_combat_record_before_the_effects()
    {
        _recording = true;
        _engine.SetReturnSequence("GetNearestCreature", Invalid);

        _service.ExecuteAbilityImpact(Activator, Target, FeatType.Flash1, Ability(), default);

        _log.Should().ContainInOrder("End", "RecordImpact", "ActivatedEffects");
    }

    [Test]
    public void A_player_using_an_ability_is_not_a_mimicry_witness_subject()
    {
        _isPlayer = true;
        _concealed = true;

        _service.ExecuteAbilityImpact(Activator, Target, FeatType.Flash1, Ability(), default);

        _log.Should().NotContain(entry => entry.StartsWith("Witness", StringComparison.Ordinal));
        _log.Should().EndWith(new[] { "CompleteStamina", "AbortTechnique" });
    }

    [Test]
    public void An_impact_that_fails_aborts_its_tracking_and_still_releases_the_stamina_context_and_the_technique()
    {
        _engine.SetReturnSequence("GetNearestCreature", Invalid);

        var run = () => _service.ExecuteAbilityImpact(
            Activator, Target, FeatType.Flash1, Ability(() => throw new InvalidOperationException("impact")), default);

        run.Should().Throw<InvalidOperationException>().WithMessage("impact");
        _log.Should().Equal("Attribution", "Begin", "Impact", "Abort", "CompleteStamina", "AbortTechnique");
    }
}
