using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// How far and how long a Leadership command reaches once the leader's command stats and Social are applied. The stat
/// service is scripted and the engine is a recording fake that answers the leader's Social score. The scaling service comes
/// from the test's container, which takes the scripted stat service.
/// </summary>
[TestFixture]
public class LeadershipCommandScalingTests
{
    private const uint Leader = 10;

    private readonly List<IDisposable> _scopes = new();
    private readonly Dictionary<StatType, int> _stats = new();
    private int _social;
    private FacadeContainer _container = null!;

    private ILeadershipCommandScalingService LeadershipCommandScaling => _container.Get<ILeadershipCommandScalingService>();

    public class ScriptedStats : DispatchProxy
    {
        public Func<StatType, int> Read { get; set; } = _ => 0;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            return targetMethod!.Name == nameof(IStatService.GetStatAdjustment) ? Read((StatType)args![1]!) : null;
        }
    }

    [SetUp]
    public void SetUp()
    {
        _stats.Clear();
        _social = 10;
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsObjectValid", _ => true);
        engine.SetReturnHandler("GetAbilityScore", _ => _social);
        _scopes.Add(NWScriptRuntime.Override(engine));

        var stats = DispatchProxy.Create<IStatService, ScriptedStats>();
        ((ScriptedStats)(object)stats).Read = stat => _stats.GetValueOrDefault(stat);
        _container = new FacadeContainer(services =>
            services.Replace(ServiceDescriptor.Singleton(typeof(IStatService), stats)));
        _scopes.Add(_container);
        _scopes.Add(_container.Install());
    }

    [TearDown]
    public void TearDown()
    {
        for (var index = _scopes.Count - 1; index >= 0; index--)
            _scopes[index].Dispose();
        _scopes.Clear();
    }

    [Test]
    public void TheCommandRadius_IsFiveMetersPlusTheLeadersRadiusBonus()
    {
        LeadershipCommandScaling.GetLeadershipCommandRadius(Leader).Should().Be(5f);

        _stats[StatType.LeadershipCommandRadiusBonusMeters] = 3;

        LeadershipCommandScaling.GetLeadershipCommandRadius(Leader).Should().Be(8f);
        LeadershipCommandScaling.ApplyLeadershipCommandRadiusBonus(Leader, 12f).Should().Be(15f);
    }

    [Test]
    public void TheCommandDuration_IsUnchangedWithoutAMaximumBonus()
    {
        _stats[StatType.LeadershipCommandDurationBonusBaseSeconds] = 4;

        LeadershipCommandScaling.ApplyLeadershipCommandDurationBonus(Leader, 30f).Should().Be(30f);
    }

    [Test]
    public void TheCommandDuration_GrowsByTheBaseBonusWhenTheMaximumIsNoHigher()
    {
        _stats[StatType.LeadershipCommandDurationBonusBaseSeconds] = 4;
        _stats[StatType.LeadershipCommandDurationBonusMaximumSeconds] = 4;
        _social = 26;

        LeadershipCommandScaling.ApplyLeadershipCommandDurationBonus(Leader, 30f).Should().Be(34f);
    }

    [TestCase(10, 34f)]
    [TestCase(18, 36f)]
    [TestCase(26, 38f)]
    public void TheCommandDuration_GrowsFromTheBaseBonusToTheMaximumWithTheLeadersSocial(int social, float expected)
    {
        _stats[StatType.LeadershipCommandDurationBonusBaseSeconds] = 4;
        _stats[StatType.LeadershipCommandDurationBonusMaximumSeconds] = 8;
        _social = social;

        LeadershipCommandScaling.ApplyLeadershipCommandDurationBonus(Leader, 30f).Should().Be(expected);
    }
}
