using System.Numerics;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Abilities;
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
/// Unit tests of the item instance: the engine is a recording fake with real local variables and a scripted world of
/// items (<see cref="ItemWorld"/>). The use limits are the requirement part's (<see cref="TestItemRequirementService"/>, whose perk
/// and skill reads the test answers), and the native item repository sits behind the instance's overridable one-line wrappers,
/// so the test instance answers it. The facade resolves the same instances, because the twin pistol rules call the
/// requirement part back.
/// </summary>
[TestFixture]
public class ItemServiceTests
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
    private FakeCreaturePlugin _creaturePlugin = null!;
    private FakeObjectPlugin _objectPlugin = null!;
    private LocalVariables _locals = null!;
    private ItemWorld _world = null!;
    private TestItemRequirementService _requirement = null!;
    private TestItemService _service = null!;
    private FacadeContainer _container = null!;
    private readonly List<IDisposable> _scopes = new();

    private readonly HashSet<uint> _players = new();
    private readonly HashSet<uint> _dms = new();
    private readonly HashSet<uint> _possessed = new();
    private readonly Dictionary<uint, RacialType> _races = new();
    private readonly Dictionary<uint, Vector3> _positions = new();
    private readonly Dictionary<string, string> _eventData = new();
    private readonly HashSet<uint> _craftWindowOpen = new();
    private int _simpleModel;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _events = new FakeEventsPlugin();
        _playerPlugin = new FakePlayerPlugin();
        _creaturePlugin = new FakeCreaturePlugin();
        _objectPlugin = new FakeObjectPlugin();
        _locals = new LocalVariables(_engine);
        _world = new ItemWorld(_engine);
        _players.Clear();
        _dms.Clear();
        _possessed.Clear();
        _races.Clear();
        _positions.Clear();
        _eventData.Clear();
        _craftWindowOpen.Clear();
        _simpleModel = 7;
        ScriptedItems.Details.Clear();

        _engine.SetReturnHandler("GetIsPC", args => _players.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetIsDM", args => _dms.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetIsDMPossessed", args => _possessed.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetObjectUUID", _ => PlayerId);
        _engine.SetReturnHandler("GetRacialType", args => _races.GetValueOrDefault((uint)args[0]!, RacialType.Human));
        _engine.SetReturnHandler("GetPosition", args => _positions.GetValueOrDefault((uint)args[0]!));
        _engine.SetReturnHandler("Vector3", args => new Vector3((float)args[0]!, (float)args[1]!, (float)args[2]!));
        _engine.SetReturnHandler("StringToObject", args => uint.TryParse((string)args[0]!, out var id) ? id : ObjectInvalid);
        _engine.SetReturnHandler("NuiFindWindow", args => _craftWindowOpen.Contains((uint)args[0]!) ? 1 : 0);
        _engine.SetReturnHandler("GetArea", args => (uint)args[0]! == Target ? Area2 : Area1);
        _engine.SetReturnHandler("GetItemAppearance", args => (ItemAppearanceType)args[1]! switch
        {
            ItemAppearanceType.SimpleModel => _simpleModel,
            ItemAppearanceType.WeaponModel => 2,
            _ => 1
        });
        _engine.SetReturn("OBJECT_SELF", User);
        _events.SetReturnHandler("GetEventData", args => _eventData.GetValueOrDefault((string)args[0]!, "0"));

        _scopes.Add(NWScriptRuntime.Override(_engine));
        _scopes.Add(EventsPluginRuntime.Override(_events));
        _scopes.Add(PlayerPluginRuntime.Override(_playerPlugin));
        _scopes.Add(CreaturePluginRuntime.Override(_creaturePlugin));
        _scopes.Add(ObjectPluginRuntime.Override(_objectPlugin));

        _world.Add(User);
        _players.Add(User);
        _requirement = new TestItemRequirementService();
        _service = new TestItemService(_requirement);
        _container = new FacadeContainer(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IItemService>(_service));
            services.Replace(ServiceDescriptor.Singleton<IItemRequirementService>(_requirement));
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

    // ---- base item type groups

    [Test]
    public void TheBaseItemTypeGroupsAreTheInstancesOwnLists()
    {
        _service.ForceSensitiveWeaponBaseItemTypes.Should().BeEquivalentTo(
            _service.LightsaberBaseItemTypes.Concat(_service.SaberstaffBaseItemTypes));
        _service.PowerGloveBaseItemTypes.Should().Equal(BaseItem.PowerGlove);
        _service.WeaponBaseItemTypes.Should().Contain(new[] { BaseItem.Lightsaber, BaseItem.Rifle, BaseItem.Pistol });
        _service.ArmorBaseItemTypes.Should().Contain(new[] { BaseItem.Armor, BaseItem.Helmet, BaseItem.SmallShield });
        _service.ShieldBaseItemTypes.Should().Equal(BaseItem.LargeShield, BaseItem.SmallShield, BaseItem.TowerShield);
        _service.DroidBaseItemTypes.Should().Contain(BaseItem.Armor).And.NotContain(BaseItem.SmallShield);
        _service.TwoHandedMeleeItemTypes.Should().Contain(BaseItem.GreatSword);
        _service.OneHandedMeleeItemTypes.Should().Contain(BaseItem.Longsword);

        var other = new TestItemService(_requirement);
        other.WeaponBaseItemTypes.Should().NotBeSameAs(_service.WeaponBaseItemTypes, "each instance owns its lists");
        _service.WeaponBaseItemTypes.Should().BeSameAs(_service.WeaponBaseItemTypes, "an instance hands out the same list every time");
    }

    [TestCase(BaseItem.Longsword, true)]
    [TestCase(BaseItem.Rifle, true)]
    [TestCase(BaseItem.CreatureSlashWeapon, true)]
    [TestCase(BaseItem.Armor, false)]
    [TestCase(BaseItem.SmallShield, false)]
    public void IsAttackWeaponType_CoversEveryWeaponProfileCombatReads(BaseItem baseItem, bool expected)
    {
        _service.IsAttackWeaponType(baseItem).Should().Be(expected);
    }

    [TestCase(BaseItem.DoubleAxe, true)]
    [TestCase(BaseItem.TwoBladedSword, true)]
    [TestCase(BaseItem.Saberstaff, true)]
    [TestCase(BaseItem.TwinElectroBlade, true)]
    [TestCase(BaseItem.Longsword, false)]
    public void IsDoubleWeaponType_IsTrueForTheTwinBladeAndSaberstaffGroups(BaseItem baseItem, bool expected)
    {
        _service.IsDoubleWeaponType(baseItem).Should().Be(expected);
    }

    [Test]
    public void IsBaseItemType_NeedsAValidItemOfOneOfTheTypes()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);

        _service.IsBaseItemType(ItemA, _service.WeaponBaseItemTypes).Should().BeTrue();
        _service.IsBaseItemType(ItemA, _service.ArmorBaseItemTypes).Should().BeFalse();
        _service.IsBaseItemType(ItemB, _service.WeaponBaseItemTypes).Should().BeFalse("the item is not valid");
        _service.IsBaseItemType((global::NWN.Native.API.CNWSItem?)null!, _service.WeaponBaseItemTypes).Should().BeFalse();
    }

    // ---- the item cache and the weapon ability mappings

    [Test]
    public void CacheData_MapsTheMeleeAndRangedBaseItemsToTheirDamageAndAccuracyAbilities()
    {
        _service.CacheData();

        _service.GetWeaponDamageAbilityType(BaseItem.Longsword).Should().Be(AbilityType.Might);
        _service.GetWeaponAccuracyAbilityType(BaseItem.Longsword).Should().Be(AbilityType.Perception);
        _service.GetWeaponDamageAbilityType(BaseItem.PowerGlove).Should().Be(AbilityType.Might);
        _service.GetWeaponDamageAbilityType(BaseItem.Rifle).Should().Be(AbilityType.Perception);
        _service.GetWeaponAccuracyAbilityType(BaseItem.Rifle).Should().Be(AbilityType.Agility);
        _service.GetWeaponDamageAbilityType(BaseItem.Armor).Should().Be(AbilityType.Invalid);
        _service.GetWeaponAccuracyAbilityType(BaseItem.Armor).Should().Be(AbilityType.Invalid);
    }

    [Test]
    public void TheMappingsAreEmptyUntilTheCacheIsLoaded()
    {
        _service.GetWeaponDamageAbilityType(BaseItem.Longsword).Should().Be(AbilityType.Invalid);
        _service.GetWeaponAccuracyAbilityType(BaseItem.Longsword).Should().Be(AbilityType.Invalid);
    }

    [Test]
    public void CacheData_ReadsTheBaseItemsTableAndRegistersTheDefinitions()
    {
        _engine.SetReturn("Get2DARowCount", 2);
        _world.TwoDA("baseitems", "CritThreat", 0, "2");
        _world.TwoDA("baseitems", "CritHitMult", 0, "3");
        _world.TwoDA("baseitems", "WeaponSize", 0, "4");
        ScriptedItems.Details["USED_ITEM"] = new ItemDetail();
        _service.Definitions.Add(typeof(ScriptedItems));
        ArrangeUse("USED_ITEM", null);

        _service.CacheData();
        _service.UseItem();

        _engine.CountOf("Get2DAString").Should().Be(6, "three columns for each of the two rows");
        _events.CountOf("SkipEvent").Should().Be(1, "the cached definition took the use over from the engine");
    }

    [Test]
    public void TheDefaultDefinitionSearchFindsTheServersItemLists()
    {
        var types = new ProbingItemService().Search().ToList();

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

        _service.EnsureAcquiredItemActivation();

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

        _service.EnsureAcquiredItemActivation();

        _engine.CountOf("AddItemProperty").Should().Be(0);
    }

    [Test]
    public void EnsureAcquiredItemActivation_RepairsTheSpellWhenOnlyAnotherCastSpellIsOnTheItem()
    {
        RegisterItem("SPELL_ITEM", new ItemDetail { ActivationSpell = CastSpell.ACTIVATE_ITEM });
        _world.Add(ItemA, "SPELL_ITEM", BaseItem.MiscSmall);
        _world.AddProperty(ItemA, ItemPropertyType.CastSpell, (int)CastSpell.AID_3);
        _engine.SetReturn("GetModuleItemAcquired", ItemA);

        _service.EnsureAcquiredItemActivation();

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
            _service.EnsureAcquiredItemActivation();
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

        _service.EnsureAcquiredItemActivation();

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
        _service.EnsureInventoryItemActivations();
        _dms.Add(User);
        _engine.SetReturn("GetEnteringObject", User);
        _players.Add(Other);
        _service.EnsureInventoryItemActivations();
        _engine.CountOf("AddItemProperty").Should().Be(0, "a creature that is not a player and a DM are skipped");

        _dms.Remove(User);
        _service.EnsureInventoryItemActivations();

        _engine.CallsTo("AddItemProperty").Select(call => (uint)call.Arguments[2]!).Should().Equal(ItemA, ItemB);
    }

    // ---- using a registered item

    [Test]
    public void UseItem_SkipsAnItemTheCacheDoesNotKnow()
    {
        ArrangeUse("UNKNOWN", null);

        _service.UseItem();

        _events.CountOf("SkipEvent").Should().Be(0);
        _engine.CountOf("SendMessageToPC").Should().Be(0);
    }

    [Test]
    public void UseItem_RefusesAUserWhoDoesNotMeetTheItemsRequirements()
    {
        ArrangeUse("USED_ITEM", new ItemDetail());
        _world.AddProperty(ItemA, ItemPropertyType.UseLimitationPerk, (int)PerkType.AlphaRhythm, 3);

        _service.UseItem();

        _events.CountOf("SkipEvent").Should().Be(1);
        Messages().Should().Equal("You do not meet the requirements to use this item.");
    }

    [Test]
    public void UseItem_RefusesABusyUser()
    {
        ArrangeUse("USED_ITEM", new ItemDetail());
        Activity.SetBusy(User, ActivityStatusType.UseItem);

        _service.UseItem();

        Messages().Should().Equal("You are busy.");
    }

    [Test]
    public void UseItem_RefusesWhileTheRecastGroupIsOnCooldown()
    {
        var group = Enum.GetValues<RecastGroup>().First(value => value != RecastGroup.Invalid);
        ArrangeUse("USED_ITEM", new ItemDetail { RecastGroup = group, RecastCooldown = 30f });
        _players.Remove(User);
        _engine.SetLocalString(User, $"ABILITY_RECAST_ID_{(int)group}", RecastTimestamp.Format(DateTime.UtcNow.AddMinutes(10)));

        _service.UseItem();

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

        _service.UseItem();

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

        _service.UseItem();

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

        _service.UseItem();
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

        _service.UseItem();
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

        _service.UseItem();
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

        _service.UseItem();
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

        _service.UseItem();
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

        _service.UseItem();
        ((Action)_engine.CallsTo("DelayCommand").Last().Arguments[1]!)();
        _engine.CallsTo("SetItemCharges").Should().ContainSingle().Which.Arguments.Should().Equal(ItemA, 2);
        _engine.CountOf("DestroyObject").Should().Be(0);

        _locals.ClearCalls();
        _service.UseItem();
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

        _service.UseItem();
        Messages().Should().Equal("Your target is too far away.");

        _locals.ClearCalls();
        _engine.SetReturnHandler("GetArea", _ => Area1);
        _engine.SetReturn("GetDistanceBetween", 9f);
        _service.UseItem();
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

        _service.UseItem();

        Messages().Should().BeEmpty();
        _engine.CallsTo("DelayCommand").Should().HaveCount(2);
    }

    [Test]
    public void UseItem_RefusesAGroundLocationThatIsTooFarAway()
    {
        ArrangeUse("USED_ITEM", new ItemDetail { ApplyAction = (_, _, _, _, _) => { } });
        _engine.SetReturn("GetDistanceBetweenLocations", 8f);

        _service.UseItem();
        Messages().Should().Equal("That location is too far away.");

        _locals.ClearCalls();
        _engine.SetReturn("GetDistanceBetweenLocations", 1f);
        _engine.SetReturn("GetAreaFromLocation", Area2);
        _service.UseItem();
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

        _service.UseItem();

        Messages().Should().BeEmpty();
    }

    [Test]
    public void UseItem_DoesNothingBeyondTheMessageForAnItemWithoutAnApplyAction()
    {
        ArrangeUse("USED_ITEM", new ItemDetail { InitializationMessageAction = (_, _, _, _, _) => "Hello." });

        _service.UseItem();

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

        _service.UseItem();
        ((Action)_engine.CallsTo("AssignCommand").Single().Arguments[1]!)();

        _engine.CallsTo("SetFacingPoint").Single().Arguments[0].Should().Be(new Vector3(1.5f, 2.5f, 3.5f));
    }

    // ---- returning and counting items

    [Test]
    public void ReturnItem_GivesAContainerBackThroughItsPossessor()
    {
        _world.Add(Bag, baseItem: BaseItem.MiscSmall);
        _world.MakeContainer(Bag);
        _world.SetPossessor(Bag, Other);

        _service.ReturnItem(User, Bag);

        var assigned = _engine.CallsTo("AssignCommand").Should().ContainSingle().Subject;
        assigned.Arguments[0].Should().Be(Other);
        _locals.ClearCalls();
        ((Action)assigned.Arguments[1]!)();
        _engine.CallsTo("ActionGiveItem").Should().ContainSingle().Which.Arguments.Should().Equal(Bag, User);
    }

    [Test]
    public void ReturnItem_CopiesAnOrdinaryItemToTheTargetAndDestroysTheOriginal()
    {
        _world.Add(ItemA, baseItem: BaseItem.MiscSmall);

        _service.ReturnItem(User, ItemA);

        _engine.CallsTo("CopyItem").Should().ContainSingle().Which.Arguments.Should().Equal(ItemA, User, true);
        _engine.CallsTo("DestroyObject").Should().ContainSingle().Which.Arguments[0].Should().Be(ItemA);
        _engine.CountOf("AssignCommand").Should().Be(0);
    }

    [Test]
    public void GetInventoryItemCount_IsMinusOneWithoutAnInventoryAndOtherwiseTheNumberOfItems()
    {
        _world.Add(Bag);
        _service.GetInventoryItemCount(Bag).Should().Be(-1);

        _world.MakeContainer(Bag);
        _service.GetInventoryItemCount(Bag).Should().Be(0);

        _world.Add(ItemA);
        _world.Add(ItemB);
        _world.Carry(Bag, ItemA, ItemB);
        _service.GetInventoryItemCount(Bag).Should().Be(2);
    }

    [Test]
    public void TryAcquireItem_MovesAnItemThatFitsIntoTheInventory()
    {
        _world.Add(ItemA);
        _objectPlugin.SetReturn("AcquireItem", true);

        _service.TryAcquireItem(User, ItemA).Should().BeTrue();

        _objectPlugin.CallsTo("AcquireItem").Should().ContainSingle().Which.Arguments.Should().Equal(User, ItemA);
        _engine.CountOf("DestroyObject").Should().Be(0);
    }

    [Test]
    public void TryAcquireItem_DestroysAnItemThatHasNoRoom()
    {
        _world.Add(ItemA);
        _service.Fits = (_, _) => false;
        _objectPlugin.SetReturn("AcquireItem", true);

        _service.TryAcquireItem(User, ItemA).Should().BeFalse();

        _objectPlugin.CountOf("AcquireItem").Should().Be(0, "the engine removes carried items when an item has no room, so it is never asked");
        _engine.CallsTo("DestroyObject").Should().ContainSingle().Which.Arguments[0].Should().Be(ItemA);
    }

    [Test]
    public void TryAcquireItem_DestroysAnItemTheEngineRefuses()
    {
        _world.Add(ItemA);
        _objectPlugin.SetReturn("AcquireItem", false);

        _service.TryAcquireItem(User, ItemA).Should().BeFalse();

        _engine.CallsTo("DestroyObject").Should().ContainSingle().Which.Arguments[0].Should().Be(ItemA);
    }

    [Test]
    public void TryAcquireItem_LeavesAnInvalidItemAlone()
    {
        _service.TryAcquireItem(User, ItemA).Should().BeFalse();

        _engine.CountOf("DestroyObject").Should().Be(0);
        _objectPlugin.CountOf("AcquireItem").Should().Be(0);
    }

    // ---- item property text

    [Test]
    public void BuildItemPropertyString_JoinsTheNameSubTypeParameterAndCostOfEachProperty()
    {
        ArrangePropertyText();

        var text = _service.BuildItemPropertyString(ItemA);

        text.Should().Be("Damage Bonus Slashing Plus 1d4 +3\nAttack Bonus\n");
    }

    [Test]
    public void BuildItemPropertyList_HasOneEntryPerPropertyAndAnEmptyOneForAPropertyWithoutAName()
    {
        ArrangePropertyText();
        _world.AddProperty(ItemA, ItemPropertyType.ACBonus);

        var list = _service.BuildItemPropertyList(ItemA);

        list.Should().Equal("Damage Bonus Slashing Plus 1d4 +3", "Attack Bonus", string.Empty);
    }

    [Test]
    public void BuildItemPropertyList_AlsoDescribesAListOfProperties()
    {
        ArrangePropertyText();
        var properties = new List<ItemProperty> { _world.Property(ItemA, 1), _world.Property(ItemA, 0) };

        var list = _service.BuildItemPropertyList(properties);

        list.Should().Equal("Attack Bonus", "Damage Bonus Slashing Plus 1d4 +3");
    }

    // ---- storing, damage rating, stacks, slots

    [Test]
    public void CanBePersistentlyStored_NamesTheFirstReasonAnItemCannotBeStored()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword, resref: "sword");

        _service.CanBePersistentlyStored(User, ItemA).Should().Be("Item must be in your inventory.");

        _world.Carry(User, ItemA);
        _service.CanBePersistentlyStored(User, ItemA).Should().BeEmpty();

        _world.Equip(User, InventorySlot.RightHand, ItemA);
        _service.CanBePersistentlyStored(User, ItemA).Should().Be("Unequip the item first.");
    }

    [Test]
    public void CanBePersistentlyStored_RefusesContainersCreditsCursedItemsAndTheDroidControlItem()
    {
        _world.Add(Bag, baseItem: BaseItem.MiscSmall);
        _world.MakeContainer(Bag);
        _world.Carry(User, Bag);
        _service.CanBePersistentlyStored(User, Bag).Should().Be("Containers cannot be stored.");

        _world.Add(ItemA, baseItem: BaseItem.Gold);
        _world.Carry(User, ItemA);
        _service.CanBePersistentlyStored(User, ItemA).Should().Be("Credits cannot be placed inside.");

        _world.Add(ItemB, baseItem: BaseItem.MiscSmall);
        _world.Carry(User, ItemB);
        _engine.SetReturnHandler("GetItemCursedFlag", args => (uint)args[0]! == ItemB);
        _service.CanBePersistentlyStored(User, ItemB).Should().Be("That item cannot be stored.");

        _world.Add(ItemC, baseItem: BaseItem.MiscSmall, resref: DroidService.DroidControlItemResref);
        _world.Carry(User, ItemC);
        _service.CanBePersistentlyStored(User, ItemC).Should().Be("That item cannot be stored.");
    }

    [Test]
    public void GetDMG_AddsUpTheDamageRatingAndIsNeverBelowOne()
    {
        _world.Add(ItemA);
        _service.GetDMG(ItemA).Should().Be(1);

        _world.AddProperty(ItemA, ItemPropertyType.ACBonus, costTableValue: 9);
        _world.AddProperty(ItemA, ItemPropertyType.DMG, costTableValue: 3);
        _world.AddProperty(ItemA, ItemPropertyType.DMG, costTableValue: 4);
        _service.GetDMG(ItemA).Should().Be(7);

        _world.Add(ItemB);
        _world.AddProperty(ItemB, ItemPropertyType.DMG, costTableValue: 0);
        _service.GetDMG(ItemB).Should().Be(1);
    }

    [Test]
    public void ReduceItemStack_ShrinksTheStackAndDestroysTheItemAtZero()
    {
        _engine.SetReturn("GetItemStackSize", 5);

        _service.ReduceItemStack(ItemA, 2).Should().BeTrue();
        _engine.CallsTo("SetItemStackSize").Should().ContainSingle().Which.Arguments.Should().Equal(ItemA, 3);

        _locals.ClearCalls();
        _service.ReduceItemStack(ItemA, 5).Should().BeTrue();
        _engine.CallsTo("DestroyObject").Should().ContainSingle().Which.Arguments[0].Should().Be(ItemA);
        _engine.CountOf("SetItemStackSize").Should().Be(0);
    }

    [Test]
    public void ReduceItemStack_RefusesWhatTheStackCannotGive()
    {
        _engine.SetReturn("GetItemStackSize", 2);

        _service.ReduceItemStack(ItemA, 3).Should().BeFalse("the stack is smaller than the amount");
        _service.ReduceItemStack(ItemA, 0).Should().BeFalse("at least one must be taken");

        _engine.CountOf("DestroyObject").Should().Be(0);
        _engine.CountOf("SetItemStackSize").Should().Be(0);
    }

    [Test]
    public void TheItemTagFlagsAreReadFromTheItem()
    {
        _world.Add(ItemA, "LEGACY_ITEM");
        _world.Add(ItemB, "OTHER");
        _engine.SetLocalInt(ItemA, ItemService.PlayerProducedItemVariable, 1);

        _service.IsPlayerProducedItem(ItemA).Should().BeTrue();
        _service.IsPlayerProducedItem(ItemB).Should().BeFalse();
    }

    [TestCase(InventorySlot.Head)]
    [TestCase(InventorySlot.RightHand)]
    [TestCase(InventorySlot.Neck)]
    [TestCase(InventorySlot.CreatureArmor)]
    public void GetItemSlot_FindsTheSlotAnItemIsEquippedIn(InventorySlot slot)
    {
        _world.Add(ItemA);
        _world.Equip(User, slot, ItemA);

        _service.GetItemSlot(User, ItemA).Should().Be(slot);
    }

    [Test]
    public void GetItemSlot_IsInvalidForAnItemThatIsNotEquipped()
    {
        _world.Add(ItemA);

        _service.GetItemSlot(User, ItemA).Should().Be(InventorySlot.Invalid);
    }

    // ---- the facade resolves this instance

    [Test]
    public void TheFacadeForwardsToTheContainersInstance()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);

        Item.IsBaseItemType(ItemA, Item.WeaponBaseItemTypes).Should().BeTrue();
        Item.IsAttackWeaponType(BaseItem.Longsword).Should().BeTrue();
        Item.WeaponBaseItemTypes.Should().BeSameAs(_service.WeaponBaseItemTypes);
    }

    // ---- scenery

    private void RegisterItem(string tag, ItemDetail detail)
    {
        ScriptedItems.Details[tag] = detail;
        if (!_service.Definitions.Contains(typeof(ScriptedItems)))
            _service.Definitions.Add(typeof(ScriptedItems));
        _service.CacheData();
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

    private void ArrangePropertyText()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);
        _world.AddProperty(ItemA, ItemPropertyType.DMG, subType: 2, costTable: 4, costTableValue: 3, param1: 1, param1Value: 5);
        _world.AddProperty(ItemA, ItemPropertyType.Delay);
        _world.TwoDA("itempropdef", "GameStrRef", (int)ItemPropertyType.DMG, "100");
        _world.TwoDA("itempropdef", "SubTypeResRef", (int)ItemPropertyType.DMG, "iprp_damagetype");
        _world.TwoDA("iprp_damagetype", "Name", 2, "200");
        _world.TwoDA("iprp_paramtable", "TableResRef", 1, "iprp_bonuscost");
        _world.TwoDA("iprp_bonuscost", "Name", 5, "300");
        _world.TwoDA("iprp_costtable", "Name", 4, "iprp_meleecost");
        _world.TwoDA("iprp_meleecost", "Name", 3, "400");
        _world.TwoDA("itempropdef", "GameStrRef", (int)ItemPropertyType.Delay, "101");
        _world.StrRef(100, "Damage Bonus");
        _world.StrRef(101, "Attack Bonus");
        _world.StrRef(200, "Slashing");
        _world.StrRef(300, "Plus 1d4");
        _world.StrRef(400, "+3");
    }

    /// <summary>The item instance with every call that needs the native engine answered by the test.</summary>
    private sealed class TestItemService : ItemService
    {
        public TestItemService(IItemRequirementService itemRequirement)
            : base(FacadeForwarder.For<IActivityService>(), FacadeForwarder.For<ICombatRecorderService>(), FacadeForwarder.For<IRecastDelays>(), FacadeForwarder.For<ITwinPistolPairQuery>(), itemRequirement)
        {
        }

        public List<Type> Definitions { get; } = new();

        public Func<uint, uint, bool> Fits { get; set; } = (_, _) => true;

        protected override IEnumerable<Type> GetItemListDefinitionTypes() => Definitions;

        public override bool FitsInInventory(uint creature, uint item) => Fits(creature, item);
    }

    /// <summary>The instance with the default definition search, which a test can run.</summary>
    private sealed class ProbingItemService : ItemService
    {
        public ProbingItemService()
            : base(FacadeForwarder.For<IActivityService>(), FacadeForwarder.For<ICombatRecorderService>(), FacadeForwarder.For<IRecastDelays>(), FacadeForwarder.For<ITwinPistolPairQuery>(), FacadeForwarder.For<IItemRequirementService>())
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
