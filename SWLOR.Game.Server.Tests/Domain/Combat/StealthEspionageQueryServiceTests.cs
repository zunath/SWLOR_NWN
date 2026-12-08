using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The espionage part of stealth: the granted stealth window read from the creature's local variable, and Cloud Mind's
/// blocked detection read from the observer's stat. The engine has real local variables; the stat service is scripted.
/// </summary>
[TestFixture]
public class StealthEspionageQueryServiceTests
{
    private const uint Player = 101;
    private const uint Observer = 202;

    private readonly Dictionary<uint, int> _blocked = new();
    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private ScriptedProxy _statCalls = null!;
    private StealthEspionageQueryService _query = null!;

    [SetUp]
    public void SetUp()
    {
        _blocked.Clear();
        _engine = new FakeNWScript();
        _ = new LocalVariables(_engine);
        _scope = NWScriptRuntime.Override(_engine);
        var stat = ScriptedProxy.Create<IStatService>(out _statCalls);
        _statCalls.On(nameof(IStatService.GetStatAdjustment), args => _blocked.GetValueOrDefault((uint)args[0]!));
        _query = new StealthEspionageQueryService(stat);
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(7, true)]
    public void HasGrantedStealth_ReadsTheGrantedWindowLocal(int window, bool expected)
    {
        if (window != 0)
            _engine.SetLocalInt(Player, "STEALTH_GRANTED_WINDOW", window);

        _query.HasGrantedStealth(Player).Should().Be(expected);
        _statCalls.Calls.Should().BeEmpty();
    }

    [Test]
    public void HasGrantedStealth_ReadsTheVariableTheStealthServiceWrites()
    {
        StealthService.GrantedStealthVariable.Should().Be("STEALTH_GRANTED_WINDOW");
    }

    [TestCase(-1, false)]
    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(3, true)]
    public void IsStealthDetectionBlocked_IsTrueForAPositiveBlockedDetectionAdjustment(int adjustment, bool expected)
    {
        _blocked[Observer] = adjustment;

        _query.IsStealthDetectionBlocked(Observer).Should().Be(expected);
        _statCalls.Calls.Should().ContainSingle();
        _statCalls.Calls[0].Arguments.Should().Equal(Observer, StatType.StealthDetectionBlocked);
    }

    [Test]
    public void ThePartAnswersTheStealthReadsEspionageOwns()
    {
        IEspionageStealthQuery query = _query;
        _engine.SetLocalInt(Player, "STEALTH_GRANTED_WINDOW", 2);
        _blocked[Observer] = 1;

        query.HasGrantedStealth(Player).Should().BeTrue();
        query.HasGrantedStealth(Observer).Should().BeFalse();
        query.IsStealthDetectionBlocked(Observer).Should().BeTrue();
        query.IsStealthDetectionBlocked(Player).Should().BeFalse();
    }
}
