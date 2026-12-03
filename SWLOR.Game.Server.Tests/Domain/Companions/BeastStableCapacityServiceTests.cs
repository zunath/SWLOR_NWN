using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>How many beasts a player may own: what <see cref="BeastStableCapacityService"/> reads from the database and the perk service it was given.</summary>
[TestFixture]
public class BeastStableCapacityServiceTests
{
    private const uint Player = 31;
    private const string PlayerId = "uuid-31";
    private const string TrialOne = "stablemaster_trial_1";
    private const string TrialTwo = "stablemaster_trial_2";

    private FakeNWScript _engine = null!;
    private IDisposable _engineScope = null!;
    private InMemoryDBService _db = null!;
    private ScriptedProxy _perkScript = null!;
    private int _stablingLevel;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _engineScope = NWScriptRuntime.Override(_engine);
        _engine.SetReturnHandler("GetObjectUUID", args => $"uuid-{(uint)args[0]!}");
        _db = new InMemoryDBService();
        _stablingLevel = 0;
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    private BeastStableCapacityService NewService()
    {
        var perk = ScriptedProxy.Create<IPerkService>(out _perkScript);
        _perkScript.On("GetPerkLevel", args => (uint)args[0]! == Player && (PerkType)args[1]! == PerkType.Stabling ? _stablingLevel : 0);
        return new BeastStableCapacityService(_db, perk);
    }

    private static Player PlayerWithCompleted(params string[] questIds)
    {
        var player = new Player { Id = PlayerId };
        foreach (var questId in questIds)
            player.Quests[questId] = new PlayerQuest { TimesCompleted = 1 };
        return player;
    }

    [Test]
    public void A_player_with_no_stabling_and_no_trials_may_own_one_beast()
    {
        _db.With(PlayerWithCompleted());

        NewService().GetCapacity(Player).Should().Be(BeastStableCapacityService.BaseCapacity);
    }

    [Test]
    public void Each_stabling_level_and_each_completed_trial_adds_one_slot()
    {
        _stablingLevel = 3;
        _db.With(PlayerWithCompleted(TrialOne, TrialTwo));

        NewService().GetCapacity(Player).Should().Be(1 + 3 + 2);
    }

    [Test]
    public void The_capacity_reads_the_perk_level_through_the_service_it_was_given_and_the_player_by_uuid()
    {
        _stablingLevel = 2;
        _db.With(PlayerWithCompleted());
        var service = NewService();

        service.GetCapacity(Player).Should().Be(3);

        _perkScript.Calls.Should().ContainSingle().Which.Member.Should().Be("GetPerkLevel");
        _db.Reads.Should().Equal(PlayerId);
    }

    [Test]
    public void An_unfinished_trial_adds_nothing()
    {
        var player = PlayerWithCompleted(TrialOne);
        player.Quests[TrialTwo] = new PlayerQuest { TimesCompleted = 0 };
        _db.With(player);

        NewService().GetCapacity(Player).Should().Be(2);
    }

    [Test]
    public void A_player_without_a_record_has_no_trials_to_count()
    {
        _stablingLevel = 1;

        NewService().GetCapacity(Player).Should().Be(2);
    }
}
