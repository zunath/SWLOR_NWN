using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Social;

/// <summary>
/// The Inspired service names the effect by <see cref="StatusEffectKey.Inspired"/> and <see cref="IInspiredStatusEffect"/>: its
/// default read finds the effect a creature holds, and the factory builds it, over the real status services of the container.
/// </summary>
[TestFixture]
[NonParallelizable]
public class PerformanceInspiredKeyTests
{
    private const uint Holder = 611;
    private const uint Other = 612;

    private FacadeContainer _container = null!;
    private IDisposable _installed = null!;
    private IPerformanceInspiredService _inspired = null!;

    [OneTimeSetUp]
    public void BuildContainer() => _container = new FacadeContainer();

    [OneTimeTearDown]
    public void DisposeContainer() => _container.Dispose();

    [SetUp]
    public void SetUp()
    {
        _installed = _container.Install();
        _inspired = _container.Get<IPerformanceInspiredService>();
        foreach (var creature in new[] { Holder, Other })
            _container.Get<IStatusEffectNativeService>().OnApplyNWNStatusEffect(creature);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var creature in new[] { Holder, Other })
            _container.Get<IStatusEffectService>().RemoveCreature(creature, false);
        _installed.Dispose();
    }

    [Test]
    public void TheInspiredKeyNamesTheInspiredEffectClass()
    {
        _container.Get<IStatusEffectService>().GetStatusEffectType(StatusEffectKey.Inspired).Should().Be(typeof(InspiredStatusEffect));
    }

    [Test]
    public void ACreatureHoldingTheEffectIsInspiredAndOneWithoutItIsNot()
    {
        var effect = new InspiredStatusEffect(new InspiredEffectData { XPBonusPercent = 5 });
        _container.Get<IStatusEffectService>().GetCreatureStatusEffects(Holder).Add(effect);
        _container.Get<IStatusEffectService>().GetCreatureStatusEffects(Other).Add(new BleedStatusEffect());

        _inspired.IsInspired(Holder).Should().BeTrue();
        _inspired.IsInspired(Other).Should().BeFalse("a Bleed is not an Inspired effect");
        _inspired.IsInspired(999).Should().BeFalse("an untracked creature holds nothing");
    }

    [Test]
    public void TheRemainingSecondsAreTheEffectsOwnTimeThroughTheInterface()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var effect = new InspiredStatusEffect(new InspiredEffectData());
        _container.Get<IStatusEffectService>().GetCreatureStatusEffects(Holder).Add(effect);

        _inspired.GetRemainingSeconds(Holder, now).Should().Be(((IInspiredStatusEffect)effect).GetRemainingDurationSeconds(now));
        _inspired.GetRemainingSeconds(Other, now).Should().Be(0.0);
    }

    [Test]
    public void SetRemainingWithBankingAgainResetsTheRequiemOfTheHeldEffect()
    {
        var effect = new InspiredStatusEffect(new InspiredEffectData { Requiem = true });
        effect.TryConsumeDeathDebtWaiver().Should().BeTrue();
        _container.Get<IStatusEffectService>().GetCreatureStatusEffects(Holder).Add(effect);

        _inspired.SetRemaining(Holder, 30, bankedAgain: true);

        effect.HasRequiemAvailable.Should().BeTrue();
    }

    [Test]
    public void TheFactoryBuildsTheEffectWithTheDataItIsGiven()
    {
        var data = new InspiredEffectData { XPBonusPercent = 9, Might = 2, Requiem = true };

        var built = _container.Get<IStatusEffectApplicationService>().CreateInspired(data);

        built.Should().BeOfType<InspiredStatusEffect>();
        built.Data.Should().Be(data);
    }

    [Test]
    public void CarryingStateThroughTheInterfaceKeepsASpentRequiemUnlessBankedAgain()
    {
        var old = new InspiredStatusEffect(new InspiredEffectData { Requiem = true });
        old.TryConsumeDeathDebtWaiver();
        var factory = new StatusEffectFactory();

        var kept = factory.CreateInspired(old.Data);
        kept.CarryStateFrom(old, false);
        var banked = factory.CreateInspired(old.Data);
        banked.CarryStateFrom(old, true);

        ((InspiredStatusEffect)kept).HasRequiemAvailable.Should().BeFalse();
        ((InspiredStatusEffect)banked).HasRequiemAvailable.Should().BeTrue();
    }
}
