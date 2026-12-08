using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The order of every call a cast makes, through the engine fake (P5-16u5): each scenario starts a cast through the use entry and
/// runs the delayed actions it scheduled, and the transcript is every engine call in order (with the ids the cast generates
/// masked) followed by the calls its neighbours answered. The text was recorded at the base of the cast split, where the cast was
/// one method of <c>UsePerkFeat</c>, and the split must not change it: the cast parts call the same things in the same order.
/// Regenerate only for a deliberate change (<c>SWLOR_UPDATE_SNAPSHOTS=1</c>).
/// </summary>
[TestFixture]
public class AbilityCastTranscriptTests
{
    private const uint Caster = 911;
    private const uint Target = 912;
    private const FeatType Feat = FeatType.Flash1;
    private const string GoldenPath = "SWLOR.Game.Server.Tests/Fixtures/CastTranscripts/AbilityCast.txt";

    private readonly List<string> _log = new();
    private FacadeContainer _facades = null!;
    private IDisposable _scope = null!;
    private IDisposable _engineScope = null!;
    private FakeNWScript _engine = null!;
    private Dictionary<FeatType, AbilityDetail> _catalog = null!;
    private bool _companionAuthorized = true;

    // The use entry, read from the fixture's own container (owner decision 9 of the static helper map).
    private IAbilityUseService AbilityUse => _facades.Get<IAbilityUseService>();

    [SetUp]
    public void SetUp()
    {
        _log.Clear();
        _companionAuthorized = true;
        _facades = new FacadeContainer(services =>
        {
            services.Replace(ServiceDescriptor.Singleton(Recast()));
            services.Replace(ServiceDescriptor.Singleton(Activity()));
            services.Replace(ServiceDescriptor.Singleton(Companions()));
            services.Replace(ServiceDescriptor.Singleton(CompanionTargets()));
        });
        _scope = _facades.Install();
        ((AIAttackResumeService)_facades.Get<IAIAttackResumeService>()).RegisterAttackResume();
        _engine = new FakeNWScript();
        _ = new LocalVariables(_engine);
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is Caster or Target);
        _engine.SetReturn("GetCurrentHitPoints", 50);
        _engine.SetReturn("GetCommandable", true);
        _engine.SetReturn("LineOfSightObject", true);
        _engine.SetReturn("LineOfSightVector", true);
        _engine.SetReturnHandler("GetIsReactionTypeHostile", args => (uint)args[0]! == Target && (uint)args[1]! == Caster);
        _engine.SetReturn("GetHasFeat", true);
        _engineScope = NWScriptRuntime.Override(_engine);
        _catalog = (Dictionary<FeatType, AbilityDetail>)_facades.Get<IAbilityCatalogService>().GetAllAbilityDetails();
    }

    [TearDown]
    public void TearDown()
    {
        _engineScope.Dispose();
        _scope.Dispose();
        _facades.Dispose();
    }

    private IRecastService Recast()
    {
        var recast = ScriptedProxy.Create<IRecastService>(out var proxy);
        proxy.On("IsOnRecastDelay", args =>
            {
                _log.Add("IsOnRecastDelay");
                return (false, string.Empty);
            })
            .On("ApplyRecastDelay", args =>
            {
                _log.Add($"ApplyRecastDelay:{args[2]}");
                return null;
            });
        return recast;
    }

    private IActivityService Activity()
    {
        var activity = ScriptedProxy.Create<IActivityService>(out var proxy);
        proxy.On("IsBusy", args => false)
            .On("SetBusy", args =>
            {
                _log.Add("SetBusy");
                return null;
            })
            .On("ClearBusy", args =>
            {
                _log.Add("ClearBusy");
                return null;
            });
        return activity;
    }

    private ICompanionControlService Companions()
    {
        var companions = ScriptedProxy.Create<ICompanionControlService>(out var proxy);
        proxy.On("TryProcessPendingDefensiveReaction", args => false)
            .On("ResumeModePosition", args => null);
        return companions;
    }

    private ICompanionTargetAuthorityService CompanionTargets()
    {
        var targets = ScriptedProxy.Create<ICompanionTargetAuthorityService>(out var proxy);
        proxy.On("IsRegisteredCompanion", args => (uint)args[0]! == Caster)
            .On("PeekAuthorizedTarget", args => AbilityBench.ObjectInvalid)
            .On("IsHostileAbilityTargetAuthorized", args => _companionAuthorized);
        return targets;
    }

    private AbilityDetail Probe(float delay = 0f) => new()
    {
        Name = "Probe",
        ActivationType = AbilityActivationType.Casted,
        EffectiveLevelPerkType = PerkType.Invalid,
        SkillType = SkillType.Force,
        MaxRange = 30f,
        CustomValidation = (_, _, _, _) =>
        {
            _log.Add("CustomValidation");
            return string.Empty;
        },
        ActivationDelay = (_, _, _) =>
        {
            _log.Add("ActivationDelay");
            return delay;
        },
        RecastDelay = _ =>
        {
            _log.Add("RecastDelay");
            return 12f;
        },
        ActivationAction = (_, _, _, _) =>
        {
            _log.Add("ActivationAction");
            return true;
        },
        ImpactAction = (_, _, _, _) => _log.Add("Impact")
    };

    private void RunDelayed(float seconds)
    {
        var call = _engine.CallsTo("DelayCommand").Last(entry => (float)entry.Arguments[0]! == seconds);
        ((Action)call.Arguments[1]!)();
    }

    private static Location Nowhere() => EngineStructures.Create<Location>(0);

    private readonly StringBuilder _text = new();

    private void Section(string name, Action scenario)
    {
        TearDown();
        SetUp();
        scenario();
        _text.AppendLine($"== {name}");
        foreach (var call in _engine.Calls)
            _text.AppendLine(Format(call));
        _text.AppendLine("-- neighbours");
        foreach (var entry in _log)
            _text.AppendLine(entry);
    }

    // The cast generates a GUID per activation and stamps the hostile ability delay with the clock; both are masked.
    private static string Format(RecordedCall call) =>
        Regex.Replace(
            Regex.Replace(
                $"{call.Member}({string.Join(", ", call.Arguments.Select(Describe))})",
                "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}",
                "<id>"),
            @"\d{4}-\d{2}-\d{2}T[\d:.]+Z",
            "<time>");

    private static string Describe(object? argument) => argument switch
    {
        null => "null",
        string text => "\"" + text + "\"",
        Delegate => "<delegate>",
        System.Collections.IEnumerable list when argument is not string =>
            "[" + string.Join(", ", list.Cast<object?>().Select(Describe)) + "]",
        _ => Convert.ToString(argument, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty
    };

    [Test]
    public void The_cast_makes_the_same_calls_in_the_same_order_as_the_single_method_it_replaced()
    {
        Section("instant", () =>
        {
            _catalog[Feat] = Probe();
            AbilityUse.TryUseAbility(Caster, Target, Feat, Nowhere()).Should().BeTrue();
            RunDelayed(0f);
        });
        Section("casted two seconds", () =>
        {
            _catalog[Feat] = Probe(2f);
            AbilityUse.TryUseAbility(Caster, Target, Feat, Nowhere()).Should().BeTrue();
            RunDelayed(2f);
        });
        Section("channelled three seconds", () =>
        {
            var ability = Probe(3f);
            ability.IsChanneled = true;
            _catalog[Feat] = ability;
            AbilityUse.TryUseAbility(Caster, Target, Feat, Nowhere()).Should().BeTrue();
            RunDelayed(3f);
        });
        Section("activation action declines (a stance toggled off)", () =>
        {
            var ability = Probe();
            ability.ActivationAction = (_, _, _, _) =>
            {
                _log.Add("ActivationAction");
                return false;
            };
            _catalog[Feat] = ability;
            AbilityUse.TryUseAbility(Caster, Target, Feat, Nowhere()).Should().BeTrue();
        });
        Section("delayed impact", () =>
        {
            var ability = Probe();
            ability.ImpactDelay = 1.5f;
            _catalog[Feat] = ability;
            AbilityUse.TryUseAbility(Caster, Target, Feat, Nowhere()).Should().BeTrue();
            RunDelayed(0f);
            RunDelayed(1.5f);
        });
        Section("delayed impact whose target moved away", () =>
        {
            var ability = Probe();
            ability.ImpactDelay = 1.5f;
            _catalog[Feat] = ability;
            AbilityUse.TryUseAbility(Caster, Target, Feat, Nowhere()).Should().BeTrue();
            RunDelayed(0f);
            _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is Caster);
            RunDelayed(1.5f);
        });
        Section("delayed impact released before it lands", () =>
        {
            var ability = Probe();
            ability.ImpactDelay = 1.5f;
            _catalog[Feat] = ability;
            AbilityUse.TryUseAbility(Caster, Target, Feat, Nowhere()).Should().BeTrue();
            RunDelayed(0f);
            _facades.Get<IAbilityInterruptionService>().InterruptAbilityActivation(Caster).Should().BeTrue();
            RunDelayed(1.5f);
        });
        Section("interrupted mid-cast", () =>
        {
            _catalog[Feat] = Probe(2f);
            AbilityUse.TryUseAbility(Caster, Target, Feat, Nowhere()).Should().BeTrue();
            _facades.Get<IAbilityInterruptionService>().InterruptAbilityActivation(Caster).Should().BeTrue();
            RunDelayed(2f);
        });
        Section("refused at completion", () =>
        {
            var ability = Probe(2f);
            _catalog[Feat] = ability;
            AbilityUse.TryUseAbility(Caster, Target, Feat, Nowhere()).Should().BeTrue();
            ability.CustomValidation = (_, _, _, _) => "Not any more.";
            RunDelayed(2f);
        });
        Section("caster died during the cast", () =>
        {
            _catalog[Feat] = Probe(2f);
            AbilityUse.TryUseAbility(Caster, Target, Feat, Nowhere()).Should().BeTrue();
            _engine.SetReturn("GetCurrentHitPoints", 0);
            RunDelayed(2f);
        });
        Section("hostile ability of a companion whose target is no longer authorized", () =>
        {
            var ability = Probe(2f);
            ability.IsHostileAbility = true;
            _catalog[Feat] = ability;
            AbilityUse.TryUseAbility(Caster, Target, Feat, Nowhere()).Should().BeTrue();
            _companionAuthorized = false;
            RunDelayed(2f);
        });

        BuilderGolden.Assert(_text.ToString());
    }

    private static class BuilderGolden
    {
        public static void Assert(string text) => CombatTranscriptBench.AssertGolden(GoldenPath, text.Replace("\r\n", "\n"));
    }
}
