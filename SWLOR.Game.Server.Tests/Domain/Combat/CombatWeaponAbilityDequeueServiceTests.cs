using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The dequeue part (P5-16u3), through its one public member over a fake engine and scripted neighbours: which queued abilities it
/// leaves alone, when it clears the queue without a word, and the message it sends the creature and nearby players.
/// </summary>
[TestFixture]
public class CombatWeaponAbilityDequeueServiceTests
{
    private const uint Creature = 901;
    private const uint Observer = 902;
    private const FeatType Feat = (FeatType)9201;
    private const string AbilityId = "queued-9";

    private readonly Dictionary<string, int> _ints = new();
    private readonly Dictionary<string, string> _strings = new();
    private readonly List<string> _log = new();
    private readonly HashSet<FeatType> _registered = new();
    private IDisposable _engineScope = null!;
    private CombatWeaponAbilityDequeueService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _ints.Clear();
        _strings.Clear();
        _log.Clear();
        _registered.Clear();
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetLocalInt", args => _ints.GetValueOrDefault((string)args[1]!));
        engine.SetReturnHandler("GetLocalString", args => _strings.GetValueOrDefault((string)args[1]!, string.Empty));
        _engineScope = NWScriptRuntime.Override(engine);

        var catalog = ScriptedProxy.Create<IAbilityCatalog>(out var catalogProxy);
        catalogProxy
            .On("IsFeatRegistered", args => _registered.Contains((FeatType)args[0]!))
            .On("GetAbilityDetail", args => new AbilityDetail { Name = "Rending Strike I" });

        var queued = ScriptedProxy.Create<ICombatQueuedWeaponAbilityService>(out var queuedProxy);
        queuedProxy.On("ClearQueuedAbility", args => Log($"Clear:{args[0]}"));

        var messaging = ScriptedProxy.Create<IMessagingService>(out var messagingProxy);
        messagingProxy.On("SendMessageNearbyToPlayers", args => Log($"Message:{((BuildMessageDelegate)args[1]!)(Observer)}"));

        var names = ScriptedProxy.Create<IPlayerNameService>(out var namesProxy);
        namesProxy.On("GetDisplayName", args => $"Name{args[0]}for{args[1]}");

        var feedback = ScriptedProxy.Create<IPlayerFeedbackService>(out var feedbackProxy);
        feedbackProxy.On("SendDiagnosticToPlayer", args => Log($"Diagnostic:{args[0]}:{args[1]}"));

        _service = new CombatWeaponAbilityDequeueService(catalog, queued, messaging, names, feedback);
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    private object? Log(string text)
    {
        _log.Add(text);
        return null;
    }

    private void Queue(int featId = (int)Feat)
    {
        _strings[CombatQueuedWeaponAbilityService.ActiveAbilityIdName] = AbilityId;
        _ints[CombatQueuedWeaponAbilityService.ActiveAbilityFeatIdName] = featId;
    }

    [Test]
    public void A_creature_with_nothing_queued_is_left_alone()
    {
        _service.DequeueWeaponAbility(Creature);

        _log.Should().BeEmpty();
    }

    [Test]
    public void Another_ability_than_the_expected_one_is_left_queued()
    {
        Queue();
        _registered.Add(Feat);

        _service.DequeueWeaponAbility(Creature, true, "another-id");

        _log.Should().BeEmpty("a later queue replaced the one whose timer ran out");
    }

    [Test]
    public void A_queue_without_a_feat_is_cleared_without_a_message()
    {
        Queue(featId: 0);

        _service.DequeueWeaponAbility(Creature);

        _log.Should().Equal($"Clear:{Creature}");
    }

    [Test]
    public void A_queued_feat_that_is_no_longer_registered_is_cleared_without_a_message()
    {
        Queue();

        _service.DequeueWeaponAbility(Creature, true, AbilityId);

        _log.Should().Equal($"Clear:{Creature}");
    }

    [Test]
    public void A_dequeued_ability_clears_the_queue_then_tells_the_creature_and_nearby_players()
    {
        Queue();
        _registered.Add(Feat);

        _service.DequeueWeaponAbility(Creature);

        _log.Should().Equal(
            $"Clear:{Creature}",
            $"Message:Name{Observer}for{Creature} no longer has weapon ability Rending Strike I readied.");
    }

    [Test]
    public void A_quiet_dequeue_sends_the_creature_a_diagnostic_instead()
    {
        Queue();
        _registered.Add(Feat);

        _service.DequeueWeaponAbility(Creature, false);

        _log.Should().Equal($"Clear:{Creature}", $"Diagnostic:{Creature}:Your weapon ability Rending Strike I is no longer queued.");
    }
}
