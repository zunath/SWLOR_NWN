using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Quests;

/// <summary>
/// What the quest objectives do (P5-12i1): the bodies that were the members of the objective types, now on
/// <see cref="QuestObjectiveService"/>, over scripted neighbours, an in-memory database and a recording engine. Every concrete objective
/// type must have a case in each member, found by reflection over the interface's implementations.
/// </summary>
[TestFixture]
public class QuestObjectiveServiceTests
{
    private const uint Player = 11;
    private const uint Creature = 12;
    private const uint Item = 13;
    private const string QuestId = "story";
    private const string Resref = "plasteel";
    private const NPCGroupType FrogGroup = NPCGroupType.Korriban_AlchemizedFrog;

    private FakeNWScript _engine = null!;
    private IDisposable _engineScope = null!;
    private InMemoryDBService _db = null!;
    private Player _record = null!;
    private QuestObjectiveService _service = null!;
    private ScriptedProxy _capstone = null!;
    private ScriptedProxy _item = null!;
    private ScriptedProxy _keyItem = null!;
    private bool _playerProduced;
    private bool _hasKeyItem;
    private List<string> Messages => _engine.CallsTo("SendMessageToPC").Select(call => (string)call.Arguments[1]!).ToList();

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetObjectUUID", _ => "player");
        _engineScope = NWScriptRuntime.Override(_engine);

        _record = new Player("player");
        _db = new InMemoryDBService().With(_record);
        _playerProduced = true;
        _hasKeyItem = false;

        var quest = ScriptedProxy.Create<IQuestService>(out var questScript);
        questScript.On("GetQuestById", _ => new QuestDetail { QuestId = QuestId, Name = "The Story" });
        var cache = ScriptedProxy.Create<ICacheService>(out var cacheScript);
        cacheScript.On("GetItemNameByResref", _ => "Plasteel");
        var item = ScriptedProxy.Create<IItemService>(out _item);
        _item.On("IsPlayerProducedItem", _ => _playerProduced);
        var npcGroup = ScriptedProxy.Create<INPCGroupService>(out var groupScript);
        groupScript.On("GetNPCGroup", _ => new NPCGroupAttribute("Frogs"));
        var capstone = ScriptedProxy.Create<ICapstoneProofService>(out _capstone);
        _capstone.On("HasOwnedBeastHit", _ => true).On("HasProof", _ => true);
        var keyItem = ScriptedProxy.Create<IKeyItemService>(out _keyItem);
        _keyItem.On("HasKeyItem", _ => _hasKeyItem);

        _service = new QuestObjectiveService(_db, cache, item, quest, ScriptedProxy.Create<IQuestEncounterService>(out _), npcGroup, capstone, keyItem);
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    // ---- collect item

    [Test]
    public void A_collect_objective_starts_its_counter_at_the_quantity_and_saves_the_record()
    {
        _service.Initialize(new CollectItemObjective(Resref, 3), Player, QuestId);

        _record.Quests[QuestId].ItemProgresses.Should().Equal(new Dictionary<string, int> { [Resref] = 3 });
        _db.Saved.Should().ContainSingle();
    }

    [Test]
    public void A_collect_objective_counts_down_and_tells_the_player_when_it_is_complete()
    {
        var objective = new CollectItemObjective(Resref, 2);
        _service.Initialize(objective, Player, QuestId);

        _service.Advance(objective, Player, QuestId);
        _service.IsComplete(objective, Player, QuestId).Should().BeFalse();
        _service.Advance(objective, Player, QuestId);

        Messages.Should().Equal("[The Story] Plasteel remaining: 1", "[The Story] Plasteel remaining: 0 " + ColorToken.Green("{COMPLETE}"));
        _service.IsComplete(objective, Player, QuestId).Should().BeTrue();

        _service.Advance(objective, Player, QuestId);
        Messages.Should().HaveCount(2, "a finished counter cannot go below zero");
    }

    [Test]
    public void A_collect_objective_with_no_record_does_nothing_and_reads_not_applicable()
    {
        var objective = new CollectItemObjective(Resref, 2);

        _service.Advance(objective, Player, QuestId);

        _db.Saved.Should().BeEmpty();
        Messages.Should().BeEmpty();
        _service.IsComplete(objective, Player, QuestId).Should().BeFalse();
        _service.GetCurrentStateText(objective, Player, QuestId).Should().Be("N/A");
    }

    [Test]
    public void A_collect_objective_reads_its_progress_as_collected_over_quantity()
    {
        var objective = new CollectItemObjective(Resref, 3);
        _service.Initialize(objective, Player, QuestId);
        _service.Advance(objective, Player, QuestId);

        _service.GetCurrentStateText(objective, Player, QuestId).Should().Be("1 / 3 Plasteel");
        _record.Quests[QuestId].ItemProgresses.Remove(Resref);
        _service.GetCurrentStateText(objective, Player, QuestId).Should().Be("N/A");
    }

    [Test]
    public void A_crafted_item_only_turn_in_refuses_a_vendor_item_and_every_other_item_passes()
    {
        var crafted = new CollectItemObjective(Resref, 1, CollectItemProducerRequirementType.PlayerProduced);
        var any = new CollectItemObjective(Resref, 1);

        _playerProduced = true;
        _service.GetCollectTurnInRejectionMessage(crafted, Player, Item).Should().BeEmpty();
        _playerProduced = false;
        _service.GetCollectTurnInRejectionMessage(crafted, Player, Item)
            .Should().Be("This quest only accepts crafted items (not plain vendor purchases).");
        _service.GetCollectTurnInRejectionMessage(any, Player, Item).Should().BeEmpty();
    }

    // ---- kill target

    [Test]
    public void A_kill_objective_counts_its_group_down_and_names_the_group()
    {
        var objective = new KillTargetObjective(FrogGroup, 2);
        _service.Initialize(objective, Player, QuestId);

        _service.Advance(objective, Player, QuestId);

        Messages.Should().Equal("[The Story] Frogs remaining: 1");
        _service.GetCurrentStateText(objective, Player, QuestId).Should().Be("1 / 2 Frogs");
        _service.IsComplete(objective, Player, QuestId).Should().BeFalse();
        _service.Advance(objective, Player, QuestId);
        _service.IsComplete(objective, Player, QuestId).Should().BeTrue();
        Messages.Last().Should().EndWith(ColorToken.Green("{COMPLETE}"));
    }

    [Test]
    public void A_kill_objective_with_no_record_reads_not_applicable_and_is_not_complete()
    {
        var objective = new KillTargetObjective(FrogGroup, 2);

        _service.GetCurrentStateText(objective, Player, QuestId).Should().Be("N/A");
        _service.IsComplete(objective, Player, QuestId).Should().BeFalse();
        _service.Advance(objective, Player, QuestId);
        _db.Saved.Should().BeEmpty();
    }

    [Test]
    public void The_two_kinds_of_kill_objective_share_the_counter_of_a_plain_one()
    {
        foreach (KillTargetObjective objective in new KillTargetObjective[]
                 {
                     new BeastAssistedKillObjective(FrogGroup, 1),
                     new CapstoneProofKillObjective(FrogGroup, "proof", 1)
                 })
        {
            _record.Quests.Clear();
            _service.Initialize(objective, Player, QuestId);
            _record.Quests[QuestId].KillProgresses[FrogGroup].Should().Be(1, objective.GetType().Name);
            _service.Advance(objective, Player, QuestId);
            _service.IsComplete(objective, Player, QuestId).Should().BeTrue(objective.GetType().Name);
        }
    }

    [Test]
    public void A_plain_kill_always_counts_a_beast_assisted_kill_asks_for_a_beast_hit_and_a_capstone_kill_for_its_proof()
    {
        _service.CountsKill(new KillTargetObjective(FrogGroup, 1), Player, Creature).Should().BeTrue();
        _capstone.Calls.Should().BeEmpty("a plain kill asks nobody");

        _service.CountsKill(new BeastAssistedKillObjective(FrogGroup, 1), Player, Creature).Should().BeTrue();
        _capstone.Calls.Should().ContainSingle().Which.Should().Match<(string Member, object?[] Arguments)>(call =>
            call.Member == "HasOwnedBeastHit" && (uint)call.Arguments[0]! == Player && (uint)call.Arguments[1]! == Creature);

        _capstone.On("HasProof", arguments => (string)arguments[2]! == "proof");
        _service.CountsKill(new CapstoneProofKillObjective(FrogGroup, "proof", 1), Player, Creature).Should().BeTrue();
        _service.CountsKill(new CapstoneProofKillObjective(FrogGroup, "other", 1), Player, Creature).Should().BeFalse();
        _capstone.On("HasOwnedBeastHit", _ => false);
        _service.CountsKill(new BeastAssistedKillObjective(FrogGroup, 1), Player, Creature).Should().BeFalse();
    }

    [Test]
    public void A_kill_objective_of_a_type_no_case_handles_is_an_error_not_a_free_kill()
    {
        var unknown = RuntimeHelpers.GetUninitializedObject(typeof(UnknownKillObjective));

        var count = () => _service.CountsKill((KillTargetObjective)unknown, Player, Creature);

        count.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*UnknownKillObjective*");
    }

    // ---- combat

    [Test]
    public void A_combat_objective_counts_gameplay_events_and_reports_them()
    {
        var objective = new CombatObjective("sequence", "Completed sequences", 2);
        _service.Initialize(objective, Player, QuestId);

        _service.Advance(objective, Player, QuestId);

        Messages.Should().Equal("[The Story] Completed sequences: 1 / 2");
        _service.GetCurrentStateText(objective, Player, QuestId).Should().Be("1 / 2 Completed sequences");
        _service.IsComplete(objective, Player, QuestId).Should().BeFalse();
        _service.Advance(objective, Player, QuestId);
        _service.IsComplete(objective, Player, QuestId).Should().BeTrue();

        var saved = _db.Saved.Count;
        _service.Advance(objective, Player, QuestId);
        _db.Saved.Should().HaveCount(saved, "a finished counter credits nothing and saves nothing");
    }

    [Test]
    public void A_combat_objective_with_no_counter_reads_not_applicable()
    {
        var objective = new CombatObjective("sequence", "Completed sequences", 2);

        _service.GetCurrentStateText(objective, Player, QuestId).Should().Be("N/A");
        _service.IsComplete(objective, Player, QuestId).Should().BeFalse();
    }

    // ---- twin pistol trial

    [Test]
    public void A_twin_pistol_trial_is_complete_with_its_proof_and_has_no_counter()
    {
        var objective = new TwinPistolTrialObjective(KeyItemType.TwinSunsCanyonFiringTrace, "Fire the trial rounds.");

        _service.Initialize(objective, Player, QuestId);
        _service.Advance(objective, Player, QuestId);
        _db.Saved.Should().BeEmpty();
        Messages.Should().BeEmpty();

        _service.IsComplete(objective, Player, QuestId).Should().BeFalse();
        _service.GetCurrentStateText(objective, Player, QuestId).Should().Be("Fire the trial rounds.");
        _hasKeyItem = true;
        _service.IsComplete(objective, Player, QuestId).Should().BeTrue();
        _service.GetCurrentStateText(objective, Player, QuestId).Should().Be("Fire the trial rounds. {COMPLETE}");
    }

    // ---- a quest state

    [Test]
    public void A_quest_state_is_complete_when_the_objective_service_says_every_objective_is()
    {
        var state = new QuestStateDetail();
        state.AddObjective(new CollectItemObjective(Resref, 1));
        state.AddObjective(new KillTargetObjective(FrogGroup, 1));
        _service.Initialize(state.GetObjectives().First(), Player, QuestId);
        _service.Initialize(state.GetObjectives().Last(), Player, QuestId);

        state.IsComplete(_service, Player, QuestId).Should().BeFalse();
        _service.Advance(state.GetObjectives().First(), Player, QuestId);
        state.IsComplete(_service, Player, QuestId).Should().BeFalse("the kill step is still open");
        _service.Advance(state.GetObjectives().Last(), Player, QuestId);
        state.IsComplete(_service, Player, QuestId).Should().BeTrue();
        new QuestStateDetail().IsComplete(_service, Player, QuestId).Should().BeTrue("a state with no objective is complete");
    }

    // ---- the family

    [Test]
    public void Every_concrete_objective_type_has_a_case_in_each_member()
    {
        var objectiveTypes = typeof(IQuestObjective).Assembly.GetTypes()
            .Where(type => typeof(IQuestObjective).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false })
            .ToList();
        objectiveTypes.Should().Contain(new[]
        {
            typeof(CollectItemObjective), typeof(KillTargetObjective), typeof(BeastAssistedKillObjective),
            typeof(CapstoneProofKillObjective), typeof(CombatObjective), typeof(TwinPistolTrialObjective)
        });

        foreach (var type in objectiveTypes)
        {
            var objective = (IQuestObjective)RuntimeHelpers.GetUninitializedObject(type);
            var members = new Dictionary<string, Action>
            {
                ["Initialize"] = () => _service.Initialize(objective, Player, QuestId),
                ["Advance"] = () => _service.Advance(objective, Player, QuestId),
                ["IsComplete"] = () => _service.IsComplete(objective, Player, QuestId),
                ["GetCurrentStateText"] = () => _service.GetCurrentStateText(objective, Player, QuestId)
            };
            foreach (var (name, call) in members)
            {
                Exception? thrown = null;
                try
                {
                    call();
                }
                catch (Exception exception)
                {
                    thrown = exception;
                }

                (thrown is ArgumentOutOfRangeException { ParamName: "objective" })
                    .Should().BeFalse($"{type.Name} has a case in {name}: {thrown?.Message}");
            }

            if (objective is KillTargetObjective kill)
            {
                var count = () => _service.CountsKill(kill, Player, Creature);
                count.Should().NotThrow($"{type.Name} has a case in CountsKill");
            }
        }
    }

    [Test]
    public void An_objective_type_no_case_handles_is_an_error_in_each_member()
    {
        var unknown = new UnknownObjective();

        foreach (var call in new Action[]
                 {
                     () => _service.Initialize(unknown, Player, QuestId),
                     () => _service.Advance(unknown, Player, QuestId),
                     () => _service.IsComplete(unknown, Player, QuestId),
                     () => _service.GetCurrentStateText(unknown, Player, QuestId)
                 })
        {
            call.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*UnknownObjective*");
        }
    }

    [Test]
    public void The_objective_types_hold_only_their_values()
    {
        foreach (var type in new[]
                 {
                     typeof(CollectItemObjective), typeof(KillTargetObjective), typeof(BeastAssistedKillObjective),
                     typeof(CapstoneProofKillObjective), typeof(TwinPistolTrialObjective)
                 })
        {
            type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(method => !method.IsSpecialName)
                .Should().BeEmpty($"{type.Name} keeps its values and what an objective does is the objective service's");
        }
        typeof(IQuestObjective).GetMembers().Should().BeEmpty();
    }

    [Test]
    public void The_registration_is_a_rerun_handler_of_the_module_cache_that_gives_the_registry_and_the_encounters_the_checker()
    {
        var method = typeof(QuestObjectiveService).GetMethod(nameof(QuestObjectiveService.RegisterQuestRules))!;
        method.GetCustomAttributes(typeof(BootPhaseAttribute), false).Cast<BootPhaseAttribute>()
            .Should().ContainSingle().Which.Reload.Should().Be(BootReload.Rerun);
        method.GetCustomAttributes(typeof(NWNEventHandler), false).Cast<NWNEventHandler>()
            .Should().ContainSingle().Which.Script.Should().Be(ScriptName.OnModuleCacheBefore);

        var quest = ScriptedProxy.Create<IQuestService>(out var questScript);
        var encounters = ScriptedProxy.Create<IQuestEncounterService>(out var encounterScript);
        var service = new QuestObjectiveService(_db, ScriptedProxy.Create<ICacheService>(out _), ScriptedProxy.Create<IItemService>(out _),
            quest, encounters, ScriptedProxy.Create<INPCGroupService>(out _), ScriptedProxy.Create<ICapstoneProofService>(out _),
            ScriptedProxy.Create<IKeyItemService>(out _));
        questScript.On("RegisterQuestRules", arguments => null);
        encounterScript.On("RegisterQuestRules", arguments => null);

        service.RegisterQuestRules();

        questScript.Calls.Should().ContainSingle().Which.Arguments[0].Should().BeSameAs(service);
        encounterScript.Calls.Should().ContainSingle().Which.Arguments[0].Should().BeSameAs(service);
    }

    private sealed class UnknownObjective : IQuestObjective
    {
    }

    private sealed class UnknownKillObjective : KillTargetObjective
    {
        public UnknownKillObjective()
            : base(FrogGroup, 1)
        {
        }
    }
}
