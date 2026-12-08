using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// What the revive rules decide: who is recorded as dead and by whom, when a revive is refused for a hostile player, a recent
/// player kill or a mid-fight revive, and what a refused or allowed revive records. The engine is a recording fake, the party,
/// PvP and recent-damage reads are scripted, and the revive history is the container's own.
/// </summary>
[TestFixture]
public class ReviveRulesDecisionTests
{
    private const uint ObjectInvalid = 0x7F000000;
    private const uint Caster = 10;
    private const uint Body = 11;
    private const uint Stranger = 12;
    private const uint Member = 13;
    private const uint Enemy = 14;

    private readonly List<IDisposable> _scopes = new();
    private FakeNWScript _engine = null!;
    private Scripted _pvp = null!;
    private Scripted _party = null!;
    private Scripted _activity = null!;
    private IReviveHistoryService _history = null!;
    private FacadeContainer _container = null!;
    private readonly HashSet<uint> _players = new();
    private readonly HashSet<uint> _playerControlled = new();
    private readonly Dictionary<(uint, string), bool> _localBools = new();
    private readonly List<uint> _nearbyPlayers = new();
    private readonly HashSet<uint> _hostilePairs = new();
    private readonly HashSet<uint> _dead = new();
    private readonly HashSet<uint> _inCombat = new();
    private readonly HashSet<uint> _damaged = new();
    private readonly Dictionary<uint, float> _distance = new();
    private readonly List<uint> _partyMembers = new();
    private readonly List<uint> _partyNearCaster = new();
    private uint _livingEnemy = ObjectInvalid;

    public class Scripted : DispatchProxy
    {
        public Dictionary<string, Func<object?[], object?>> Handlers { get; } = new();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (Handlers.TryGetValue(targetMethod!.Name, out var handler))
                return handler(args ?? Array.Empty<object?>());

            var type = targetMethod.ReturnType;
            return type == typeof(void) ? null : type.IsValueType ? Activator.CreateInstance(type) : null;
        }
    }

    [SetUp]
    public void SetUp()
    {
        _players.Clear();
        _playerControlled.Clear();
        _localBools.Clear();
        _nearbyPlayers.Clear();
        _hostilePairs.Clear();
        _dead.Clear();
        _inCombat.Clear();
        _damaged.Clear();
        _distance.Clear();
        _partyMembers.Clear();
        _partyNearCaster.Clear();
        _livingEnemy = ObjectInvalid;

        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! != ObjectInvalid);
        _engine.SetReturnHandler("GetObjectUUID", args => "uuid-" + args[0]);
        _engine.SetReturnHandler("GetLocalBool", args => _localBools.GetValueOrDefault(((uint)args[0]!, (string)args[1]!)));
        _engine.SetReturnHandler("GetDistanceBetween", args => _distance.TryGetValue((uint)args[1]!, out var far) ? far : _distance.GetValueOrDefault((uint)args[0]!, 1f));
        _engine.SetReturnHandler("GetIsReactionTypeHostile", args => _hostilePairs.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetIsDead", args => _dead.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetIsInCombat", args => _inCombat.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetArea", _ => 70u);
        _engine.SetReturnHandler("GetNearestCreature", args => (CreatureType)args[0]! == CreatureType.PlayerCharacter
            ? _nearbyPlayers.ElementAtOrDefault((int)args[3]! - 1) is var player && player != 0 ? player : ObjectInvalid
            : _livingEnemy);
        _scopes.Add(NWScriptRuntime.Override(_engine));

        _pvp = DispatchProxy.Create<IPvpCombatService, Scripted>() is var pvp ? (Scripted)(object)pvp : null!;
        _pvp.Handlers["IsPlayer"] = args => _players.Contains((uint)args[0]!);
        _pvp.Handlers["IsPlayerControlled"] = args => _playerControlled.Contains((uint)args[0]!);
        _party = (Scripted)(object)DispatchProxy.Create<IPartyRoster, Scripted>();
        _party.Handlers["GetAllPartyMembers"] = _ => _partyMembers;
        _party.Handlers["GetAllPartyMembersWithinRange"] = _ => _partyNearCaster;
        _activity = (Scripted)(object)DispatchProxy.Create<ICombatActivityService, Scripted>();
        _activity.Handlers["HasRecentDamageTaken"] = args => _damaged.Contains((uint)args[0]!);

        _container = new FacadeContainer(services =>
        {
            services.Replace(ServiceDescriptor.Singleton(typeof(IPvpCombatService), _pvp));
            services.Replace(ServiceDescriptor.Singleton(typeof(IPartyRoster), _party));
            services.Replace(ServiceDescriptor.Singleton(typeof(ICombatActivityService), _activity));
        });
        _scopes.Add(_container);
        _scopes.Add(_container.Install());
        _history = _container.Get<IReviveHistoryService>();
    }

    private IReviveRulesService ReviveRules => _container.Get<IReviveRulesService>();

    [TearDown]
    public void TearDown()
    {
        for (var index = _scopes.Count - 1; index >= 0; index--)
            _scopes[index].Dispose();
        _scopes.Clear();
    }

    [Test]
    public void ADeath_RecordsWhetherAPlayerKilledAndWhenTheyDied()
    {
        _playerControlled.Add(Stranger);

        ReviveRules.RecordPlayerDeath(Body, Stranger);

        _engine.CallsTo("SetLocalBool").Single().Arguments.Should().Equal(Body, "REVIVE_KILLED_BY_PLAYER", true);
        _history.GetDeathTime("uuid-" + Body).Should().NotBeNull();
    }

    [Test]
    public void ThePlayerDeathListener_RecordsADeathLikeRecordPlayerDeath()
    {
        _playerControlled.Add(Stranger);

        ((IPlayerDeathListener)ReviveRules).OnPlayerDied(Body, Stranger);

        _engine.CallsTo("SetLocalBool").Single().Arguments.Should().Equal(Body, "REVIVE_KILLED_BY_PLAYER", true);
        _history.GetDeathTime("uuid-" + Body).Should().NotBeNull();
    }

    [Test]
    public void TheContainerHandsOutOneServiceThatTakesTheFourServicesTheMapNames()
    {
        ReviveRules.Should().BeOfType<ReviveRulesService>().And.BeSameAs(_container.Get<IPlayerDeathListener>());
        typeof(ReviveRulesService).GetConstructors().Single().GetParameters().Select(parameter => parameter.ParameterType)
            .Should().Equal(typeof(ICombatActivityService), typeof(IPartyRoster), typeof(IPvpCombatService), typeof(IReviveHistoryService));
    }

    [Test]
    public void ABeastDeath_IsKeyedByItsMasterAndBeastIdAndNeedsBoth()
    {
        ReviveRules.RecordBeastDeath(ObjectInvalid, "beast-1", Stranger);
        ReviveRules.RecordBeastDeath(Caster, " ", Stranger);
        _engine.CountOf("SetLocalBool").Should().Be(0);

        _playerControlled.Add(Stranger);
        ReviveRules.RecordBeastDeath(Caster, "beast-1", Stranger);

        _engine.CallsTo("SetLocalBool").Single().Arguments.Should().Equal(Caster, "REVIVE_BEAST_KILLED_BY_PLAYER_beast-1", true);
        _history.GetDeathTime("uuid-" + Caster + ":beast-1").Should().NotBeNull();
    }

    [Test]
    public void ABodyNobodyHasAttackedOver_MayBeRevived()
    {
        ReviveRules.ValidateResuscitation(Caster, Body).Should().BeEmpty();
        ReviveRules.ValidateReviveBeast(Caster, "beast-1").Should().BeEmpty();
    }

    [Test]
    public void AHostilePlayerNearTheCaster_RefusesTheRevive()
    {
        _nearbyPlayers.Add(Stranger);
        _hostilePairs.Add(Stranger);

        ReviveRules.ValidateResuscitation(Caster, Body).Should().Be(ReviveRulesService.HostilePlayerNearbyMessage);
        ReviveRules.ValidateReviveBeast(Caster, "beast-1").Should().Be(ReviveRulesService.HostilePlayerNearbyMessage);
    }

    [Test]
    public void AHostilePlayerNearOnlyTheBody_RefusesAResuscitation()
    {
        // Players near the caster are friendly; the one near the body is not.
        var calls = 0;
        _engine.SetReturnHandler("GetNearestCreature", args =>
        {
            if ((CreatureType)args[0]! != CreatureType.PlayerCharacter)
                return _livingEnemy;
            var center = (uint)args[2]!;
            return center == Body && (int)args[3]! == 1 && calls++ >= 0 ? Stranger : ObjectInvalid;
        });
        _hostilePairs.Add(Stranger);

        ReviveRules.ValidateResuscitation(Caster, Body).Should().Be(ReviveRulesService.HostilePlayerNearbyMessage);
    }

    [Test]
    public void ThePlayersTheScanSkips_AreTheCasterDMsAndTheDead()
    {
        _nearbyPlayers.AddRange(new uint[] { Caster, 21, 22, 23 });
        _hostilePairs.UnionWith(new uint[] { Caster, 21, 22, 23 });
        _engine.SetReturnHandler("GetIsDM", args => (uint)args[0]! == 21);
        _engine.SetReturnHandler("GetIsDMPossessed", args => (uint)args[0]! == 22);
        _dead.Add(23);

        ReviveRules.ValidateResuscitation(Caster, Body).Should().BeEmpty();
    }

    [Test]
    public void TheScanEndsAtTheFirstPlayerBeyondTwentyMeters()
    {
        _nearbyPlayers.AddRange(new uint[] { 21, Stranger });
        _distance[21] = 25f;
        _hostilePairs.Add(Stranger);

        ReviveRules.ValidateResuscitation(Caster, Body).Should().BeEmpty();
    }

    [Test]
    public void AfterAPlayerKill_TheReviveWaitsFifteenSecondsFromTheDeath()
    {
        _localBools[(Body, "REVIVE_KILLED_BY_PLAYER")] = true;
        _history.RecordDeath("uuid-" + Body, DateTime.UtcNow);

        ReviveRules.ValidateResuscitation(Caster, Body).Should().Be(ReviveRulesService.PartyRecentlyDamagedMessage);

        _history.RecordDeath("uuid-" + Body, DateTime.UtcNow.AddSeconds(-16));
        ReviveRules.ValidateResuscitation(Caster, Body).Should().BeEmpty();
    }

    [Test]
    public void AfterAPlayerKill_APartyMemberHitRecentlyNearTheBody_HoldsTheRevive()
    {
        _localBools[(Body, "REVIVE_KILLED_BY_PLAYER")] = true;
        _history.RecordDeath("uuid-" + Body, DateTime.UtcNow.AddMinutes(-1));
        _partyMembers.Add(Member);
        _distance[Member] = 3f;
        _damaged.Add(Member);

        ReviveRules.ValidateResuscitation(Caster, Body).Should().Be(ReviveRulesService.PartyRecentlyDamagedMessage);

        _damaged.Clear();
        ReviveRules.ValidateResuscitation(Caster, Body).Should().BeEmpty();
    }

    [Test]
    public void AfterAPlayerKill_ADeadPartyMembersDeathStandsInForRecentDamage()
    {
        _localBools[(Body, "REVIVE_KILLED_BY_PLAYER")] = true;
        _history.RecordDeath("uuid-" + Body, DateTime.UtcNow.AddMinutes(-1));
        _partyMembers.Add(Member);
        _distance[Member] = 3f;
        _dead.Add(Member);
        _history.RecordDeath("uuid-" + Member, DateTime.UtcNow);

        ReviveRules.ValidateResuscitation(Caster, Body).Should().Be(ReviveRulesService.PartyRecentlyDamagedMessage);

        _history.RecordDeath("uuid-" + Member, DateTime.UtcNow.AddMinutes(-1));
        ReviveRules.ValidateResuscitation(Caster, Body).Should().BeEmpty();
    }

    [Test]
    public void APartyMemberFarFromTheBody_IsNotAskedAboutRecentDamage()
    {
        _localBools[(Body, "REVIVE_KILLED_BY_PLAYER")] = true;
        _history.RecordDeath("uuid-" + Body, DateTime.UtcNow.AddMinutes(-1));
        _partyMembers.Add(Member);
        _distance[Member] = 50f;
        _damaged.Add(Member);

        ReviveRules.ValidateResuscitation(Caster, Body).Should().BeEmpty();
    }

    [Test]
    public void ABeastKilledByAPlayersPet_HoldsTheBeastReviveForFifteenSeconds()
    {
        _localBools[(Caster, "REVIVE_BEAST_KILLED_BY_PLAYER_beast-1")] = true;
        _history.RecordDeath("uuid-" + Caster + ":beast-1", DateTime.UtcNow);

        ReviveRules.ValidateReviveBeast(Caster, "beast-1").Should().Be(ReviveRulesService.PartyRecentlyDamagedMessage);
        ReviveRules.ValidateReviveBeast(Caster, "beast-2").Should().BeEmpty();
    }

    [Test]
    public void ARevivedPlayerMidFight_CannotBeRevivedMidFightAgainForFiveMinutes()
    {
        _players.Add(Body);
        _inCombat.Add(Caster);

        ReviveRules.ValidateResuscitation(Caster, Body).Should().BeEmpty();
        ReviveRules.RecordResuscitation(Caster, Body);

        _history.GetLastMidFightRevive("uuid-" + Body).Should().NotBeNull();
        ReviveRules.ValidateResuscitation(Caster, Body).Should().Be(ReviveRulesService.MidFightLockoutMessage);

        _inCombat.Clear();
        ReviveRules.ValidateResuscitation(Caster, Body).Should().BeEmpty("the lockout only applies while a fight is on");
    }

    [Test]
    public void ARevive_IsOnlyRecordedForAPlayerRevivedWhileAFightIsOn()
    {
        _players.Add(Body);
        ReviveRules.RecordResuscitation(Caster, Body);
        _history.GetLastMidFightRevive("uuid-" + Body).Should().BeNull("no fight is on");

        _inCombat.Add(Caster);
        _players.Clear();
        ReviveRules.RecordResuscitation(Caster, Body);
        _history.GetLastMidFightRevive("uuid-" + Body).Should().BeNull("the body is not a player");
    }

    [Test]
    public void AFight_IsOnWhenAnEnemyLivesNearTheCasterOrTheBodyOrAPartyMemberIsInCombat()
    {
        _players.Add(Body);
        _history.RecordMidFightRevive("uuid-" + Body, DateTime.UtcNow);
        ReviveRules.ValidateResuscitation(Caster, Body).Should().BeEmpty("nothing is fighting");

        _livingEnemy = Enemy;
        _distance[Enemy] = 10f;
        ReviveRules.ValidateResuscitation(Caster, Body).Should().Be(ReviveRulesService.MidFightLockoutMessage);

        _distance[Enemy] = 30f;
        ReviveRules.ValidateResuscitation(Caster, Body).Should().BeEmpty("the enemy is too far away");

        _livingEnemy = ObjectInvalid;
        _partyNearCaster.Add(Member);
        _inCombat.Add(Member);
        ReviveRules.ValidateResuscitation(Caster, Body).Should().Be(ReviveRulesService.MidFightLockoutMessage);
    }
}
