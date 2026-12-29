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
    private readonly HashSet<uint> _craftWindowOpen = new();
    private int _simpleModel;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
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
        _craftWindowOpen.Clear();
        _simpleModel = 7;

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

        _scopes.Add(NWScriptRuntime.Override(_engine));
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
    public void CacheData_FillsOnlyTheMappingsAndReadsNoBaseItemTable()
    {
        _engine.SetReturn("Get2DARowCount", 2);

        _service.CacheData();

        _engine.CountOf("Get2DARowCount").Should().Be(0);
        _engine.CountOf("Get2DAString").Should().Be(0);
        _service.GetWeaponDamageAbilityType(BaseItem.Longsword).Should().Be(AbilityType.Might);
    }

    [Test]
    public void TheMappingsAreEmptyUntilTheCacheIsLoaded()
    {
        _service.GetWeaponDamageAbilityType(BaseItem.Longsword).Should().Be(AbilityType.Invalid);
        _service.GetWeaponAccuracyAbilityType(BaseItem.Longsword).Should().Be(AbilityType.Invalid);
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
            : base(FacadeForwarder.For<ICombatRecorderService>(), FacadeForwarder.For<ITwinPistolPairQuery>(), itemRequirement)
        {
        }

        public Func<uint, uint, bool> Fits { get; set; } = (_, _) => true;

        public override bool FitsInInventory(uint creature, uint item) => Fits(creature, item);
    }
}
