using System.Numerics;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Tests.Core;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;
using SWLOR.NWN.API.Testing;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Tests.Domain.Items;

/// <summary>
/// Unit tests of the item use part: the engine is a recording fake with real local variables and a scripted world of items
/// (<see cref="ItemWorld"/>). The use limits are the requirement part's (<see cref="TestItemRequirementService"/>); the item
/// service the use part asks is the real one over it.
/// </summary>
[TestFixture]
public class ItemUseServiceTests
{
    private const uint User = 1001;
    private const uint Other = 1002;
    private const uint Target = 3001;
    private const uint Area1 = 4001;
    private const uint Area2 = 4002;
    private const uint ItemA = 2001;
    private const uint ItemB = 2002;
    private const uint Bag = 2003;
    private const uint ItemC = 2004;
    private const uint ObjectInvalid = ItemWorld.ObjectInvalid;
    private const string PlayerId = PlayerEngine.PlayerId;

    private FakeNWScript _engine = null!;
    private FakeEventsPlugin _events = null!;
    private FakePlayerPlugin _playerPlugin = null!;
    private LocalVariables _locals = null!;
    private ItemWorld _world = null!;
    private TestItemRequirementService _requirement = null!;
    private TestItemService _items = null!;
    private TestItemUseService _use = null!;
    private FacadeContainer _container = null!;
    private readonly List<IDisposable> _scopes = new();

    private readonly HashSet<uint> _players = new();
    private readonly HashSet<uint> _dms = new();
    private readonly Dictionary<uint, Vector3> _positions = new();
    private readonly Dictionary<string, string> _eventData = new();

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _events = new FakeEventsPlugin();
        _playerPlugin = new FakePlayerPlugin();
        _locals = new LocalVariables(_engine);
        _world = new ItemWorld(_engine);
        _players.Clear();
        _dms.Clear();
        _positions.Clear();
        _eventData.Clear();
        ScriptedItems.Details.Clear();

        _engine.SetReturnHandler("GetIsPC", args => _players.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetIsDM", args => _dms.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetObjectUUID", _ => PlayerId);
        _engine.SetReturnHandler("GetRacialType", _ => RacialType.Human);
        _engine.SetReturnHandler("GetPosition", args => _positions.GetValueOrDefault((uint)args[0]!));
        _engine.SetReturnHandler("Vector3", args => new Vector3((float)args[0]!, (float)args[1]!, (float)args[2]!));
        _engine.SetReturnHandler("StringToObject", args => uint.TryParse((string)args[0]!, out var id) ? id : ObjectInvalid);
        _engine.SetReturnHandler("GetArea", args => (uint)args[0]! == Target ? Area2 : Area1);
        _engine.SetReturn("OBJECT_SELF", User);
        _events.SetReturnHandler("GetEventData", args => _eventData.GetValueOrDefault((string)args[0]!, "0"));

        _scopes.Add(NWScriptRuntime.Override(_engine));
        _scopes.Add(EventsPluginRuntime.Override(_events));
        _scopes.Add(PlayerPluginRuntime.Override(_playerPlugin));

        _world.Add(User);
        _players.Add(User);
        _requirement = new TestItemRequirementService();
        _items = new TestItemService(_requirement);
        _use = new TestItemUseService(_items);
        _container = new FacadeContainer(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IItemService>(_items));
            services.Replace(ServiceDescriptor.Singleton<IItemRequirementService>(_requirement));
            services.Replace(ServiceDescriptor.Singleton<IItemUseService>(_use));
        });
        _scopes.Add(_container.Install());
    }

    [TearDown]
    public void TearDown()
    {
        for (var index = _scopes.Count - 1; index >= 0; index--)
            _scopes[index].Dispose();
        _scopes.Clear();
        _container.Dispose();
        ScriptedItems.Details.Clear();
    }

    // ---- the item cache

    [Test]
    public void CacheItemDefinitions_FillsTheDefinitionsAndTheBaseItemTable()
    {
        _engine.SetReturn("Get2DARowCount", 1);
        _world.TwoDA("baseitems", "CritThreat", 0, "2");
        ScriptedItems.Details["USED_ITEM"] = new ItemDetail();
        _use.Definitions.Add(typeof(ScriptedItems));
        ArrangeUse("USED_ITEM", null);

        _use.CacheItemDefinitions();
        _use.UseItem();

        _engine.CountOf("Get2DAString").Should().Be(3);
        _events.CountOf("SkipEvent").Should().Be(1, "the cached definition took the use over from the engine");
        _items.GetWeaponDamageAbilityType(BaseItem.Longsword).Should().Be(AbilityType.Invalid, "the definitions load leaves the mappings to the item service");
    }

    [Test]
    public void CacheData_FillsOnlyTheMappingsAndLeavesTheDefinitionsToTheUsePart()
    {
        _engine.SetReturn("Get2DARowCount", 2);
        ScriptedItems.Details["USED_ITEM"] = new ItemDetail();
        _use.Definitions.Add(typeof(ScriptedItems));
        ArrangeUse("USED_ITEM", null);

        _items.CacheData();
        _use.UseItem();

        _items.GetWeaponDamageAbilityType(BaseItem.Longsword).Should().Be(AbilityType.Might);
        _engine.CountOf("Get2DARowCount").Should().Be(0, "the base item table is the use part's");
        _events.CountOf("SkipEvent").Should().Be(0, "no definition was cached, so the use is left to the engine");
    }

    [Test]
    public void TheDefinitionsLoadStandsJustBeforeTheMappingsInTheManifestAndTheUsePartOwnsItsFourHandlers()
    {
        var handlers = typeof(ItemUseService).GetMethods()
            .Where(method => method.GetCustomAttributes(typeof(NWNEventHandler), false).Length > 0)
            .ToDictionary(
                method => method.Name,
                method => ((NWNEventHandler)method.GetCustomAttributes(typeof(NWNEventHandler), false)[0]).Script);

        handlers.Should().Equal(new Dictionary<string, string>
        {
            [nameof(ItemUseService.CacheItemDefinitions)] = ScriptName.OnModuleCacheBefore,
            [nameof(ItemUseService.EnsureAcquiredItemActivation)] = ScriptName.OnModuleAcquire,
            [nameof(ItemUseService.EnsureInventoryItemActivations)] = ScriptName.OnModuleEnter,
            [nameof(ItemUseService.UseItem)] = ScriptName.OnItemUseBefore,
        });
        var manifest = ScriptHandlerManifest.Parse(ScriptHandlerTestSupport.ShippedManifestText(), "ScriptHandlerOrder.txt");
        var cache = manifest.GetHandlers(ScriptName.OnModuleCacheBefore, false).ToList();
        var definitions = cache.IndexOf("SWLOR.Game.Server.Domain.Items.ItemUseService.CacheItemDefinitions");
        definitions.Should().BeGreaterThanOrEqualTo(0);
        cache[definitions + 1].Should().Be("SWLOR.Game.Server.Domain.Items.ItemService.CacheData", "master ran the definitions, then the mappings");
    }

    [Test]
    public void CacheData_ReadsTheBaseItemsTableAndRegistersTheDefinitions()
    {
        _engine.SetReturn("Get2DARowCount", 2);
        _world.TwoDA("baseitems", "CritThreat", 0, "2");
        _world.TwoDA("baseitems", "CritHitMult", 0, "3");
        _world.TwoDA("baseitems", "WeaponSize", 0, "4");
        ScriptedItems.Details["USED_ITEM"] = new ItemDetail();
        _use.Definitions.Add(typeof(ScriptedItems));
        ArrangeUse("USED_ITEM", null);

        _use.CacheItemDefinitions();
        _use.UseItem();

        _engine.CountOf("Get2DAString").Should().Be(6, "three columns for each of the two rows");
        _events.CountOf("SkipEvent").Should().Be(1, "the cached definition took the use over from the engine");
    }

    [Test]
    public void TheDefaultDefinitionSearchFindsTheServersItemLists()
    {
        var types = new ProbingItemUseService().Search().ToList();

        types.Should().NotBeEmpty();
        types.Should().OnlyContain(type => typeof(IItemListDefinition).IsAssignableFrom(type) && !type.IsAbstract && !type.IsInterface);
    }

    // ---- repairing activation actions

    [Test]
    public void EnsureAcquiredItemActivation_AddsTheDeclaredSpellOnce()
    {
        var spell = CastSpell.ACTIVATE_ITEM;
        RegisterItem("SPELL_ITEM", new ItemDetail { ActivationSpell = spell });
        _world.Add(ItemA, "SPELL_ITEM", BaseItem.MiscSmall);
        _engine.SetReturn("GetModuleItemAcquired", ItemA);

        _use.EnsureAcquiredItemActivation();

        _engine.CallsTo("ItemPropertyCastSpell").Should().ContainSingle()
            .Which.Arguments.Should().Equal(spell, CastSpellNumberUses.UNLIMITED_USE);
        var added = _engine.CallsTo("AddItemProperty").Should().ContainSingle().Subject;
        added.Arguments[0].Should().Be(DurationType.Permanent);
        added.Arguments[2].Should().Be(ItemA);
    }

    [Test]
    public void EnsureAcquiredItemActivation_LeavesAnItemThatAlreadyHasTheSpell()
    {
        RegisterItem("SPELL_ITEM", new ItemDetail { ActivationSpell = CastSpell.ACTIVATE_ITEM });
        _world.Add(ItemA, "SPELL_ITEM", BaseItem.MiscSmall);
        _world.AddProperty(ItemA, ItemPropertyType.DMG, costTableValue: 3);
        _world.AddProperty(ItemA, ItemPropertyType.CastSpell, (int)CastSpell.ACTIVATE_ITEM);
        _engine.SetReturn("GetModuleItemAcquired", ItemA);

        _use.EnsureAcquiredItemActivation();

        _engine.CountOf("AddItemProperty").Should().Be(0);
    }

    [Test]
    public void EnsureAcquiredItemActivation_RepairsTheSpellWhenOnlyAnotherCastSpellIsOnTheItem()
    {
        RegisterItem("SPELL_ITEM", new ItemDetail { ActivationSpell = CastSpell.ACTIVATE_ITEM });
        _world.Add(ItemA, "SPELL_ITEM", BaseItem.MiscSmall);
        _world.AddProperty(ItemA, ItemPropertyType.CastSpell, (int)CastSpell.AID_3);
        _engine.SetReturn("GetModuleItemAcquired", ItemA);

        _use.EnsureAcquiredItemActivation();

        _engine.CountOf("AddItemProperty").Should().Be(1);
    }

    [Test]
    public void EnsureAcquiredItemActivation_IgnoresItemsWithoutADefinitionOrASpellAndInvalidItems()
    {
        RegisterItem("PLAIN_ITEM", new ItemDetail());
        _world.Add(ItemA, "PLAIN_ITEM", BaseItem.MiscSmall);
        _world.Add(ItemB, "UNREGISTERED", BaseItem.MiscSmall);
        foreach (var item in new[] { ItemA, ItemB, ItemC })
        {
            _engine.SetReturn("GetModuleItemAcquired", item);
            _use.EnsureAcquiredItemActivation();
        }

        _engine.CountOf("AddItemProperty").Should().Be(0);
    }

    [Test]
    public void EnsureAcquiredItemActivation_RepairsTheContentsOfABagToo()
    {
        RegisterItem("SPELL_ITEM", new ItemDetail { ActivationSpell = CastSpell.ACTIVATE_ITEM });
        _world.Add(Bag, "BAG", BaseItem.MiscSmall);
        _world.Add(ItemA, "SPELL_ITEM", BaseItem.MiscSmall);
        _world.Add(ItemB, "SPELL_ITEM", BaseItem.MiscSmall);
        _world.Carry(Bag, ItemA, ItemB);
        _engine.SetReturn("GetModuleItemAcquired", Bag);

        _use.EnsureAcquiredItemActivation();

        _engine.CallsTo("AddItemProperty").Select(call => (uint)call.Arguments[2]!).Should().Equal(ItemA, ItemB);
    }

    [Test]
    public void EnsureInventoryItemActivations_RepairsAPlayersInventoryAndSkipsDMsAndCreatures()
    {
        RegisterItem("SPELL_ITEM", new ItemDetail { ActivationSpell = CastSpell.ACTIVATE_ITEM });
        _world.Add(ItemA, "SPELL_ITEM", BaseItem.MiscSmall);
        _world.Add(Bag, "BAG", BaseItem.MiscSmall);
        _world.Add(ItemB, "SPELL_ITEM", BaseItem.MiscSmall);
        _world.Carry(User, ItemA, Bag);
        _world.Carry(Bag, ItemB);
        _world.Add(Other);
        _world.Carry(Other, ItemC);

        _engine.SetReturn("GetEnteringObject", Other);
        _use.EnsureInventoryItemActivations();
        _dms.Add(User);
        _engine.SetReturn("GetEnteringObject", User);
        _players.Add(Other);
        _use.EnsureInventoryItemActivations();
        _engine.CountOf("AddItemProperty").Should().Be(0, "a creature that is not a player and a DM are skipped");

        _dms.Remove(User);
        _use.EnsureInventoryItemActivations();

        _engine.CallsTo("AddItemProperty").Select(call => (uint)call.Arguments[2]!).Should().Equal(ItemA, ItemB);
    }

    // ---- using a registered item

    [Test]
    public void UseItem_SkipsAnItemTheCacheDoesNotKnow()
    {
        ArrangeUse("UNKNOWN", null);

        _use.UseItem();

        _events.CountOf("SkipEvent").Should().Be(0);
        _engine.CountOf("SendMessageToPC").Should().Be(0);
    }

    [Test]
    public void UseItem_RefusesAUserWhoDoesNotMeetTheItemsRequirements()
    {
        ArrangeUse("USED_ITEM", new ItemDetail());
        _world.AddProperty(ItemA, ItemPropertyType.UseLimitationPerk, (int)PerkType.AlphaRhythm, 3);

        _use.UseItem();

        _events.CountOf("SkipEvent").Should().Be(1);
        Messages().Should().Equal("You do not meet the requirements to use this item.");
    }

    [Test]
    public void UseItem_RefusesABusyUser()
    {
        ArrangeUse("USED_ITEM", new ItemDetail());
        Activity.SetBusy(User, ActivityStatusType.UseItem);

        _use.UseItem();

        Messages().Should().Equal("You are busy.");
    }

    [Test]
    public void UseItem_RefusesWhileTheRecastGroupIsOnCooldown()
    {
        var group = Enum.GetValues<RecastGroup>().First(value => value != RecastGroup.Invalid);
        ArrangeUse("USED_ITEM", new ItemDetail { RecastGroup = group, RecastCooldown = 30f });
        _players.Remove(User);
        _engine.SetLocalString(User, $"ABILITY_RECAST_ID_{(int)group}", RecastTimestamp.Format(DateTime.UtcNow.AddMinutes(10)));

        _use.UseItem();

        Messages().Should().ContainSingle().Which.Should().StartWith("This item can be used in ");
    }

    [Test]
    public void UseItem_SendsTheValidationMessageAndStops()
    {
        ArrangeUse("USED_ITEM", new ItemDetail
        {
            ValidateAction = (_, _, _, _, _) => "Not now.",
            ApplyAction = (_, _, _, _, _) => Assert.Fail("a failed validation never applies the item")
        });

        _use.UseItem();

        Messages().Should().Equal("Not now.");
        _engine.CountOf("DelayCommand").Should().Be(0);
    }

    [Test]
    public void UseItem_SendsTheInitializationMessageAndAppliesTheItemAfterTheDelay()
    {
        var applied = new List<(uint User, uint Item, uint Target, int Index)>();
        ArrangeUse("USED_ITEM", new ItemDetail
        {
            InitializationMessageAction = (_, _, _, _, _) => "You begin.",
            DelayAction = (_, _, _, _, _) => 2f,
            UserFacesTarget = true,
            ActivationAnimation = Animation.LoopingPause,
            ApplyAction = (user, item, target, _, index) => applied.Add((user, item, target, index))
        });
        _eventData["ITEM_PROPERTY_INDEX"] = "4";
        _eventData["TARGET_OBJECT_ID"] = Target.ToString();
        _world.Add(Target);
        _positions[Target] = new Vector3(1, 2, 3);
        _engine.SetReturnHandler("GetArea", _ => Area1);
        _engine.SetReturn("GetDistanceBetween", 1f);

        _use.UseItem();

        Messages().Should().Equal("You begin.");
        _events.CountOf("SkipEvent").Should().Be(1);
        _engine.CallsTo("AssignCommand").Select(call => (uint)call.Arguments[0]!).Should().Equal(User, User);
        _playerPlugin.CallsTo("StartGuiTimingBar").Single().Arguments.Take(2).Should().Equal(User, 2f);
        _locals.Int(User, "IS_BUSY").Should().Be(1);
        _locals.Int(User, "BUSY_TYPE").Should().Be((int)ActivityStatusType.UseItem);
        var delays = _engine.CallsTo("DelayCommand").ToList();
        delays.Select(call => (float)call.Arguments[0]!).Should().Equal(0.1f, 2f + 0.1f);

        ((Action)delays[1].Arguments[1]!)();

        applied.Should().Equal((User, ItemA, Target, 4));
        _locals.Int(User, "IS_BUSY").Should().Be(0);
        _engine.CountOf("DestroyObject").Should().Be(0);
    }

    [Test]
    public void UseItem_WatchesTheUsersPositionAndInterruptsTheActionWhenTheyMove()
    {
        var applied = 0;
        ArrangeUse("USED_ITEM", new ItemDetail { ApplyAction = (_, _, _, _, _) => applied++ });

        _use.UseItem();
        var check = _engine.CallsTo("DelayCommand").First();
        _positions[User] = new Vector3(5, 0, 0);
        ((Action)check.Arguments[1]!)();

        Messages().Should().Equal("You move and interrupt your action.");
        _playerPlugin.CallsTo("StopGuiTimingBar").Should().ContainSingle();
        _locals.Int(User, "IS_BUSY").Should().Be(0);

        applied.Should().Be(0);
    }

    [Test]
    public void UseItem_KeepsWatchingWhileTheUserStandsStill()
    {
        ArrangeUse("USED_ITEM", new ItemDetail { ApplyAction = (_, _, _, _, _) => { } });

        _use.UseItem();
        var check = _engine.CallsTo("DelayCommand").First();
        _locals.ClearCalls();
        ((Action)check.Arguments[1]!)();

        _engine.CallsTo("DelayCommand").Should().ContainSingle().Which.Arguments[0].Should().Be(0.1f);
        _engine.CountOf("SendMessageToPC").Should().Be(0);
    }

    [Test]
    public void UseItem_AppliesNothingWhenTheUserMovedBeforeTheDelayEnded()
    {
        var applied = 0;
        ArrangeUse("USED_ITEM", new ItemDetail { ApplyAction = (_, _, _, _, _) => applied++ });

        _use.UseItem();
        var apply = _engine.CallsTo("DelayCommand").Last();
        _positions[User] = new Vector3(1, 1, 1);
        ((Action)apply.Arguments[1]!)();

        applied.Should().Be(0);
        _locals.Int(User, "IS_BUSY").Should().Be(0);
    }

    [Test]
    public void UseItem_ValidatesAgainWhenTheDelayEndsAndSendsWhatItFinds()
    {
        var validations = 0;
        var applied = 0;
        ArrangeUse("USED_ITEM", new ItemDetail
        {
            ValidateAction = (_, _, _, _, _) => ++validations == 1 ? string.Empty : "Too late.",
            ApplyAction = (_, _, _, _, _) => applied++
        });

        _use.UseItem();
        var apply = _engine.CallsTo("DelayCommand").Last();
        ((Action)apply.Arguments[1]!)();

        applied.Should().Be(0);
        Messages().Should().Equal("Too late.");
    }

    [Test]
    public void UseItem_StartsTheRecastWhenTheItemIsApplied()
    {
        var group = Enum.GetValues<RecastGroup>().First(value => value != RecastGroup.Invalid);
        ArrangeUse("USED_ITEM", new ItemDetail
        {
            RecastGroup = group,
            RecastCooldown = 30f,
            ApplyAction = (_, _, _, _, _) => { }
        });
        _players.Remove(User);

        _use.UseItem();
        ((Action)_engine.CallsTo("DelayCommand").Last().Arguments[1]!)();

        _engine.CallsTo("SetLocalString").Should().Contain(call => (string)call.Arguments[1]! == $"ABILITY_RECAST_ID_{(int)group}");
    }

    [Test]
    public void UseItem_UsesUpAChargeAndDestroysTheItemOnTheLastOne()
    {
        ArrangeUse("USED_ITEM", new ItemDetail
        {
            ApplyAction = (_, _, _, _, _) => { },
            ReducesItemChargeAction = (_, _, _, _, _) => true
        });
        _engine.SetReturnSequence("GetItemCharges", 3, 1);

        _use.UseItem();
        ((Action)_engine.CallsTo("DelayCommand").Last().Arguments[1]!)();
        _engine.CallsTo("SetItemCharges").Should().ContainSingle().Which.Arguments.Should().Equal(ItemA, 2);
        _engine.CountOf("DestroyObject").Should().Be(0);

        _locals.ClearCalls();
        _use.UseItem();
        ((Action)_engine.CallsTo("DelayCommand").Last().Arguments[1]!)();
        _engine.CallsTo("DestroyObject").Should().ContainSingle().Which.Arguments[0].Should().Be(ItemA);
    }

    [Test]
    public void UseItem_RefusesATargetThatIsTooFarAwayOrInAnotherArea()
    {
        ArrangeUse("USED_ITEM", new ItemDetail { ApplyAction = (_, _, _, _, _) => { } });
        _world.Add(Target);
        _eventData["TARGET_OBJECT_ID"] = Target.ToString();
        _engine.SetReturn("GetDistanceBetween", 2f);

        _use.UseItem();
        Messages().Should().Equal("Your target is too far away.");

        _locals.ClearCalls();
        _engine.SetReturnHandler("GetArea", _ => Area1);
        _engine.SetReturn("GetDistanceBetween", 9f);
        _use.UseItem();
        Messages().Should().Equal("Your target is too far away.");
    }

    [Test]
    public void UseItem_AcceptsATargetInRangeAndLetsAnItemOverrideTheDistance()
    {
        ArrangeUse("USED_ITEM", new ItemDetail
        {
            ApplyAction = (_, _, _, _, _) => { },
            CalculateDistanceAction = (_, _, _, _, _) => 20f
        });
        _world.Add(Target);
        _eventData["TARGET_OBJECT_ID"] = Target.ToString();
        _engine.SetReturnHandler("GetArea", _ => Area1);
        _engine.SetReturn("GetDistanceBetween", 15f);

        _use.UseItem();

        Messages().Should().BeEmpty();
        _engine.CallsTo("DelayCommand").Should().HaveCount(2);
    }

    [Test]
    public void UseItem_RefusesAGroundLocationThatIsTooFarAway()
    {
        ArrangeUse("USED_ITEM", new ItemDetail { ApplyAction = (_, _, _, _, _) => { } });
        _engine.SetReturn("GetDistanceBetweenLocations", 8f);

        _use.UseItem();
        Messages().Should().Equal("That location is too far away.");

        _locals.ClearCalls();
        _engine.SetReturn("GetDistanceBetweenLocations", 1f);
        _engine.SetReturn("GetAreaFromLocation", Area2);
        _use.UseItem();
        Messages().Should().Equal(new[] { "That location is too far away." }, "another area is too far however near the location is");
    }

    [Test]
    public void UseItem_DoesNotCheckTheDistanceToAnItemTheUserCarries()
    {
        ArrangeUse("USED_ITEM", new ItemDetail { ApplyAction = (_, _, _, _, _) => { } });
        _world.Add(Target);
        _world.SetPossessor(Target, User);
        _eventData["TARGET_OBJECT_ID"] = Target.ToString();
        _engine.SetReturn("GetDistanceBetween", 50f);

        _use.UseItem();

        Messages().Should().BeEmpty();
    }

    [Test]
    public void UseItem_DoesNothingBeyondTheMessageForAnItemWithoutAnApplyAction()
    {
        ArrangeUse("USED_ITEM", new ItemDetail { InitializationMessageAction = (_, _, _, _, _) => "Hello." });

        _use.UseItem();

        Messages().Should().Equal("Hello.");
        _engine.CountOf("DelayCommand").Should().Be(0);
        _locals.Int(User, "IS_BUSY").Should().Be(0);
    }

    [Test]
    public void UseItem_ReadsTheTargetPositionFromTheEventWhenThereIsNoTarget()
    {
        ArrangeUse("USED_ITEM", new ItemDetail { UserFacesTarget = true });
        _eventData["TARGET_POSITION_X"] = "1.5";
        _eventData["TARGET_POSITION_Y"] = "2.5";
        _eventData["TARGET_POSITION_Z"] = "3.5";

        _use.UseItem();
        ((Action)_engine.CallsTo("AssignCommand").Single().Arguments[1]!)();

        _engine.CallsTo("SetFacingPoint").Single().Arguments[0].Should().Be(new Vector3(1.5f, 2.5f, 3.5f));
    }

    // ---- the order of the calls of an item use

    /// <summary>
    /// The calls of <see cref="ItemUseService.UseItem"/> in the order it makes them: its event reads, each refusal, the position
    /// check and the delayed completion. The same scenario read at the base of the split, where the method stood on
    /// <see cref="ItemService"/>, gave the same transcript, which is pinned here.
    /// </summary>
    [Test]
    public void UseItem_MakesTheSameCallsInTheSameOrderAsBeforeTheSplit()
    {
        RunTranscriptScenario().Should().Equal(ExpectedTranscript);
    }

    private List<string> RunTranscriptScenario()
    {
        var transcript = new List<string>();
        void Record(string label, Action act)
        {
            var engineStart = _engine.Calls.Count;
            var eventsStart = _events.Calls.Count;
            var playerStart = _playerPlugin.Calls.Count;
            act();
            transcript.Add("# " + label);
            transcript.AddRange(_engine.Calls.Skip(engineStart).Select(Describe));
            transcript.AddRange(_events.Calls.Skip(eventsStart).Select(call => "events." + Describe(call)));
            transcript.AddRange(_playerPlugin.Calls.Skip(playerStart).Select(call => "player." + Describe(call)));
        }

        var group = Enum.GetValues<RecastGroup>().First(value => value != RecastGroup.Invalid);
        var validations = 0;
        var detail = new ItemDetail
        {
            ValidateAction = (_, _, _, _, _) => ++validations > 3 ? "Too late." : string.Empty,
            InitializationMessageAction = (_, _, _, _, _) => "You begin.",
            DelayAction = (_, _, _, _, _) => 2f,
            UserFacesTarget = true,
            ActivationAnimation = Animation.LoopingPause,
            ReducesItemChargeAction = (_, _, _, _, _) => true,
            ApplyAction = (_, _, _, _, _) => { }
        };
        ArrangeUse("USED_ITEM", detail);
        _eventData["TARGET_OBJECT_ID"] = Target.ToString();
        _world.Add(Target);
        _positions[Target] = new Vector3(1, 2, 3);
        _engine.SetReturnHandler("GetArea", _ => Area1);
        _engine.SetReturn("GetDistanceBetween", 1f);
        _engine.SetReturn("GetItemCharges", 3);

        Record("the item use", () => _use.UseItem());
        var delays = _engine.CallsTo("DelayCommand").ToList();
        Record("the position check while standing still", () => ((Action)delays[0].Arguments[1]!)());
        Record("the delayed completion", () => ((Action)delays[1].Arguments[1]!)());

        _players.Remove(User);
        ArrangeUse("RECAST_ITEM", new ItemDetail { RecastGroup = group, RecastCooldown = 30f, ApplyAction = (_, _, _, _, _) => { } });
        _engine.SetLocalString(User, $"ABILITY_RECAST_ID_{(int)group}", RecastTimestamp.Format(DateTime.UtcNow.AddMinutes(10)));
        Record("the use of an item on recast", () => _use.UseItem());
        _players.Add(User);
        ArrangeUse("USED_ITEM", null);

        Activity.SetBusy(User, ActivityStatusType.UseItem);
        Record("the use while busy", () => _use.UseItem());
        Activity.ClearBusy(User);

        _engine.SetReturn("GetDistanceBetween", 9f);
        Record("the target too far away", () => _use.UseItem());
        return transcript;
    }

    private static string Describe(RecordedCall call) =>
        call.Member == "SendMessageToPC" ? $"{call.Member} {call.Arguments[1]}" : call.Member;

    // ---- scenery

    private void RegisterItem(string tag, ItemDetail detail)
    {
        ScriptedItems.Details[tag] = detail;
        if (!_use.Definitions.Contains(typeof(ScriptedItems)))
            _use.Definitions.Add(typeof(ScriptedItems));
        _use.CacheItemDefinitions();
    }

    private void ArrangeUse(string tag, ItemDetail? detail)
    {
        if (detail != null)
            RegisterItem(tag, detail);
        _world.Add(ItemA, tag, BaseItem.MiscSmall);
        _eventData["ITEM_OBJECT_ID"] = ItemA.ToString();
        _eventData["TARGET_OBJECT_ID"] = ObjectInvalid.ToString();
        _eventData["ITEM_PROPERTY_INDEX"] = "0";
        _eventData["TARGET_POSITION_X"] = "0";
        _eventData["TARGET_POSITION_Y"] = "0";
        _eventData["TARGET_POSITION_Z"] = "0";
        _positions[User] = Vector3.Zero;
        _engine.SetReturn("GetDistanceBetweenLocations", 1f);
        _engine.SetReturn("GetAreaFromLocation", Area1);
    }

    private IReadOnlyList<string> Messages() =>
        _engine.CallsTo("SendMessageToPC").Select(call => (string)call.Arguments[1]!).ToList();

    private static readonly string[] ExpectedTranscript =
    {
        "# the item use",
        "OBJECT_SELF",
        "StringToObject",
        "GetTag",
        "StringToObject",
        "GetArea",
        "GetIsObjectValid",
        "GetPosition",
        "GetIsObjectValid",
        "GetLocation",
        "GetPosition",
        "GetItemInSlot",
        "GetFirstItemProperty",
        "GetIsItemPropertyValid",
        "GetLocalBool",
        "SendMessageToPC You begin.",
        "GetItemPossessor",
        "GetIsObjectValid",
        "GetDistanceBetween",
        "GetArea",
        "GetIsObjectValid",
        "AssignCommand",
        "AssignCommand",
        "GetIsPC",
        "SetLocalBool",
        "SetLocalInt",
        "SetLocalBool",
        "GetLocalBool",
        "GetPosition",
        "DelayCommand",
        "DelayCommand",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.SkipEvent",
        "player.StartGuiTimingBar",
        "# the position check while standing still",
        "GetLocalBool",
        "GetPosition",
        "DelayCommand",
        "# the delayed completion",
        "DeleteLocalBool",
        "DeleteLocalBool",
        "DeleteLocalInt",
        "GetPosition",
        "GetItemCharges",
        "SetItemCharges",
        "# the use of an item on recast",
        "OBJECT_SELF",
        "StringToObject",
        "GetTag",
        "StringToObject",
        "GetArea",
        "GetIsObjectValid",
        "Vector3",
        "GetIsObjectValid",
        "Location",
        "GetPosition",
        "GetItemInSlot",
        "GetFirstItemProperty",
        "GetIsItemPropertyValid",
        "GetLocalBool",
        "GetIsDM",
        "GetIsPC",
        "GetLocalString",
        "SendMessageToPC This item can be used in 9 minutes, 59 seconds.",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.SkipEvent",
        "# the use while busy",
        "OBJECT_SELF",
        "StringToObject",
        "GetTag",
        "StringToObject",
        "GetArea",
        "GetIsObjectValid",
        "Vector3",
        "GetIsObjectValid",
        "Location",
        "GetPosition",
        "GetItemInSlot",
        "GetFirstItemProperty",
        "GetIsItemPropertyValid",
        "GetLocalBool",
        "SendMessageToPC You are busy.",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.SkipEvent",
        "# the target too far away",
        "OBJECT_SELF",
        "StringToObject",
        "GetTag",
        "StringToObject",
        "GetArea",
        "GetIsObjectValid",
        "Vector3",
        "GetIsObjectValid",
        "Location",
        "GetPosition",
        "GetItemInSlot",
        "GetFirstItemProperty",
        "GetIsItemPropertyValid",
        "GetLocalBool",
        "SendMessageToPC You begin.",
        "GetItemPossessor",
        "GetIsObjectValid",
        "GetIsObjectValid",
        "GetLocation",
        "GetDistanceBetweenLocations",
        "GetAreaFromLocation",
        "AssignCommand",
        "AssignCommand",
        "GetIsPC",
        "SetLocalBool",
        "SetLocalInt",
        "SetLocalBool",
        "GetLocalBool",
        "GetPosition",
        "DelayCommand",
        "DelayCommand",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.GetEventData",
        "events.SkipEvent",
        "player.StartGuiTimingBar",
    };

    /// <summary>The item service over the requirement part the test answers.</summary>
    private sealed class TestItemService : ItemService
    {
        public TestItemService(IItemRequirementService itemRequirement)
            : base(FacadeForwarder.For<ICombatRecorderService>(), FacadeForwarder.For<ITwinPistolPairQuery>(), itemRequirement)
        {
        }
    }

    /// <summary>The item use part with the item definitions the running test chooses.</summary>
    private sealed class TestItemUseService : ItemUseService
    {
        public TestItemUseService(IItemService item)
            : base(FacadeForwarder.For<IActivityService>(), FacadeForwarder.For<ICombatRecorderService>(), FacadeForwarder.For<IRecastDelays>(), item)
        {
        }

        public List<Type> Definitions { get; } = new();

        protected override IEnumerable<Type> GetItemListDefinitionTypes() => Definitions;
    }

    /// <summary>The use part with the default definition search, which a test can run.</summary>
    private sealed class ProbingItemUseService : ItemUseService
    {
        public ProbingItemUseService()
            : base(FacadeForwarder.For<IActivityService>(), FacadeForwarder.For<ICombatRecorderService>(), FacadeForwarder.For<IRecastDelays>(), FacadeForwarder.For<IItemService>())
        {
        }

        public IEnumerable<Type> Search() => GetItemListDefinitionTypes();
    }

    /// <summary>An item list whose items the running test chooses.</summary>
    public sealed class ScriptedItems : IItemListDefinition
    {
        public static Dictionary<string, ItemDetail> Details { get; } = new();

        public Dictionary<string, ItemDetail> BuildItems() => new(Details);
    }
}
