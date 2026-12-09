using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The contract board's private collaborator (P5-12i2): the board creates it with its database, its item service and itself. The tests
/// build it the same way over an in-memory database and a scripted board, and the engine is a recording fake.
/// </summary>
public class QuestContractFactoryTests
{
    private const uint Worker = 1001;
    private const uint TurnedInItem = 5001;

    private InMemoryDBService _db = null!;
    private ScriptedProxy _board = null!;
    private ScriptedProxy _items = null!;
    private QuestContractFactory _factory = null!;
    private FakeNWScript _engine = null!;
    private readonly List<IDisposable> _scopes = new();

    [SetUp]
    public void SetUp()
    {
        _db = new InMemoryDBService();
        var board = ScriptedProxy.Create<IQuestContractBoardService>(out _board);
        var items = ScriptedProxy.Create<IItemDisplayService>(out _items);
        _items.On(nameof(IItemDisplayService.GetIconResref), _ => "icon_blaster");
        _factory = new QuestContractFactory(_db, items, board);

        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetObjectUUID", arguments => "uuid-" + (uint)arguments[0]!);
        _engine.SetReturnHandler("GetName", arguments => (uint)arguments[0]! == TurnedInItem ? "Blaster Rifle" : "Worker");
        _engine.SetReturn("GetResRef", "wpn_blaster");
        _engine.SetReturn("GetItemStackSize", 2);
        var objects = new FakeObjectPlugin();
        objects.SetReturn("Serialize", "serialized-item");
        _scopes.Add(NWScriptRuntime.Override(_engine));
        _scopes.Add(ObjectPluginRuntime.Override(objects));
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var scope in Enumerable.Reverse(_scopes))
            scope.Dispose();
        _scopes.Clear();
    }

    [Test]
    public void BuildQuestId_PrependsContractPrefix()
    {
        QuestContractFactory.BuildQuestId("abc123").Should().Be("qcontract_abc123");
    }

    [Test]
    public void BuildQuest_MapsNameAndDisablesRepeatAndRewardSelection()
    {
        var contract = CreateContract();

        var quest = _factory.BuildQuest(contract);

        quest.QuestId.Should().Be(QuestContractFactory.BuildQuestId(contract.Id));
        quest.Name.Should().Be($"Contract: {contract.Title}");
        quest.IsRepeatable.Should().BeFalse();
        quest.AllowRewardSelection.Should().BeFalse();
        quest.CountsTowardAchievements.Should().BeFalse();
        quest.CollectedItemHandler.Should().NotBeNull();
    }

    [Test]
    public void BuildQuest_CreatesSingleStateWithOneCollectItemObjectivePerContractObjective()
    {
        var contract = CreateContract();

        var quest = _factory.BuildQuest(contract);

        quest.States.Should().ContainSingle().Which.Key.Should().Be(1);
        var objectives = quest.States[1].GetObjectives().Cast<CollectItemObjective>().ToList();
        objectives.Should().HaveCount(2);

        objectives[0].Resref.Should().Be("wpn_blaster");
        GetObjectiveQuantity(objectives[0]).Should().Be(3);
        objectives[0].ProducerRequirement.Should().Be(CollectItemProducerRequirementType.None);

        objectives[1].Resref.Should().Be("crafted_part");
        GetObjectiveQuantity(objectives[1]).Should().Be(5);
        objectives[1].ProducerRequirement.Should().Be(CollectItemProducerRequirementType.None);
    }

    [Test]
    public void BuildQuest_AddsContractPrerequisiteAndReward()
    {
        var contract = CreateContract();

        var quest = _factory.BuildQuest(contract);

        quest.Prerequisites.Should().ContainSingle();
        var prerequisite = quest.Prerequisites[0].Should().BeOfType<QuestContractPrerequisite>().Which;
        prerequisite.ContractId.Should().Be(contract.Id);

        quest.Rewards.Should().ContainSingle();
        var reward = quest.Rewards[0].Should().BeOfType<QuestContractReward>().Which;
        reward.ContractId.Should().Be(contract.Id);
        reward.IsSelectable.Should().BeFalse();
    }

    [Test]
    public void BuildQuest_JournalTextContainsDescriptionAndObjectiveLines()
    {
        var contract = CreateContract();

        var quest = _factory.BuildQuest(contract);

        var journalText = quest.States[1].JournalText;
        journalText.Should().Contain("This is a player-posted contract.");
        journalText.Should().Contain(contract.Description);
        journalText.Should().Contain("3x Blaster Rifle");
        journalText.Should().Contain("5x Crafted Part");
    }

    [Test]
    public void BuildQuest_PreservesMaximumStackQuantity()
    {
        var contract = CreateContract();
        contract.Objectives[0].Quantity = QuestContractBoardService.MaxObjectiveQuantity;

        var quest = _factory.BuildQuest(contract);
        var objective = quest.States[1].GetObjectives().Cast<CollectItemObjective>().First();

        GetObjectiveQuantity(objective).Should().Be(QuestContractBoardService.MaxObjectiveQuantity);
        quest.States[1].JournalText.Should().Contain("99x Blaster Rifle");
    }

    [Test]
    public void Abandoning_the_quest_asks_the_board_that_built_it_to_release_that_players_submissions()
    {
        var contract = CreateContract();
        _board.On(nameof(IQuestContractBoardService.ReleaseSubmissions), _ => null);
        var quest = _factory.BuildQuest(contract);

        quest.OnAbandonActions.Should().ContainSingle().Which.Invoke(Worker);

        _board.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(contract.Id, "uuid-" + Worker);
    }

    [Test]
    public void A_turned_in_item_of_a_published_contract_is_held_in_the_players_submission()
    {
        var contract = CreateContract();
        contract.Status = QuestContractStatus.Published;
        contract.CompletionsRemaining = 1;
        _db.With(contract);
        var submission = new QuestContractDelivery { PlayerId = "uuid-" + Worker, SourceContractId = contract.Id };
        _board.On(nameof(IQuestContractBoardService.GetOrCreateSubmission), _ => submission);
        var quest = _factory.BuildQuest(contract);

        quest.CollectedItemHandler(Worker, TurnedInItem);

        _board.Calls.Should().ContainSingle().Which.Arguments.Should().Equal("uuid-" + Worker, contract);
        var item = submission.Items.Should().ContainSingle().Subject;
        item.Data.Should().Be("serialized-item");
        item.Name.Should().Be("Blaster Rifle");
        item.Resref.Should().Be("wpn_blaster");
        item.StackSize.Should().Be(2);
        item.IconResref.Should().Be("icon_blaster");
        _db.Saved.Should().ContainSingle().Which.Should().BeSameAs(submission);
    }

    [Test]
    public void A_turned_in_item_of_a_contract_that_is_no_longer_active_goes_back_to_the_player_as_a_delivery()
    {
        var contract = CreateContract();
        contract.Status = QuestContractStatus.Cancelled;
        _db.With(contract);
        var refund = new QuestContractDelivery { PlayerId = "uuid-" + Worker };
        _board.On(nameof(IQuestContractBoardService.GetOrCreatePendingDelivery), _ => refund);
        var quest = _factory.BuildQuest(contract);

        quest.CollectedItemHandler(Worker, TurnedInItem);

        _board.Calls.Should().ContainSingle().Which.Arguments.Should().Equal("uuid-" + Worker, contract.Id, contract.Title);
        refund.Items.Should().ContainSingle().Which.Name.Should().Be("Blaster Rifle");
        _db.Saved.Should().ContainSingle().Which.Should().BeSameAs(refund);
        _engine.CallsTo("SendMessageToPC").Should().ContainSingle().Which.Arguments[1].Should()
            .Be("This contract is no longer active. Your items have been placed in a delivery - claim them at any contract board.");
    }

    private static QuestContract CreateContract()
    {
        return new QuestContract
        {
            Title = "Bounty: Blaster Rifles",
            Description = "Bring me what I need.",
            Objectives = new List<QuestContractObjective>
            {
                new QuestContractObjective
                {
                    ItemResref = "wpn_blaster",
                    ItemName = "Blaster Rifle",
                    Quantity = 3
                },
                new QuestContractObjective
                {
                    ItemResref = "crafted_part",
                    ItemName = "Crafted Part",
                    Quantity = 5
                }
            }
        };
    }

    private static int GetObjectiveQuantity(CollectItemObjective objective)
    {
        return (int)typeof(CollectItemObjective)
            .GetField("_quantity", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(objective)!;
    }
}
