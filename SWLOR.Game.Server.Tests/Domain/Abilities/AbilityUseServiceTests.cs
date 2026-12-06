using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The use entry of an ability (P5-16u6 of the UsePerkFeat split map): <c>TryUseAbility</c>, its hostile ability delay hold and
/// its target resolution, moved from <c>UsePerkFeat</c>, and the automatic cast moved from the quick cast service, through
/// scripted neighbours that write each call into one ordered log. The engine and the NWNX events plugin are recording fakes and
/// the clock is frozen, so the shared hostile ability delay is read from a creature local the fake keeps.
/// </summary>
[TestFixture]
public class AbilityUseServiceTests
{
    private const uint ObjectInvalid = 0x7F000000;
    private const uint Activator = 701;
    private const uint Target = 702;
    private const uint AttackTarget = 703;
    private const uint Area = 500;
    private const FeatType Feat = (FeatType)9301;
    private const string HeldPressName = "HELD_HOSTILE_ABILITY_PRESS";

    private static readonly DateTime Now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    private readonly List<string> _calls = new();
    private readonly List<IDisposable> _scopes = new();
    private readonly Dictionary<FeatType, AbilityDetail> _abilities = new();
    private FakeNWScript _engine = null!;
    private FakeEventsPlugin _events = null!;
    private LocalVariables _locals = null!;
    private DateTime _now;
    private bool _canUse;
    private bool _recording;
    private bool _queueResult;
    private int _perkLevel;
    private BuildMessageDelegate? _message;
    private nint _checkedAt;
    private nint _startedAt;
    private InMemoryDBService _db = null!;
    private AbilityUseService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _calls.Clear();
        _abilities.Clear();
        _now = Now;
        _canUse = true;
        _recording = false;
        _queueResult = true;
        _perkLevel = 4;
        _message = null;
        _checkedAt = 0;
        _startedAt = 0;

        _engine = new FakeNWScript();
        _locals = new LocalVariables(_engine);
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is Activator or Target or AttackTarget);
        _engine.SetReturn("GetAttackTarget", ObjectInvalid);
        _engine.SetReturnHandler("GetLocation", args => EngineStructures.Create<Location>((nint)(uint)args[0]!));
        _engine.SetReturn("GetIsDM", false);
        _engine.SetReturn("GetIsPC", true);
        _engine.SetReturn("GetIsDMPossessed", false);
        _engine.SetReturnHandler("GetObjectUUID", args => $"uuid-{(uint)args[0]!}");
        _engine.SetReturn("GetIsDead", false);
        _engine.SetReturn("GetCurrentHitPoints", 50);
        _engine.SetReturn("GetArea", Area);
        _engine.SetReturn("GetIsReactionTypeHostile", true);
        _scopes.Add(NWScriptRuntime.Override(_engine));
        _events = new FakeEventsPlugin();
        _scopes.Add(EventsPluginRuntime.Override(_events));
        _scopes.Add(Clock.OverrideForTests(() => _now));

        _db = new InMemoryDBService().With(new Player { Id = $"uuid-{Activator}", Settings = new PlayerSettings() });
        _service = Build(new QuickCastService(_db, Catalog()));
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var scope in _scopes)
            scope.Dispose();
        _scopes.Clear();
    }

    private AbilityUseService Build(IQuickCastService quickCast) => new(
        Catalog(),
        ScriptedService.Create<IPerkService>(_calls, (member, _) => member == "GetPerkLevel" ? _perkLevel : null),
        ScriptedService.Create<IAbilityActivationService>(_calls, (member, args) => member switch
        {
            "CanUseAbility" => Checked(args),
            "GetLastActivationDenialReason" => "On recast.",
            _ => null
        }),
        ScriptedService.Create<ICombatRecorderService>(_calls, (member, _) => member == "get_IsRecording" ? _recording : null),
        ScriptedService.Create<ICombatRecordAbilityService>(_calls),
        ScriptedService.Create<IMessagingService>(_calls, (member, args) =>
        {
            if (member == "SendMessageNearbyToPlayers" && args[1] is BuildMessageDelegate build)
                _message = build;
            return null;
        }),
        ScriptedService.Create<IPlayerNameService>(_calls, (member, args) => member == "GetDisplayName" ? $"name{args[1]}" : null),
        ScriptedService.Create<IAbilityWeaponUseService>(_calls, (member, _) => member == "QueueReadiedWeaponAbility" ? _queueResult : null),
        ScriptedService.Create<IAbilityCastStartService>(_calls, Started),
        quickCast);

    // A location prints as its type name, so the handle of the location a check or a cast received is kept to tell them apart.
    private object Checked(object?[] args)
    {
        _checkedAt = ((Location)args[4]!).Handle;
        return _canUse;
    }

    private object? Started(string member, object?[] args)
    {
        if (member == "ActivateAbility")
            _startedAt = ((Location)args[4]!).Handle;
        return null;
    }

    // The registry the use entry and the automatic cast read; its calls are not logged, so the log holds what the entry decides.
    private IAbilityCatalog Catalog()
    {
        var catalog = ScriptedProxy.Create<IAbilityCatalog>(out var proxy);
        proxy.On("IsFeatRegistered", args => _abilities.ContainsKey((FeatType)args[0]!))
            .On("GetAbilityDetail", args => _abilities[(FeatType)args[0]!]);
        return catalog;
    }

    private AbilityDetail Ability(
        AbilityActivationType type = AbilityActivationType.Casted,
        bool hostile = false,
        bool displaysMessage = true,
        bool usesAttackTarget = false,
        PerkType perk = PerkType.Invalid)
    {
        var ability = new AbilityDetail
        {
            Name = "Probe I",
            ActivationType = type,
            IsHostileAbility = hostile,
            DisplaysActivationMessage = displaysMessage,
            UsesActiveAttackTarget = usesAttackTarget,
            EffectiveLevelPerkType = perk,
            IsSingleTargetAbility = true,
            RequiresTarget = true,
            AllowsSelfQuickCast = true
        };
        _abilities[Feat] = ability;
        return ability;
    }

    private static Location Place(uint id) => EngineStructures.Create<Location>((nint)id);

    private List<string> Names() => _calls.Select(call => call[..call.IndexOf('(')]).ToList();

    [Test]
    public void A_feat_without_an_ability_is_not_used_and_the_event_is_left_alone()
    {
        _service.TryUseAbility(Activator, Target, Feat, Place(1), skipNativeEvent: true).Should().BeFalse();

        _calls.Should().BeEmpty();
        _events.CountOf("SkipEvent").Should().Be(0);
    }

    [TestCase(true, 1)]
    [TestCase(false, 0)]
    public void The_native_event_is_skipped_only_when_asked(bool skip, int expected)
    {
        Ability();

        _service.TryUseAbility(Activator, Target, Feat, Place(1), skip).Should().BeTrue();

        _events.CountOf("SkipEvent").Should().Be(expected);
    }

    [Test]
    public void A_cast_on_another_creature_is_announced_with_its_target_and_started()
    {
        var ability = Ability();
        var location = Place(1);

        _service.TryUseAbility(Activator, Target, Feat, location).Should().BeTrue();

        Names().Should().Equal("CanUseAbility", "SendMessageNearbyToPlayers", "ActivateAbility");
        _calls[0].Should().Be($"CanUseAbility({Activator}, {Target}, {Feat}, 1, {location})");
        _calls[2].Should().Be($"ActivateAbility({Activator}, {Target}, {Feat}, {ability}, {location})");
        _message!(900).Should().Be($"name{Activator} readies Probe I on name{Target}.");
    }

    [TestCase(Activator)]
    [TestCase(ObjectInvalid)]
    public void A_cast_on_the_activator_or_on_no_creature_is_announced_without_a_target(uint target)
    {
        Ability();

        _service.TryUseAbility(Activator, target, Feat, Place(1)).Should().BeTrue();

        Names().Should().Equal("CanUseAbility", "SendMessageNearbyToPlayers", "ActivateAbility");
        _message!(900).Should().Be($"name{Activator} readies Probe I.");
    }

    [Test]
    public void A_cast_that_hides_its_activation_message_is_started_without_telling_players()
    {
        Ability(displaysMessage: false);

        _service.TryUseAbility(Activator, Target, Feat, Place(1)).Should().BeTrue();

        Names().Should().Equal("CanUseAbility", "ActivateAbility");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void A_weapon_ability_that_may_be_used_is_handed_to_the_weapon_use_step_which_answers(bool answer)
    {
        var ability = Ability(AbilityActivationType.Weapon);
        var location = Place(1);
        _queueResult = answer;

        _service.TryUseAbility(Activator, Target, Feat, location).Should().Be(answer);

        _calls.Should().Equal(
            $"CanUseAbility({Activator}, {Target}, {Feat}, 1, {location})",
            $"QueueReadiedWeaponAbility({Activator}, {Target}, {Feat}, {location}, {ability})");
    }

    [TestCase(AbilityActivationType.Casted)]
    [TestCase(AbilityActivationType.Weapon)]
    public void A_refused_ability_is_recorded_while_a_recording_runs(AbilityActivationType type)
    {
        var ability = Ability(type);
        _canUse = false;
        _recording = true;

        _service.TryUseAbility(Activator, Target, Feat, Place(1)).Should().BeFalse();

        Names().Should().Equal("CanUseAbility", "get_IsRecording", "GetLastActivationDenialReason", "RecordAbilityDenied");
        _calls[3].Should().Be($"RecordAbilityDenied({Activator}, {Target}, {ability}, {Feat}, On recast., False)");
    }

    [Test]
    public void A_refused_ability_is_not_recorded_while_no_recording_runs()
    {
        Ability();
        _canUse = false;

        _service.TryUseAbility(Activator, Target, Feat, Place(1)).Should().BeFalse();

        Names().Should().Equal("CanUseAbility", "get_IsRecording");
    }

    [Test]
    public void The_effective_level_is_the_perk_level_of_the_ability_s_perk()
    {
        Ability(perk: PerkType.ForceLightning);
        var location = Place(1);

        _service.TryUseAbility(Activator, Target, Feat, location);

        _calls[0].Should().Be($"GetPerkLevel({Activator}, {PerkType.ForceLightning})");
        _calls[1].Should().Be($"CanUseAbility({Activator}, {Target}, {Feat}, 4, {location})");
    }

    [Test]
    public void An_ability_on_the_active_attack_target_uses_that_target_and_its_location()
    {
        var ability = Ability(usesAttackTarget: true);
        _engine.SetReturn("GetAttackTarget", AttackTarget);

        _service.TryUseAbility(Activator, Target, Feat, Place(1));

        _calls[0].Should().Be($"CanUseAbility({Activator}, {AttackTarget}, {Feat}, 1, {Place(AttackTarget)})");
        _calls[^1].Should().Be($"ActivateAbility({Activator}, {AttackTarget}, {Feat}, {ability}, {Place(AttackTarget)})");
        _checkedAt.Should().Be((nint)AttackTarget, "the check reads the attack target's location");
        _startedAt.Should().Be((nint)AttackTarget, "the cast starts at the attack target's location");
    }

    [Test]
    public void An_ability_on_the_active_attack_target_without_one_has_no_target_and_keeps_the_location()
    {
        Ability(usesAttackTarget: true);
        var location = Place(1);

        _service.TryUseAbility(Activator, Target, Feat, location);

        _calls[0].Should().Be($"CanUseAbility({Activator}, {ObjectInvalid}, {Feat}, 1, {location})");
        _checkedAt.Should().Be((nint)1, "the location the player chose is kept");
        _message!(900).Should().Be($"name{Activator} readies Probe I.");
    }

    [Test]
    public void HoldForHostileAbilityDelay_lets_a_hostile_ability_outside_the_delay_through_and_starts_the_delay()
    {
        Ability(hostile: true);

        _service.TryUseAbility(Activator, Target, Feat, Place(1)).Should().BeTrue();

        Names().Should().Equal("CanUseAbility", "SendMessageNearbyToPlayers", "ActivateAbility");
        _locals.Int(Activator, HeldPressName).Should().Be(1);
        HostileAbilityDelay.GetRemainingSeconds(Activator).Should().BeApproximately(HostileAbilityDelay.Seconds, 0.001f);
        _engine.CountOf("DelayCommand").Should().Be(0);
    }

    [Test]
    public void HoldForHostileAbilityDelay_holds_a_hostile_press_inside_the_delay_and_uses_it_when_the_delay_ends()
    {
        var ability = Ability(hostile: true);
        var location = Place(1);
        _service.TryUseAbility(Activator, Target, Feat, location);
        _calls.Clear();
        _now = Now.AddSeconds(0.2);

        _service.TryUseAbility(Activator, Target, Feat, location).Should().BeTrue("the press is held");

        Names().Should().Equal("CanUseAbility");
        _locals.Int(Activator, HeldPressName).Should().Be(2);
        var delayed = RunAssigned();
        delayed.Delay.Should().BeApproximately(0.3f, 0.001f);

        _calls.Clear();
        _now = Now.AddSeconds(0.5);
        delayed.Action();

        Names().Should().Equal("CanUseAbility", "SendMessageNearbyToPlayers", "ActivateAbility");
        _calls[^1].Should().Be($"ActivateAbility({Activator}, {Target}, {Feat}, {ability}, {location})");
    }

    [Test]
    public void HoldForHostileAbilityDelay_holds_a_hostile_weapon_press_inside_the_delay_and_queues_it_when_the_delay_ends()
    {
        var ability = Ability(AbilityActivationType.Weapon, hostile: true);
        var location = Place(1);
        _service.TryUseAbility(Activator, Target, Feat, location);
        _calls.Clear();
        _now = Now.AddSeconds(0.2);

        _service.TryUseAbility(Activator, Target, Feat, location).Should().BeTrue("the press is held");

        Names().Should().Equal("CanUseAbility");
        var delayed = RunAssigned();

        _calls.Clear();
        _now = Now.AddSeconds(0.5);
        delayed.Action();

        _calls.Should().Equal(
            $"CanUseAbility({Activator}, {Target}, {Feat}, 1, {location})",
            $"QueueReadiedWeaponAbility({Activator}, {Target}, {Feat}, {location}, {ability})");
    }

    [Test]
    public void HoldForHostileAbilityDelay_drops_a_held_press_that_a_later_press_replaced()
    {
        Ability(hostile: true);
        _service.TryUseAbility(Activator, Target, Feat, Place(1));
        _now = Now.AddSeconds(0.1);
        _service.TryUseAbility(Activator, Target, Feat, Place(1));
        var first = RunAssigned();
        _service.TryUseAbility(Activator, Target, Feat, Place(1));
        _calls.Clear();

        first.Action();

        _calls.Should().BeEmpty("the third press replaced the second one");
        _locals.Int(Activator, HeldPressName).Should().Be(3);
    }

    [Test]
    public void HoldForHostileAbilityDelay_leaves_an_ability_that_is_not_hostile_alone()
    {
        Ability(hostile: false);

        _service.TryUseAbility(Activator, Target, Feat, Place(1)).Should().BeTrue();

        _locals.Int(Activator, HeldPressName).Should().Be(0);
        HostileAbilityDelay.GetRemainingSeconds(Activator).Should().Be(0f);
    }

    [Test]
    public void HoldForHostileAbilityDelay_holds_a_refused_hostile_press_only_after_the_checks_pass()
    {
        Ability(AbilityActivationType.Weapon, hostile: true);
        _canUse = false;

        _service.TryUseAbility(Activator, Target, Feat, Place(1)).Should().BeFalse();

        _locals.Int(Activator, HeldPressName).Should().Be(0, "a refused use neither holds nor starts the delay");
    }

    [Test]
    public void TryCast_on_the_use_part_reads_the_quick_cast_settings_and_uses_a_support_ability_on_the_caster()
    {
        var (alias, original) = QuickCastFeatMap.Originals.First();
        var ability = Ability();
        _abilities[original] = ability;
        _abilities.Remove(Feat);
        _db.Get<Player>($"uuid-{Activator}").Settings.SelfQuickCastEnabled = true;
        var creature = new FakeCreaturePlugin();
        creature.SetReturnHandler("GetKnowsFeat", args => (FeatType)args[1]! == original);
        _scopes.Add(CreaturePluginRuntime.Override(creature));
        var service = new TestCastSeams(this);

        service.TryCast(Activator, alias, out var error).Should().BeTrue();

        error.Should().BeEmpty();
        Names().Should().Equal("CanUseAbility", "SendMessageNearbyToPlayers", "ActivateAbility");
        _calls[0].Should().Be($"CanUseAbility({Activator}, {Activator}, {original}, 1, {Place(Activator)})");
        _calls[2].Should().Be($"ActivateAbility({Activator}, {Activator}, {original}, {ability}, {Place(Activator)})");
        _checkedAt.Should().Be((nint)Activator, "the cast starts at the caster's own location");
    }

    [Test]
    public void TryCast_on_the_use_part_uses_a_hostile_ability_on_the_queued_attack_target()
    {
        var (alias, original) = QuickCastFeatMap.Originals.First();
        var ability = Ability(hostile: true);
        _abilities[original] = ability;
        _abilities.Remove(Feat);
        _db.Get<Player>($"uuid-{Activator}").Settings.EnemyQuickCastEnabled = true;
        var creature = new FakeCreaturePlugin();
        creature.SetReturnHandler("GetKnowsFeat", args => (FeatType)args[1]! == original);
        _scopes.Add(CreaturePluginRuntime.Override(creature));
        var service = new TestCastSeams(this) { QueuedTarget = Target };

        service.TryCast(Activator, alias, out var error).Should().BeTrue();

        error.Should().BeEmpty();
        _calls[0].Should().Be($"CanUseAbility({Activator}, {Target}, {original}, 1, {Place(Target)})");
        _calls[^1].Should().Be($"ActivateAbility({Activator}, {Target}, {original}, {ability}, {Place(Target)})");
        _checkedAt.Should().Be((nint)Target, "the cast starts at the queued target's location");
    }

    [Test]
    public void TryCast_on_the_use_part_refuses_an_alias_of_a_creature_without_settings()
    {
        var (alias, _) = QuickCastFeatMap.Originals.First();
        _engine.SetReturn("GetIsPC", false);

        new TestCastSeams(this).TryCast(Activator, alias, out var error).Should().BeFalse();

        error.Should().Be("Automatic targeting is only available for your player character's abilities.");
        _calls.Should().BeEmpty();
    }

    private (float Delay, Action Action) RunAssigned()
    {
        var assigned = _engine.CallsTo("AssignCommand").Last();
        ((Action)assigned.Arguments[1]!)();
        var delay = _engine.CallsTo("DelayCommand").Last();
        return ((float)delay.Arguments[0]!, (Action)delay.Arguments[1]!);
    }

    /// <summary>The use part with the two native reads of the automatic cast answered here; the use entry is the real one.</summary>
    private sealed class TestCastSeams : AbilityUseService
    {
        public TestCastSeams(AbilityUseServiceTests owner)
            : base(
                owner.Catalog(),
                ScriptedService.Create<IPerkService>(owner._calls),
                ScriptedService.Create<IAbilityActivationService>(owner._calls, (member, args) => member == "CanUseAbility" ? owner.Checked(args) : null),
                ScriptedService.Create<ICombatRecorderService>(owner._calls),
                ScriptedService.Create<ICombatRecordAbilityService>(owner._calls),
                ScriptedService.Create<IMessagingService>(owner._calls, (member, args) =>
                {
                    if (member == "SendMessageNearbyToPlayers" && args[1] is BuildMessageDelegate build)
                        owner._message = build;
                    return null;
                }),
                ScriptedService.Create<IPlayerNameService>(owner._calls),
                ScriptedService.Create<IAbilityWeaponUseService>(owner._calls),
                ScriptedService.Create<IAbilityCastStartService>(owner._calls),
                new QuickCastService(owner._db, owner.Catalog()))
        {
        }

        public uint QueuedTarget { get; set; } = ObjectInvalid;

        protected override bool HasCastingBlockingEffect(uint player) => false;

        protected override uint GetQueuedAttackTarget(uint player) => QueuedTarget;
    }
}
