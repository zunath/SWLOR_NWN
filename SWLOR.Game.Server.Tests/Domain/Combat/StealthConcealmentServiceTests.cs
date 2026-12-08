using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The concealment part of stealth: whether a creature is in stealth or invisible, and whether invisibility hides it from
/// an observer. The engine is a fake with a per-creature effect list; the native effect pre-check is answered by a subclass.
/// </summary>
[TestFixture]
public class StealthConcealmentServiceTests
{
    private const uint Target = 101;
    private const uint Observer = 202;
    private const uint ObjectInvalid = 0x7F000000;

    private readonly HashSet<uint> _stealthed = new();
    private readonly Dictionary<uint, EffectTypeScript[]> _effects = new();
    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private TestConcealment _concealment = null!;
    private uint _effectCreature;
    private int _effectCursor;

    [SetUp]
    public void SetUp()
    {
        _stealthed.Clear();
        _effects.Clear();
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! != ObjectInvalid);
        _engine.SetReturnHandler("GetActionMode", args => (ActionMode)args[1]! == ActionMode.Stealth && _stealthed.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetFirstEffect", args =>
        {
            _effectCreature = (uint)args[0]!;
            _effectCursor = 0;
            return CurrentEffect();
        });
        _engine.SetReturnHandler("GetNextEffect", _ =>
        {
            _effectCursor++;
            return CurrentEffect();
        });
        _engine.SetReturnHandler("GetIsEffectValid", args => ((Effect)args[0]!).Handle != 0);
        _engine.SetReturnHandler("GetEffectType", _ => _effects[_effectCreature][_effectCursor]);
        _scope = NWScriptRuntime.Override(_engine);
        _concealment = new TestConcealment { MayHaveEffect = true };
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    private Effect CurrentEffect() =>
        EngineStructures.Create<Effect>(_effects.TryGetValue(_effectCreature, out var effects) && _effectCursor < effects.Length ? _effectCursor + 1 : 0);

    [TestCase(false, false, false, false)]
    [TestCase(false, true, true, false)]
    [TestCase(true, false, false, false)]
    [TestCase(true, true, false, true)]
    [TestCase(true, false, true, true)]
    [TestCase(true, true, true, true)]
    public void IsConcealed_IsTrueForAValidCreatureInStealthOrInvisible(bool valid, bool stealthed, bool invisible, bool expected)
    {
        var creature = valid ? Target : ObjectInvalid;
        if (stealthed)
            _stealthed.Add(creature);
        if (invisible)
            _effects[creature] = new[] { EffectTypeScript.Invisibility };

        _concealment.IsConcealed(creature).Should().Be(expected);
    }

    [Test]
    public void IsConcealed_DoesNotReadEffectsForAStealthedCreature()
    {
        _stealthed.Add(Target);

        _concealment.IsConcealed(Target).Should().BeTrue();

        _engine.CountOf("GetFirstEffect").Should().Be(0);
        _concealment.PreChecks.Should().BeEmpty();
    }

    [TestCase(EffectTypeScript.Invisibility, true)]
    [TestCase(EffectTypeScript.ImprovedInvisibility, true)]
    [TestCase(EffectTypeScript.SeeInvisible, false)]
    [TestCase(EffectTypeScript.Slow, false)]
    public void IsInvisible_NeedsAnInvisibilityEffect(EffectTypeScript carried, bool expected)
    {
        _effects[Target] = new[] { EffectTypeScript.Slow, carried };

        _concealment.IsInvisible(Target).Should().Be(expected);
        _concealment.PreChecks.Should().Equal($"{Target}:{EffectTypeScript.Invisibility}:{EffectTypeScript.ImprovedInvisibility}");
    }

    [Test]
    public void IsInvisible_TrustsTheNativePreCheckAndAnInvalidCreatureIsNeverInvisible()
    {
        _effects[Target] = new[] { EffectTypeScript.Invisibility };
        _concealment.MayHaveEffect = false;

        _concealment.IsInvisible(Target).Should().BeFalse("the native list has no such effect, so the script list is not walked");
        _engine.CountOf("GetFirstEffect").Should().Be(0);

        _concealment.MayHaveEffect = true;
        _concealment.IsInvisible(ObjectInvalid).Should().BeFalse();
        _concealment.PreChecks.Should().ContainSingle();
    }

    [TestCase(false, null, false)]
    [TestCase(true, null, true)]
    [TestCase(true, EffectTypeScript.Slow, true)]
    [TestCase(true, EffectTypeScript.SeeInvisible, false)]
    [TestCase(true, EffectTypeScript.TrueSeeing, false)]
    [TestCase(false, EffectTypeScript.TrueSeeing, false)]
    public void IsHiddenByInvisibility_LetsSeeInvisibleAndTrueSeeingPierceIt(bool targetInvisible, EffectTypeScript? observerEffect, bool expected)
    {
        if (targetInvisible)
            _effects[Target] = new[] { EffectTypeScript.ImprovedInvisibility };
        if (observerEffect != null)
            _effects[Observer] = new[] { observerEffect.Value };

        _concealment.IsHiddenByInvisibility(Observer, Target).Should().Be(expected);
    }

    [Test]
    public void ThePartAnswersTheConcealmentReadTheMessagingOwns()
    {
        IConcealmentQuery query = _concealment;
        _stealthed.Add(Target);

        query.IsConcealed(Target).Should().BeTrue();
        query.IsConcealed(Observer).Should().BeFalse();
    }

    /// <summary>The concealment part with its native effect pre-check answered and recorded by the test.</summary>
    private sealed class TestConcealment : StealthConcealmentService
    {
        public bool MayHaveEffect { get; set; }
        public List<string> PreChecks { get; } = new();

        protected override bool MayHaveScriptType(uint creature, EffectTypeScript effectType, EffectTypeScript otherEffectType)
        {
            PreChecks.Add($"{creature}:{effectType}:{otherEffectType}");
            return MayHaveEffect;
        }
    }
}
