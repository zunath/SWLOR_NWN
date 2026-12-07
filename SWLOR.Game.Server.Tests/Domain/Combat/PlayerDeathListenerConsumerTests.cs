using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The seams P5-12e gave the death service and its dying part (MaintainabilityRefactorStaticHelpers.md, "Limits and overflow parts"):
/// the death service raises the player death listeners at the old <c>ReviveRules.RecordPlayerDeath</c> call site, once each and in
/// order, with the deceased and the killer it was given; its ghost restore asks the temporary effects service; and the dying part's
/// seam asks the damage taken part the question the death service used to ask, with the same arguments.
/// </summary>
[TestFixture]
public class PlayerDeathListenerConsumerTests
{
    private const uint Deceased = 501;
    private const uint Killer = 502;

    private sealed class DeathSeam : DeathService
    {
        public DeathSeam(IEnumerable<IPlayerDeathListener> listeners, IPlayerTemporaryEffectsService? temporaryEffects = null)
            : base(null!, null!, null!, null!, null!, null!, null!, null!, Array.Empty<ICreatureRevivedListener>(), temporaryEffects!, null!,
                Array.Empty<IQueuedWeaponAbilityClearing>(), listeners)
        {
        }

        public void Record(uint deceased, uint killer) => RecordPlayerDeath(deceased, killer);

        public void RestoreGhost(uint creature) => RestoreGhostAfterRevive(creature);
    }

    private sealed class RecordingDeathListener : IPlayerDeathListener
    {
        private readonly List<string> _log;
        private readonly string _name;

        public RecordingDeathListener(List<string> log, string name)
        {
            _log = log;
            _name = name;
        }

        public void OnPlayerDied(uint deceased, uint killer) => _log.Add($"{_name} {deceased} {killer}");
    }

    [Test]
    public void The_death_service_tells_its_one_listener_once_with_the_deceased_and_the_killer()
    {
        var log = new List<string>();

        new DeathSeam(new[] { new RecordingDeathListener(log, "revive") }).Record(Deceased, Killer);

        log.Should().Equal($"revive {Deceased} {Killer}");
    }

    [Test]
    public void The_death_service_tells_every_registered_listener_in_order()
    {
        var log = new List<string>();

        new DeathSeam(new[] { new RecordingDeathListener(log, "first"), new RecordingDeathListener(log, "second") }).Record(Deceased, Killer);

        log.Should().Equal($"first {Deceased} {Killer}", $"second {Deceased} {Killer}");
    }

    [Test]
    public void The_death_service_with_no_listener_records_nothing()
    {
        var record = () => new DeathSeam(Array.Empty<IPlayerDeathListener>()).Record(Deceased, Killer);

        record.Should().NotThrow();
    }

    [Test]
    public void The_registered_listener_of_the_container_is_the_revive_rules_service_itself()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var provider = ContainerHost.Create(services);

        provider.GetServices<IPlayerDeathListener>().Should().ContainSingle().Which.Should()
            .BeSameAs(provider.GetRequiredService<IReviveRulesService>());
    }

    [Test]
    public void The_death_service_restores_the_ghost_through_the_temporary_effects_service()
    {
        var temporaryEffects = ScriptedProxy.Create<IPlayerTemporaryEffectsService>(out var calls);
        calls.On(nameof(IPlayerTemporaryEffectsService.RestoreGhostAfterRevive), _ => null);

        new DeathSeam(Array.Empty<IPlayerDeathListener>(), temporaryEffects).RestoreGhost(Deceased);

        calls.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(new object?[] { Deceased });
    }

    [TestCase(true, 0)]
    [TestCase(false, 1)]
    public void The_dying_part_asks_the_damage_taken_part_and_kills_only_when_nothing_prevents_it(bool prevented, int deaths)
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetLastPlayerDying", _ => Deceased);
        using var engineScope = NWScriptRuntime.Override(engine);
        var damageTaken = ScriptedProxy.Create<ICombatDamageTakenService>(out var calls);
        calls.On(nameof(ICombatDamageTakenService.TryPreventFatalDamageAndGrantTemporaryHP), _ => prevented);

        new DeathDyingService(damageTaken).OnPlayerDying();

        calls.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(new object?[] { Deceased, 0, true });
        engine.CallsTo("ApplyEffectToObject").Should().HaveCount(deaths);
        if (deaths > 0)
            engine.CallsTo("ApplyEffectToObject").Single().Arguments[2].Should().Be(Deceased);
    }
}
