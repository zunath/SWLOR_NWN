using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The key lookup and <c>FindStatusEffect</c> sit on the status effect read paths, so a call allocates
/// nothing: the lookup reads a <c>switch</c> and the find is a plain loop with <c>IsInstanceOfType</c> (the form of
/// <see cref="StatusEffectFacadeAllocationTests"/>, over the services of the container).
/// </summary>
[TestFixture]
[NonParallelizable]
public class StatusEffectKeyAllocationTests
{
    private const int Calls = 20000;
    private const uint Tracked = 511;
    private const uint Untracked = 512;

    private FacadeContainer _container = null!;
    private IDisposable _installed = null!;

    // Resolved once per test, so the measured calls do not include the container's own work.
    private IStatusEffectService Service = null!;
    private IStatusEffectApplicationService Application = null!;
    private IStatusEffectCatalogService Catalog = null!;

    [OneTimeSetUp]
    public void BuildContainer() => _container = new FacadeContainer();

    [OneTimeTearDown]
    public void DisposeContainer() => _container.Dispose();

    [SetUp]
    public void SetUp()
    {
        _installed = _container.Install();
        Service = _container.Get<IStatusEffectService>();
        Application = _container.Get<IStatusEffectApplicationService>();
        Catalog = _container.Get<IStatusEffectCatalogService>();
        _container.Get<IStatusEffectNativeService>().OnApplyNWNStatusEffect(Tracked);
        _container.Get<IStatusEffectService>().GetCreatureStatusEffects(Tracked).Add(new BleedStatusEffect());
    }

    [TearDown]
    public void TearDown()
    {
        _container.Get<IStatusEffectService>().RemoveCreature(Tracked, false);
        _installed.Dispose();
    }

    private static long Allocated(Action call)
    {
        for (var i = 0; i < 100; i++)
            call();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Calls; i++)
            call();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Test]
    public void TheKeyLookupAllocatesNothingOnEachService()
    {
        var sink = 0;

        Allocated(() => sink += Service.GetStatusEffectType(StatusEffectKey.Bleed) == null ? 1 : 0).Should().Be(0);
        Allocated(() => sink += Application.GetStatusEffectType(StatusEffectKey.Bleed) == null ? 1 : 0).Should().Be(0);
        Allocated(() => sink += Catalog.GetStatusEffectType(StatusEffectKey.Bleed) == null ? 1 : 0).Should().Be(0);
        Allocated(() => sink += Service.GetStatusEffectType(StatusEffectKey.Invalid) == null ? 1 : 0).Should().Be(0);
        GC.KeepAlive(sink);
    }

    [Test]
    public void FindStatusEffectAllocatesNothingForATrackedAndAnUntrackedCreature()
    {
        var sink = 0;
        var bleed = typeof(BleedStatusEffect);
        var missing = typeof(PoisonStatusEffect);

        Allocated(() => sink += Service.FindStatusEffect(Tracked, bleed) == null ? 1 : 0).Should().Be(0);
        Allocated(() => sink += Service.FindStatusEffect(Tracked, missing) == null ? 1 : 0).Should().Be(0);
        Allocated(() => sink += Service.FindStatusEffect(Untracked, bleed) == null ? 1 : 0).Should().Be(0);
        GC.KeepAlive(sink);
    }
}
