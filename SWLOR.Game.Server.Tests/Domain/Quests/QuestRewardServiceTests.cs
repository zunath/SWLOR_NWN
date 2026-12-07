using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Quests;

/// <summary>
/// What the quest rewards do (P5-12i1): the bodies that were the members of the reward types, now on <see cref="QuestRewardService"/>, over
/// scripted neighbours, an in-memory database and a recording engine. Every concrete reward type must have a case in each member, found by
/// reflection over the interface's implementations.
/// </summary>
[TestFixture]
public class QuestRewardServiceTests
{
    private const uint Player = 11;

    private FakeNWScript _engine = null!;
    private IDisposable _engineScope = null!;
    private InMemoryDBService _db = null!;
    private Player _record = null!;
    private QuestRewardService _service = null!;
    private ScriptedProxy _quest = null!;
    private ScriptedProxy _faction = null!;
    private ScriptedProxy _keyItem = null!;
    private ScriptedProxy _craftSessions = null!;
    private ScriptedProxy _board = null!;
    private ScriptedProxy _gui = null!;
    private ScriptedProxy _giver = null!;
    private IQuestRewardGiver _giverInstance = null!;
    private List<string> Messages => _engine.CallsTo("SendMessageToPC").Select(call => (string)call.Arguments[1]!).ToList();

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetObjectUUID", _ => "player");
        _engine.SetReturnHandler("GetName", _ => "Hero");
        _engineScope = NWScriptRuntime.Override(_engine);

        _record = new Player("player");
        _db = new InMemoryDBService().With(_record);
        var cache = ScriptedProxy.Create<ICacheService>(out var cacheScript);
        cacheScript.On("GetItemNameByResref", _ => "Plasteel");
        var keyItem = ScriptedProxy.Create<IKeyItemService>(out _keyItem);
        _keyItem.On("GiveKeyItem", _ => null).On("GetKeyItem", _ => new KeyItemAttribute(KeyItemCategoryType.Invalid, "Old Datapad", true, "A datapad."));
        var quest = ScriptedProxy.Create<IQuestService>(out _quest);
        _quest.On("CalculateQuestGoldReward", arguments => (int)arguments[2]! + 1);
        var faction = ScriptedProxy.Create<IFactionService>(out _faction);
        _faction.On("AdjustPlayerFactionStanding", _ => null).On("AdjustPlayerFactionPoints", _ => null)
            .On("GetFactionDetail", _ => new FactionAttribute("Mandalorian", ""));
        var craftSessions = ScriptedProxy.Create<ICraftSessionsService>(out _craftSessions);
        _craftSessions.On("GrantPendingXp", _ => true);
        var board = ScriptedProxy.Create<IQuestContractBoardService>(out _board);
        _board.On("CompleteContract", _ => null).On("ClaimDeliveries", _ => null);
        var gui = ScriptedProxy.Create<IGuiService>(out _gui);
        _gui.On("PublishRefreshEvent", _ => null);
        _giverInstance = ScriptedProxy.Create<IQuestRewardGiver>(out _giver);
        _giver.On("CalculateGPReward", arguments => (int)arguments[2]! * 2).On("GiveGuildPoints", _ => null)
            .On("GetGuild", _ => new GuildAttribute("Smithery Guild", true))
            .On("GetGuildTaskXpSkill", _ => SkillType.Smithery)
            .On("CalculateGuildTaskXp", _ => 40);

        _service = new QuestRewardService(_db, cache, keyItem, quest, faction, craftSessions, board, gui);
        _service.RegisterRewardGiver(_giverInstance);
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    // ---- giving

    [Test]
    public void Gold_goes_through_the_quest_bonus_calculation_and_is_paid()
    {
        _service.GiveReward(new GoldReward(100, false, true), Player);

        _quest.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Player, true, 100);
        _engine.CallsTo("GiveGoldToCreature").Should().ContainSingle().Which.Arguments.Should().Equal(Player, 101);
    }

    [Test]
    public void XP_is_added_to_the_unallocated_pool_and_the_player_is_told()
    {
        _record.UnallocatedXP = 5;

        _service.GiveReward(new XPReward(250, false), Player);

        _record.UnallocatedXP.Should().Be(255);
        _db.Saved.Should().ContainSingle();
        Messages.Should().Equal("You earned 250 XP!");
    }

    [Test]
    public void An_item_reward_creates_the_stack_on_the_player()
    {
        _service.GiveReward(new ItemReward("plasteel", 3, false), Player);

        _engine.CallsTo("CreateItemOnObject").Should().ContainSingle().Which.Arguments.Take(3).Should().Equal("plasteel", Player, 3);
    }

    [Test]
    public void A_key_item_reward_gives_the_key_item()
    {
        _service.GiveReward(new KeyItemReward(KeyItemType.TwinSunsCanyonFiringTrace, false), Player);

        _keyItem.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Player, KeyItemType.TwinSunsCanyonFiringTrace);
    }

    [Test]
    public void Guild_points_are_worked_out_by_the_guild_and_then_given()
    {
        _service.GiveReward(new GPReward(GuildType.SmitheryGuild, 30, false), Player);

        _giver.Calls.Select(call => call.Member).Should().Equal("CalculateGPReward", "GiveGuildPoints");
        _giver.Calls[1].Arguments.Should().Equal(Player, GuildType.SmitheryGuild, 60);
    }

    [Test]
    public void The_faction_rewards_adjust_standing_and_points_and_a_negative_points_amount_is_made_positive()
    {
        _service.GiveReward(new FactionStandingReward(FactionType.Mandalorian, -5, false), Player);
        _service.GiveReward(new FactionPointsReward(FactionType.Mandalorian, -7, false), Player);

        _faction.Calls.Where(call => call.Member != "GetFactionDetail").Select(call => (call.Member, call.Arguments[2]))
            .Should().Equal(("AdjustPlayerFactionStanding", (object)(-5)), ("AdjustPlayerFactionPoints", (object)7));
    }

    [Test]
    public void A_guild_task_xp_reward_pays_the_craft_xp_recorded_with_the_completion()
    {
        _service.GiveReward(new GuildTaskXpReward(GuildType.SmitheryGuild, "b_pglove", 1, true), Player);

        _craftSessions.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Player);
    }

    [Test]
    public void A_contract_reward_settles_the_escrow_refreshes_the_board_and_tells_the_player()
    {
        var contract = new QuestContract
        {
            Id = "contract", Title = "Ore", Status = QuestContractStatus.Published, CompletionsRemaining = 1, RewardCredits = 500
        };
        _db.With(contract);

        _service.GiveReward(new QuestContractReward("contract"), Player);

        _board.Calls.Select(call => call.Member).Should().Equal("CompleteContract", "ClaimDeliveries");
        _board.Calls[0].Arguments.Should().Equal(contract, "player");
        _gui.Calls.Should().ContainSingle().Which.Arguments[1].Should().BeOfType<QuestContractPublishedRefreshEvent>();
        Messages.Should().ContainSingle().Which.Should().StartWith("Your reward for 'Ore' is ready.");
    }

    [Test]
    public void A_contract_reward_with_no_escrow_left_pays_nothing_and_says_so()
    {
        _db.With(new QuestContract { Id = "contract", Title = "Ore", Status = QuestContractStatus.Fulfilled, CompletionsRemaining = 0 });

        _service.GiveReward(new QuestContractReward("contract"), Player);

        _board.Calls.Should().BeEmpty();
        _gui.Calls.Should().BeEmpty();
        Messages.Should().Equal("The contract 'Ore' is no longer active. No reward could be paid.");
    }

    [Test]
    public void A_contract_reward_for_a_contract_that_is_gone_does_nothing()
    {
        _service.GiveReward(new QuestContractReward("missing"), Player);

        _board.Calls.Should().BeEmpty();
        Messages.Should().BeEmpty();
    }

    // ---- menu names

    [Test]
    public void The_menu_names_are_the_ones_the_reward_types_showed()
    {
        _service.GetMenuName(new GoldReward(1500, true, false)).Should().Be("1500 Credits");
        _service.GetMenuName(new XPReward(2200, true)).Should().Be("2200 XP");
        _service.GetMenuName(new ItemReward("plasteel", 1, true)).Should().Be("Plasteel");
        _service.GetMenuName(new ItemReward("plasteel", 4, true)).Should().Be("4x Plasteel");
        _service.GetMenuName(new KeyItemReward(KeyItemType.TwinSunsCanyonFiringTrace, true)).Should().Be("Old Datapad");
        _service.GetMenuName(new GPReward(GuildType.SmitheryGuild, 25, true)).Should().Be("25 Smithery Guild GP");
        _service.GetMenuName(new FactionStandingReward(FactionType.Mandalorian, 3, true)).Should().Be("Mandalorian standing");
        _service.GetMenuName(new FactionPointsReward(FactionType.Mandalorian, 3, true)).Should().Be("Mandalorian points");
        _service.GetMenuName(new GuildTaskXpReward(GuildType.SmitheryGuild, "b_pglove", 1, true)).Should().Be("Skill XP");
        _service.GetMenuName(new QuestContractReward("contract")).Should().Be("Contract Reward");
    }

    // ---- guild task XP

    [Test]
    public void The_guild_task_xp_preview_is_the_xp_the_guild_says_for_the_task()
    {
        var reward = new GuildTaskXpReward(GuildType.SmitheryGuild, "b_pglove", 2, true);

        _service.PreviewGuildTaskXp(reward, Player).Should().Be(40);

        _giver.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(Player, GuildType.SmitheryGuild, "b_pglove", 2, true);
    }

    [Test]
    public void The_guild_task_xp_is_recorded_as_waiting_craft_xp_on_the_record_the_completion_saves()
    {
        var reward = new GuildTaskXpReward(GuildType.SmitheryGuild, "b_pglove", 1, true);
        var record = new Player("player") { PendingCraftXp = null! };

        _service.SaveWithCompletion(reward, Player, record);
        record.PendingCraftXp.Should().Equal(new Dictionary<SkillType, int> { [SkillType.Smithery] = 40 });
        _service.SaveWithCompletion(reward, Player, record);

        record.PendingCraftXp[SkillType.Smithery].Should().Be(80, "a second hand-in adds to what is waiting");
        _db.Saved.Should().BeEmpty("the caller saves it with the completion");
    }

    [Test]
    public void A_task_that_gives_no_xp_records_nothing()
    {
        _giver.On("CalculateGuildTaskXp", _ => 0);
        var record = new Player("player");

        _service.SaveWithCompletion(new GuildTaskXpReward(GuildType.HuntersGuild, "x", 1, false), Player, record);

        record.PendingCraftXp.Should().BeEmpty();
    }

    // ---- the giver

    [Test]
    public void The_guild_rewards_need_the_giver_the_guild_service_registers()
    {
        var bare = new QuestRewardService(_db, ScriptedProxy.Create<ICacheService>(out _), ScriptedProxy.Create<IKeyItemService>(out _),
            ScriptedProxy.Create<IQuestService>(out _), ScriptedProxy.Create<IFactionService>(out _), ScriptedProxy.Create<ICraftSessionsService>(out _),
            ScriptedProxy.Create<IQuestContractBoardService>(out _), ScriptedProxy.Create<IGuiService>(out _));

        var give = () => bare.GiveReward(new GPReward(GuildType.SmitheryGuild, 1, false), Player);
        var name = () => bare.GetMenuName(new GPReward(GuildType.SmitheryGuild, 1, false));
        var preview = () => bare.PreviewGuildTaskXp(new GuildTaskXpReward(GuildType.SmitheryGuild, "x", 1, true), Player);

        give.Should().Throw<InvalidOperationException>("the boot handler has not run");
        name.Should().Throw<InvalidOperationException>();
        preview.Should().Throw<InvalidOperationException>();
    }

    [Test]
    public void Registering_the_same_giver_twice_keeps_one()
    {
        _service.RegisterRewardGiver(_giverInstance);

        _service.GiveReward(new GPReward(GuildType.SmitheryGuild, 30, false), Player);

        _giver.Calls.Should().HaveCount(2, "one calculation and one grant");
    }

    // ---- the family

    [Test]
    public void Every_concrete_reward_type_has_a_case_in_giving_and_in_the_menu_name()
    {
        var types = typeof(IQuestReward).Assembly.GetTypes()
            .Where(type => typeof(IQuestReward).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false })
            .ToList();
        types.Should().Contain(new[]
        {
            typeof(GoldReward), typeof(XPReward), typeof(ItemReward), typeof(KeyItemReward), typeof(GPReward), typeof(FactionStandingReward),
            typeof(FactionPointsReward), typeof(GuildTaskXpReward), typeof(QuestContractReward)
        });

        foreach (var type in types)
        {
            var reward = (IQuestReward)RuntimeHelpers.GetUninitializedObject(type);
            foreach (var (name, call) in new Dictionary<string, Action>
                     {
                         ["GiveReward"] = () => _service.GiveReward(reward, Player),
                         ["GetMenuName"] = () => _service.GetMenuName(reward)
                     })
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

                (thrown is ArgumentOutOfRangeException { ParamName: "reward" }).Should().BeFalse($"{type.Name} has a case in {name}: {thrown?.Message}");
            }
        }
    }

    [Test]
    public void Every_reward_that_is_saved_with_the_completion_has_a_case_in_saving()
    {
        var types = typeof(IQuestReward).Assembly.GetTypes()
            .Where(type => typeof(IQuestRewardSavedWithCompletion).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false })
            .ToList();
        types.Should().Equal(typeof(GuildTaskXpReward));

        foreach (var type in types)
        {
            var reward = (IQuestRewardSavedWithCompletion)RuntimeHelpers.GetUninitializedObject(type);
            var save = () => _service.SaveWithCompletion(reward, Player, new Player("player"));

            save.Should().NotThrow<ArgumentOutOfRangeException>($"{type.Name} has a case in SaveWithCompletion");
        }
    }

    [Test]
    public void A_reward_type_no_case_handles_is_an_error()
    {
        foreach (var call in new Action[]
                 {
                     () => _service.GiveReward(new UnknownReward(), Player),
                     () => _service.GetMenuName(new UnknownReward()),
                     () => _service.SaveWithCompletion(new UnknownSavedReward(), Player, new Player("player"))
                 })
        {
            call.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*Unknown*");
        }
    }

    [Test]
    public void The_reward_types_hold_only_their_values()
    {
        foreach (var type in typeof(IQuestReward).Assembly.GetTypes()
                     .Where(type => typeof(IQuestReward).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false }))
        {
            type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(method => !method.IsSpecialName)
                .Should().BeEmpty($"{type.Name} keeps its values and what a reward does is the reward service's");
        }
        typeof(IQuestReward).GetMembers().Select(member => member.Name).Should().Equal("get_IsSelectable", "IsSelectable");
    }

    private sealed class UnknownReward : IQuestReward
    {
        public bool IsSelectable => false;
    }

    private sealed class UnknownSavedReward : IQuestRewardSavedWithCompletion
    {
        public bool IsSelectable => false;
    }
}
