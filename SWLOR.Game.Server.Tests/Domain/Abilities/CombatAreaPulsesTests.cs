using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The pulse timing, the scheduled pulses and the hostile scan that the area abilities and the trap kits share. The engine is
/// a recording fake whose delayed commands the tests run by hand, and the ability service is a recorder.
/// </summary>
[TestFixture]
public class CombatAreaPulsesTests
{
    private const uint ObjectInvalid = 0x7F000000;
    private const uint Activator = 10;
    private const uint Area = 70;

    private readonly List<IDisposable> _scopes = new();
    private FakeNWScript _engine = null!;
    private AbilityRecorder _ability = null!;
    private readonly Dictionary<uint, int> _hitPoints = new();
    private readonly HashSet<uint> _dead = new();
    private readonly HashSet<uint> _hostile = new();
    private bool _areaValid;

    public class AbilityRecorder : DispatchProxy
    {
        public List<(string Member, object?[] Arguments)> Calls { get; } = new();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls.Add((targetMethod!.Name, args ?? Array.Empty<object?>()));
            return targetMethod.ReturnType == typeof(int) ? 0 : null;
        }
    }

    [SetUp]
    public void SetUp()
    {
        _areaValid = true;
        _hitPoints.Clear();
        _dead.Clear();
        _hostile.Clear();
        _hitPoints[Activator] = 100;
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetAreaFromLocation", _ => _areaValid ? Area : ObjectInvalid);
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! != ObjectInvalid);
        _engine.SetReturnHandler("GetCurrentHitPoints", args => _hitPoints.GetValueOrDefault((uint)args[0]!, 0));
        _engine.SetReturnHandler("GetIsDead", args => _dead.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetIsReactionTypeHostile", args => _hostile.Contains((uint)args[0]!));
        _scopes.Add(NWScriptRuntime.Override(_engine));

        var proxy = DispatchProxy.Create<IAbilityService, AbilityRecorder>();
        _ability = (AbilityRecorder)(object)proxy;
        var container = new FacadeContainer(services =>
            services.Replace(ServiceDescriptor.Singleton(typeof(IAbilityService), proxy)));
        _scopes.Add(container);
        _scopes.Add(container.Install());
    }

    [TearDown]
    public void TearDown()
    {
        for (var index = _scopes.Count - 1; index >= 0; index--)
            _scopes[index].Dispose();
        _scopes.Clear();
    }

    [TestCase(10f, 3f, new[] { 3f, 6f, 9f })]
    [TestCase(3f, 3f, new[] { 3f })]
    [TestCase(2.99f, 3f, new[] { 3f })]
    [TestCase(2f, 3f, new float[0])]
    public void PulseDelays_AreEachFullIntervalInsideTheDuration(float duration, float interval, float[] expected)
    {
        CombatAreaPulses.GetPulseDelays(duration, interval).Should().Equal(expected);
    }

    [TestCase(10f, 3f, new[] { 0f, 3f, 6f, 9f })]
    [TestCase(3f, 3f, new[] { 0f })]
    [TestCase(6f, 3f, new[] { 0f, 3f })]
    public void RefreshPulseDelays_StartAtOnceAndEndBeforeTheDurationDoes(float duration, float interval, float[] expected)
    {
        CombatAreaPulses.GetRefreshPulseDelays(duration, interval).Should().Equal(expected);
    }

    [TestCase(0f, 3f)]
    [TestCase(-1f, 3f)]
    [TestCase(5f, 0f)]
    [TestCase(float.NaN, 3f)]
    [TestCase(5f, float.PositiveInfinity)]
    public void BadPulseTimings_AreRefusedWhenTheDelaysAreRead(float duration, float interval)
    {
        var pulse = () => CombatAreaPulses.GetPulseDelays(duration, interval).ToList();
        var refresh = () => CombatAreaPulses.GetRefreshPulseDelays(duration, interval).ToList();

        pulse.Should().Throw<ArgumentOutOfRangeException>();
        refresh.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void SchedulePulses_WithNoActionOrABadTiming_DelaysNothing()
    {
        CombatAreaPulses.SchedulePulses(Activator, default, 9f, 3f, false, (Action<Location>)null!);
        CombatAreaPulses.SchedulePulses(Activator, default, 9f, 3f, false, (Action<Location, float>)null!);
        CombatAreaPulses.SchedulePulses(Activator, default, 0f, 3f, false, (_, _) => { });
        CombatAreaPulses.SchedulePulses(Activator, default, 9f, 0f, false, (_, _) => { });

        _engine.CountOf("DelayCommand").Should().Be(0);
    }

    [Test]
    public void SchedulePulses_DelaysOnePulsePerIntervalAndHandsEachItsDelay()
    {
        var seen = new List<float>();
        CombatAreaPulses.SchedulePulses(Activator, default, 9f, 3f, false, (_, delay) => seen.Add(delay));

        _engine.CallsTo("DelayCommand").Select(call => (float)call.Arguments[0]!).Should().Equal(3f, 6f, 9f);
        RunDelayed();
        seen.Should().Equal(3f, 6f, 9f);
    }

    [Test]
    public void SchedulePulses_WithAPlainLocationAction_RunsItPerPulse()
    {
        var pulses = 0;
        CombatAreaPulses.SchedulePulses(Activator, default, 6f, 3f, false, _ => pulses++);

        RunDelayed();

        pulses.Should().Be(2);
    }

    [Test]
    public void SchedulePulses_SkipsAPulseOnceTheActivatorIsGoneDeadOrTheAreaIsGone()
    {
        var pulses = 0;
        CombatAreaPulses.SchedulePulses(Activator, default, 3f, 3f, false, _ => pulses++);

        _hitPoints[Activator] = 0;
        RunDelayed();
        pulses.Should().Be(0, "a dead activator pulses no more");

        _hitPoints[Activator] = 100;
        _areaValid = false;
        RunDelayed();
        pulses.Should().Be(0, "a location outside any area pulses no more");

        _areaValid = true;
        RunDelayed();
        pulses.Should().Be(1);
    }

    [Test]
    public void SchedulePulses_CentredOnTheActivator_ReadsItsLocationEachPulse()
    {
        CombatAreaPulses.SchedulePulses(Activator, default, 3f, 3f, true, _ => { });

        RunDelayed();

        _engine.CallsTo("GetLocation").Single().Arguments.Should().Equal(Activator);
    }

    [Test]
    public void SchedulePulses_AtAFixedLocation_NeverReadsTheActivatorsLocation()
    {
        CombatAreaPulses.SchedulePulses(Activator, default, 3f, 3f, false, _ => { });

        RunDelayed();

        _engine.CountOf("GetLocation").Should().Be(0);
    }

    [Test]
    public void ApplyCombatPulse_IsOneTelegraphedSphereImpactAtTheLocation()
    {
        CombatAreaPulses.ApplyCombatPulse(Activator, default, SkillType.Devices, 12, 4f, typeof(object), 6);

        var call = _ability.Calls.Single();
        call.Member.Should().Be("ApplyTelegraphedCombatImpact");
        call.Arguments[0].Should().Be(Activator);
        call.Arguments[1].Should().Be(ObjectInvalid);
        call.Arguments[3].Should().Be(SkillType.Devices);
        call.Arguments[4].Should().Be(12);
        call.Arguments[5].Should().Be(6);
        call.Arguments[6].Should().Be(typeof(object));
        call.Arguments[7].Should().Be(CombatImpactAreaShape.Sphere);
        call.Arguments[8].Should().Be(0f);
        call.Arguments[9].Should().Be(4f);
    }

    [Test]
    public void HostileCreatures_AreTheLivingHostileOnesInTheSphere()
    {
        const uint living = 21, dead = 22, noHitPoints = 23, friendly = 24, gone = ObjectInvalid;
        _hitPoints[living] = 5;
        _hitPoints[dead] = 5;
        _dead.Add(dead);
        _hitPoints[noHitPoints] = 0;
        _hitPoints[friendly] = 5;
        foreach (var creature in new[] { living, dead, noHitPoints })
            _hostile.Add(creature);
        _engine.SetReturn("GetFirstObjectInShape", living);
        _engine.SetReturnSequence("GetNextObjectInShape", dead, noHitPoints, friendly, gone);

        CombatAreaPulses.GetHostileCreatures(Activator, default, 5f).Should().Equal(living);
    }

    [Test]
    public void CountHostileCreatures_CountsThem()
    {
        _hitPoints[21] = 5;
        _hitPoints[22] = 5;
        _hostile.Add(21);
        _hostile.Add(22);
        _engine.SetReturn("GetFirstObjectInShape", 21u);
        _engine.SetReturnSequence("GetNextObjectInShape", 22u);

        CombatAreaPulses.CountHostileCreatures(Activator, default, 5f).Should().Be(2);
    }

    [Test]
    public void HostileCreatures_AreNoneForAnInvalidActivatorOrLocation()
    {
        _engine.SetReturn("GetFirstObjectInShape", 21u);
        _hitPoints[21] = 5;
        _hostile.Add(21);

        CombatAreaPulses.GetHostileCreatures(ObjectInvalid, default, 5f).Should().BeEmpty();
        _areaValid = false;
        CombatAreaPulses.GetHostileCreatures(Activator, default, 5f).Should().BeEmpty();
    }

    private void RunDelayed()
    {
        foreach (var call in _engine.CallsTo("DelayCommand"))
            ((Action)call.Arguments[1]!)();
    }
}
