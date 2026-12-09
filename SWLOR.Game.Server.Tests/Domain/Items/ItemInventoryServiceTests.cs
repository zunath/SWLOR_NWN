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
/// Unit tests of the item inventory part: the engine is a recording fake with real local variables and a scripted world of items
/// (<see cref="ItemWorld"/>), and the native item repository sits behind the part's overridable one-line wrapper, so the test part
/// answers it. The use limits are the requirement part's, which the test answers.
/// </summary>
[TestFixture]
public class ItemInventoryServiceTests
{
    private const uint User = 1001;
    private const uint Other = 1002;
    private const uint ItemA = 2001;
    private const uint ItemB = 2002;
    private const uint Bag = 2003;
    private const uint ItemC = 2004;
    private const uint ObjectInvalid = ItemWorld.ObjectInvalid;

    private FakeNWScript _engine = null!;
    private FakeObjectPlugin _objectPlugin = null!;
    private LocalVariables _locals = null!;
    private ItemWorld _world = null!;
    private TestItemInventoryService _service = null!;
    private FacadeContainer _container = null!;
    private readonly List<IDisposable> _scopes = new();

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _objectPlugin = new FakeObjectPlugin();
        _locals = new LocalVariables(_engine);
        _world = new ItemWorld(_engine);

        _engine.SetReturnHandler("GetIsPC", args => (uint)args[0]! == User);
        _engine.SetReturnHandler("GetObjectUUID", _ => PlayerEngine.PlayerId);
        _engine.SetReturn("OBJECT_SELF", User);

        _scopes.Add(NWScriptRuntime.Override(_engine));
        _scopes.Add(ObjectPluginRuntime.Override(_objectPlugin));

        _world.Add(User);
        _service = new TestItemInventoryService(new RecordingRequirement(), new PairQuery());
        _container = new FacadeContainer(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IItemInventoryService>(_service));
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

    // ---- the use check


    [Test]
    public void CanCreatureUseItem_ReadsAPairedMainHandPistolsRequirementAsTwinPistolsThroughThePort()
    {
        _world.Add(ItemA, baseItem: BaseItem.Pistol);
        _world.Equip(User, InventorySlot.RightHand, ItemA);
        _service.Pair.Active.Add(User);

        _service.CanCreatureUseItem(User, ItemA).Should().BeTrue();

        _service.Requirement.Asked.Should().ContainSingle().Which.Should().Be((User, ItemA, SkillType.TwinPistol));
    }

    [Test]
    public void CanCreatureUseItem_KeepsTheItemsOwnRequirementOutsideAnActivePairAndForOtherItems()
    {
        _world.Add(ItemA, baseItem: BaseItem.Pistol);
        _world.Add(ItemB, baseItem: BaseItem.Pistol);
        _world.Equip(User, InventorySlot.RightHand, ItemA);

        _service.CanCreatureUseItem(User, ItemA).Should().BeTrue();
        _service.Pair.Active.Add(User);
        _service.CanCreatureUseItem(User, ItemB).Should().BeTrue();

        _service.Requirement.Asked.Should().Equal((User, ItemA, SkillType.Invalid), (User, ItemB, SkillType.Invalid));
    }

    [Test]
    public void CanCreatureUseItem_IsFalseWhileTheRequirementPartNamesAnError()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);
        _service.Requirement.Error = "This item requires Might 99 to use.";

        _service.CanCreatureUseItem(User, ItemA).Should().BeFalse();

        _service.Requirement.Error = "  ";
        _service.CanCreatureUseItem(User, ItemA).Should().BeTrue("a blank answer is no error");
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

    // ---- storing, stacks, slots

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

    /// <summary>The inventory part with every call that needs the native engine answered by the test.</summary>
    private sealed class TestItemInventoryService : ItemInventoryService
    {
        public TestItemInventoryService(RecordingRequirement requirement, PairQuery pair)
            : base(FacadeForwarder.For<ICombatRecorderService>(), pair, requirement)
        {
            Requirement = requirement;
            Pair = pair;
        }

        public RecordingRequirement Requirement { get; }

        public PairQuery Pair { get; }

        public Func<uint, uint, bool> Fits { get; set; } = (_, _) => true;

        public override bool FitsInInventory(uint creature, uint item) => Fits(creature, item);
    }

    /// <summary>The requirement part: records each check with the skill override it was given and answers a set error.</summary>
    private sealed class RecordingRequirement : IItemRequirementService
    {
        public List<(uint Creature, uint Item, SkillType Skill)> Asked { get; } = new();

        public string Error { get; set; } = string.Empty;

        public string GetCreatureItemUseError(uint creature, uint item, SkillType weaponSkillRequirementOverride = SkillType.Invalid)
        {
            Asked.Add((creature, item, weaponSkillRequirementOverride));
            return Error;
        }

        public SkillType ResolveRequirementSkill(BaseItem itemType, SkillType requirement, bool paired) => requirement;
    }

    /// <summary>The Twin Pistol pair port: the creatures a test marks have an active pair.</summary>
    private sealed class PairQuery : ITwinPistolPairQuery
    {
        public HashSet<uint> Active { get; } = new();

        public bool IsActivePair(uint creature) => Active.Contains(creature);
    }
}