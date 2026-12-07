using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Quests;

/// <summary>
/// Whether a player meets a quest prerequisite (P5-12i1): the bodies that were the members of the prerequisite types, now on
/// <see cref="QuestPrerequisiteService"/>. Every concrete prerequisite type must have a case, found by reflection over the interface's
/// implementations.
/// </summary>
[TestFixture]
public class QuestPrerequisiteServiceTests
{
    private const uint Player = 11;

    private FakeNWScript _engine = null!;
    private IDisposable _engineScope = null!;
    private InMemoryDBService _db = null!;
    private Player _record = null!;
    private QuestPrerequisiteService _service = null!;
    private bool _hasKeyItem;
    private string _cdKey = "player-key";

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetObjectUUID", _ => "player");
        _engine.SetReturnHandler("GetPCPublicCDKey", _ => _cdKey);
        _engineScope = NWScriptRuntime.Override(_engine);

        _record = new Player("player");
        _db = new InMemoryDBService().With(_record);
        _hasKeyItem = false;
        _cdKey = "player-key";
        var keyItem = ScriptedProxy.Create<IKeyItemService>(out var script);
        script.On("HasKeyItem", _ => _hasKeyItem);
        _service = new QuestPrerequisiteService(_db, keyItem);
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    [Test]
    public void A_required_quest_is_met_only_after_it_was_completed_at_least_once()
    {
        var prerequisite = new RequiredQuestPrerequisite("earlier");

        _service.MeetsPrerequisite(prerequisite, Player).Should().BeFalse("the player never took the quest");
        _record.Quests["earlier"] = new PlayerQuest { CurrentState = 1, TimesCompleted = 0 };
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeFalse("the quest is accepted but not completed");
        _record.Quests["earlier"].TimesCompleted = 1;
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeTrue();
    }

    [Test]
    public void A_required_key_item_asks_the_key_item_service()
    {
        var prerequisite = new RequiredKeyItemPrerequisite(KeyItemType.TwinSunsCanyonFiringTrace);

        _service.MeetsPrerequisite(prerequisite, Player).Should().BeFalse();
        _hasKeyItem = true;
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeTrue();
    }

    [Test]
    public void A_required_skill_rank_needs_the_skill_at_that_rank_or_higher()
    {
        var prerequisite = new RequiredSkillRankPrerequisite(SkillType.Armor, 20);

        _service.MeetsPrerequisite(prerequisite, Player).Should().BeFalse("the player has no record of the skill");
        _record.Skills[SkillType.Armor] = new PlayerSkill { Rank = 19 };
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeFalse();
        _record.Skills[SkillType.Armor].Rank = 20;
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeTrue();
        _record.Skills[SkillType.Armor].Rank = 50;
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeTrue();
    }

    [Test]
    public void A_required_faction_standing_needs_that_standing_and_no_record_counts_as_zero()
    {
        var positive = new RequiredFactionStandingPrerequisite(FactionType.Mandalorian, 100);
        var zero = new RequiredFactionStandingPrerequisite(FactionType.Mandalorian, 0);

        _service.MeetsPrerequisite(positive, Player).Should().BeFalse();
        _service.MeetsPrerequisite(zero, Player).Should().BeTrue("no record is a standing of 0");
        _record.Factions[FactionType.Mandalorian] = new PlayerFactionStanding { Standing = 99 };
        _service.MeetsPrerequisite(positive, Player).Should().BeFalse();
        _record.Factions[FactionType.Mandalorian].Standing = 100;
        _service.MeetsPrerequisite(positive, Player).Should().BeTrue();
    }

    [Test]
    public void A_contract_can_be_accepted_while_published_with_completions_left_by_someone_who_is_not_its_author()
    {
        var contract = new QuestContract
        {
            Id = "contract",
            Status = QuestContractStatus.Published,
            CompletionsRemaining = 1,
            AuthorPlayerId = "author",
            AuthorCDKey = "author-key"
        };
        _db.With(contract);
        var prerequisite = new QuestContractPrerequisite("contract");

        _service.MeetsPrerequisite(prerequisite, Player).Should().BeTrue();

        contract.AuthorPlayerId = "player";
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeFalse("the author cannot take their own contract");
        contract.AuthorPlayerId = "author";
        _cdKey = "author-key";
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeFalse("an alt on the author's account cannot either");
        _cdKey = "player-key";
        contract.AuthorCDKey = string.Empty;
        _cdKey = string.Empty;
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeTrue("a blank author key matches nobody");
        contract.CompletionsRemaining = 0;
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeFalse("no completions remain");
        contract.CompletionsRemaining = 1;
        contract.Status = QuestContractStatus.Cancelled;
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeFalse("it is no longer published");
        _service.MeetsPrerequisite(new QuestContractPrerequisite("missing"), Player).Should().BeFalse("a contract that is gone cannot be taken");
    }

    [Test]
    public void The_daily_supply_order_opens_again_a_day_after_the_last_completion()
    {
        var prerequisite = new EshanDailySupplyPrerequisite("supply");

        _service.MeetsPrerequisite(prerequisite, Player).Should().BeTrue("the player never took the order");
        _record.Quests["supply"] = new PlayerQuest { CurrentState = 1, DateLastCompleted = null };
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeFalse("the current order is active");
        _record.Quests["supply"].DateLastCompleted = DateTime.UtcNow.AddHours(-1);
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeFalse("it was completed an hour ago");
        _record.Quests["supply"].DateLastCompleted = DateTime.UtcNow.AddHours(-25);
        _service.MeetsPrerequisite(prerequisite, Player).Should().BeTrue();
    }

    [Test]
    public void Every_concrete_prerequisite_type_has_a_case()
    {
        var types = typeof(IQuestPrerequisite).Assembly.GetTypes()
            .Where(type => typeof(IQuestPrerequisite).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false })
            .ToList();
        types.Should().Contain(new[]
        {
            typeof(RequiredQuestPrerequisite), typeof(RequiredKeyItemPrerequisite), typeof(RequiredSkillRankPrerequisite),
            typeof(RequiredFactionStandingPrerequisite), typeof(QuestContractPrerequisite), typeof(EshanDailySupplyPrerequisite)
        });

        foreach (var type in types)
        {
            var prerequisite = (IQuestPrerequisite)RuntimeHelpers.GetUninitializedObject(type);
            Exception? thrown = null;
            try
            {
                _service.MeetsPrerequisite(prerequisite, Player);
            }
            catch (Exception exception)
            {
                thrown = exception;
            }

            (thrown is ArgumentOutOfRangeException { ParamName: "prerequisite" }).Should().BeFalse($"{type.Name} has a case: {thrown?.Message}");
        }
    }

    [Test]
    public void A_prerequisite_type_no_case_handles_is_an_error()
    {
        var check = () => _service.MeetsPrerequisite(new UnknownPrerequisite(), Player);

        check.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*UnknownPrerequisite*");
    }

    [Test]
    public void The_prerequisite_types_hold_only_their_values()
    {
        foreach (var type in typeof(IQuestPrerequisite).Assembly.GetTypes()
                     .Where(type => typeof(IQuestPrerequisite).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false }
                                    && type.Namespace == typeof(IQuestPrerequisite).Namespace))
        {
            type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(method => !method.IsSpecialName)
                .Should().BeEmpty($"{type.Name} keeps its values and the check is the prerequisite service's");
        }
        typeof(IQuestPrerequisite).GetMembers().Should().BeEmpty();
    }

    private sealed class UnknownPrerequisite : IQuestPrerequisite
    {
    }
}
