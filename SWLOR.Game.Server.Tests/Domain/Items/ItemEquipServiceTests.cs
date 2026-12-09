using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Items;

/// <summary>
/// Unit tests of the item equip part: the engine is a recording fake with real local variables and a scripted world of items
/// (<see cref="ItemWorld"/>), the database an in-memory one. The use limits are the requirement part's
/// (<see cref="TestItemRequirementService"/>, whose perk and skill reads the test answers); the pair rules, the crafting windows
/// and the item type groups are the container's instances, and the container holds the same requirement part, so the twin
/// pistol rules read the ranks the test sets.
/// </summary>
[TestFixture]
public class ItemEquipServiceTests
{
    private const uint User = 1001;
    private const uint Other = 1002;
    private const uint ItemA = 2001;
    private const uint ItemB = 2002;
    private const uint ItemC = 2004;
    private const string PlayerId = PlayerEngine.PlayerId;

    private FakeNWScript _engine = null!;
    private FakePlayerPlugin _playerPlugin = null!;
    private FakeCreaturePlugin _creaturePlugin = null!;
    private FakeObjectPlugin _objectPlugin = null!;
    private LocalVariables _locals = null!;
    private ItemWorld _world = null!;
    private InMemoryDBService _db = null!;
    private TestItemRequirementService _requirement = null!;
    private ItemEquipService _service = null!;
    private FacadeContainer _container = null!;
    private readonly List<IDisposable> _scopes = new();

    private readonly HashSet<uint> _players = new();
    private readonly HashSet<uint> _dms = new();
    private readonly HashSet<uint> _possessed = new();
    private readonly Dictionary<uint, RacialType> _races = new();
    private readonly HashSet<uint> _craftWindowOpen = new();

    private IItemService Item => _container.Get<IItemService>();
    private IItemInventoryService ItemInventory => _container.Get<IItemInventoryService>();

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _playerPlugin = new FakePlayerPlugin();
        _creaturePlugin = new FakeCreaturePlugin();
        _objectPlugin = new FakeObjectPlugin();
        _locals = new LocalVariables(_engine);
        _world = new ItemWorld(_engine);
        _db = new InMemoryDBService();
        _players.Clear();
        _dms.Clear();
        _possessed.Clear();
        _races.Clear();
        _craftWindowOpen.Clear();

        _engine.SetReturnHandler("GetIsPC", args => _players.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetIsDM", args => _dms.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetIsDMPossessed", args => _possessed.Contains((uint)args[0]!));
        _engine.SetReturnHandler("GetObjectUUID", _ => PlayerId);
        _engine.SetReturnHandler("GetRacialType", args => _races.GetValueOrDefault((uint)args[0]!, RacialType.Human));
        _engine.SetReturnHandler("NuiFindWindow", args => _craftWindowOpen.Contains((uint)args[0]!) ? 1 : 0);

        _scopes.Add(NWScriptRuntime.Override(_engine));
        _scopes.Add(PlayerPluginRuntime.Override(_playerPlugin));
        _scopes.Add(CreaturePluginRuntime.Override(_creaturePlugin));
        _scopes.Add(ObjectPluginRuntime.Override(_objectPlugin));

        _world.Add(User);
        _players.Add(User);
        _requirement = new TestItemRequirementService();
        _container = new FacadeContainer(services => services.Replace(ServiceDescriptor.Singleton<IItemRequirementService>(_requirement)));
        _scopes.Add(_container.Install());
        _service = new ItemEquipService(new CompanionLookup(), _db, _container.Get<ICraftWindowQuery>(),
            _container.Get<ITwinPistolPairRules>(), _requirement, Item);
    }

    [TearDown]
    public void TearDown()
    {
        for (var index = _scopes.Count - 1; index >= 0; index--)
            _scopes[index].Dispose();
        _scopes.Clear();
        _container.Dispose();
    }

    // ---- the parts and the ports the container builds

    [Test]
    public void TheContainerBuildsBothItemPartsAndAliasesTheItemsPortsToTheirServices()
    {
        using var plain = new FacadeContainer();

        plain.Get<IItemEquipService>().Should().BeOfType<ItemEquipService>();
        plain.Get<IItemRequirementService>().Should().BeOfType<ItemRequirementService>();
        plain.Get<ITwinPistolPairRules>().Should().BeSameAs(plain.Get<ITwinPistolEquipmentService>());
        plain.Get<ICraftWindowQuery>().Should().BeSameAs(plain.Get<ICraftMinigameRoutingService>());
    }

    // ---- equipping

    [Test]
    public void CanEquip_RefusesAPairingOfALegacyPistolWithACompanionPistol()
    {
        _world.Add(ItemA, baseItem: BaseItem.LegacyPistol);
        _world.Add(ItemB, baseItem: BaseItem.CompanionPistol);
        _world.Equip(User, InventorySlot.RightHand, ItemA);
        _world.Equip(User, InventorySlot.LeftHand, ItemB);

        _service.CanEquip(User, ItemA).Should().Be("Legacy pistols cannot be paired with a companion pistol.");
    }

    [Test]
    public void CanEquip_ChecksTheHandsTheItemWouldTakeWhenItIsGoingIntoASlot()
    {
        _world.Add(ItemA, baseItem: BaseItem.LegacyPistol);
        _world.Add(ItemB, baseItem: BaseItem.CompanionPistol);
        _world.Add(ItemC, baseItem: BaseItem.Longsword);
        _world.Equip(User, InventorySlot.LeftHand, ItemB);

        _service.CanEquip(User, ItemA, InventorySlot.RightHand).Should().Be("Legacy pistols cannot be paired with a companion pistol.");
        _service.CanEquip(User, ItemC, InventorySlot.Head).Should().BeEmpty("a slot other than a hand does not take the pair rule");
    }

    [Test]
    public void CanEquip_LetsOnlyForceSensitivePlayersEquipLightsabersAndSaberstaffs()
    {
        _world.Add(ItemA, baseItem: BaseItem.Lightsaber);
        _db.With(new Player(PlayerId) { CharacterType = CharacterType.Standard });

        _service.CanEquip(User, ItemA).Should().Be("Only Force Sensitive characters may equip that item.");

        _db.With(new Player(PlayerId) { CharacterType = CharacterType.ForceSensitive });
        _service.CanEquip(User, ItemA).Should().BeEmpty();
    }

    [Test]
    public void CanEquip_LetsDMsAndNonPlayerCreaturesEquipAnythingElse()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);
        _world.Add(ItemB, baseItem: BaseItem.Longsword);
        _world.AddProperty(ItemA, ItemPropertyType.RequiresSkill, (int)SkillType.Vibroblade, 99);
        _world.Add(Other);

        _service.CanEquip(Other, ItemA).Should().BeEmpty("a creature that is not a player or a droid is not limited");

        _players.Add(Other);
        _dms.Add(Other);
        _service.CanEquip(Other, ItemA).Should().BeEmpty("a DM is not limited");
        _dms.Remove(Other);
        _possessed.Add(Other);
        _service.CanEquip(Other, ItemA).Should().BeEmpty("a possessed creature is not limited");
    }

    [Test]
    public void CanEquip_RefusesWhileTheCraftWindowIsOpen()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);
        _craftWindowOpen.Add(User);

        _service.CanEquip(User, ItemA).Should().Be("Items cannot be equipped while crafting.");
    }

    [Test]
    public void CanEquip_ChecksTheUseLimitsOfAnOrdinaryItemAndThenItsRacialLimits()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);
        _world.AddProperty(ItemA, ItemPropertyType.RequiresSkill, (int)SkillType.Vibroblade, 5);
        _requirement.SkillRanks[SkillType.Vibroblade] = 1;

        _service.CanEquip(User, ItemA).Should().Be($"This item requires {SkillType.Vibroblade} rank 5 to use.");

        _requirement.SkillRanks[SkillType.Vibroblade] = 5;
        _service.CanEquip(User, ItemA).Should().BeEmpty();

        _world.AddProperty(ItemA, ItemPropertyType.UseLimitationRacialType, (int)RacialType.Droid);
        _service.CanEquip(User, ItemA).Should().Be("This item may only be equipped by Droids.");
    }

    [Test]
    public void CanEquip_AppliesTheLimitsToADroidTooAndIgnoresAPlainCreature()
    {
        _world.Add(Other, resref: DroidService.DroidResref);
        _races[Other] = RacialType.Droid;
        _world.Add(ItemA, baseItem: BaseItem.Armor);

        _service.CanEquip(Other, ItemA).Should().Be("Droids may not equip that item.");
    }

    [Test]
    public void CanEquip_ExplainsHowTheCompanionPistolIsMade()
    {
        _world.Add(ItemA, baseItem: BaseItem.CompanionPistol);
        _world.Add(ItemB, baseItem: BaseItem.Pistol);
        _world.Equip(User, InventorySlot.RightHand, ItemB);

        _service.CanEquip(User, ItemA, InventorySlot.LeftHand)
            .Should().Be("The off-hand pistol is created automatically by equipping a Twin Pistols item.");
    }

    [Test]
    public void CanEquip_RefusesALinkedCompanionPistolWithAnUnsupportedProperty()
    {
        var pair = ArrangeLinkedPair();
        _world.AddProperty(pair.Off, ItemPropertyType.ACBonus);

        _service.CanEquip(User, pair.Off, InventorySlot.LeftHand)
            .Should().Be("Companion pistols cannot use native or creature-wide equipment bonuses.");
    }

    [Test]
    public void CanEquip_AcceptsALinkedPairWhoseMembersMeetTheirRequirements()
    {
        var pair = ArrangeLinkedPair();

        _service.CanEquip(User, pair.Main).Should().BeEmpty();
        _service.CanEquip(User, pair.Off).Should().BeEmpty();
        ItemInventory.CanCreatureUseItem(User, pair.Main).Should().BeTrue("an active pair reads the main hand's skill as Twin Pistol");
    }

    [Test]
    public void CanEquip_ChecksBothMembersOfThePairWhicheverHandIsEquippedFirst()
    {
        var pair = ArrangeLinkedPair();
        _world.AddProperty(pair.Main, ItemPropertyType.RequiresSkill, (int)SkillType.Pistol, 10);
        _requirement.SkillRanks[SkillType.TwinPistol] = 1;

        _service.CanEquip(User, pair.Main).Should().Be($"This item requires {SkillType.TwinPistol} rank 10 to use.");

        _requirement.SkillRanks[SkillType.TwinPistol] = 10;
        _world.AddProperty(pair.Off, ItemPropertyType.RequiresSkill, (int)SkillType.Pistol, 20);
        _requirement.SkillRanks[SkillType.Pistol] = 1;
        _service.CanEquip(User, pair.Off).Should().Be($"This item requires {SkillType.Pistol} rank 20 to use.");
    }

    [Test]
    public void CanEquip_RefusesATwinPistolItemWhileAnUnlinkedItemIsInTheOffHand()
    {
        var pair = ArrangeLinkedPair();
        _world.Add(ItemC, baseItem: BaseItem.SmallShield);
        _world.Equip(User, InventorySlot.LeftHand, ItemC);

        _service.CanEquip(User, pair.Main, InventorySlot.RightHand)
            .Should().Be("Twin Pistols require both hands. Unequip your off-hand item first.");
    }

    // ---- racial limits

    [Test]
    public void GetRacialEquipError_RequiresTheDroidLimitationOnDroidGearForADroid()
    {
        _world.Add(ItemA, baseItem: BaseItem.Armor);
        _races[User] = RacialType.Droid;

        _service.GetRacialEquipError(User, ItemA).Should().Be("Droids may not equip that item.");

        _world.AddProperty(ItemA, ItemPropertyType.UseLimitationRacialType, (int)RacialType.Droid);
        _service.GetRacialEquipError(User, ItemA).Should().BeEmpty();
    }

    [Test]
    public void GetRacialEquipError_KeepsDroidOnlyGearFromEveryoneElse()
    {
        _world.Add(ItemA, baseItem: BaseItem.Armor);
        _world.AddProperty(ItemA, ItemPropertyType.UseLimitationRacialType, (int)RacialType.Human);
        _world.AddProperty(ItemA, ItemPropertyType.UseLimitationRacialType, (int)RacialType.Droid);

        _service.GetRacialEquipError(User, ItemA).Should().Be("This item may only be equipped by Droids.");
    }

    [Test]
    public void GetRacialEquipError_LeavesAnItemWithNoRacialLimitAlone()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);
        _world.AddProperty(ItemA, ItemPropertyType.DMG, costTableValue: 2);
        _races[User] = RacialType.Droid;

        _service.GetRacialEquipError(User, ItemA).Should().BeEmpty("a sword is not droid gear");
    }

    // ---- Force Sensitive weapons

    [Test]
    public void CanEquipForceSensitiveWeapon_IsTrueForDMsAndPossessedCreatures()
    {
        _dms.Add(Other);
        _service.CanEquipForceSensitiveWeapon(Other).Should().BeTrue();
        _dms.Remove(Other);
        _possessed.Add(Other);
        _service.CanEquipForceSensitiveWeapon(Other).Should().BeTrue();
    }

    [Test]
    public void CanEquipForceSensitiveWeapon_IsFalseForDroidsAndBeasts()
    {
        _world.Add(Other, resref: DroidService.DroidResref);
        _service.CanEquipForceSensitiveWeapon(Other).Should().BeFalse();

        _world.Add(ItemA);
        _engine.SetLocalInt(ItemA, "BEAST_TYPE", (int)Enum.GetValues<BeastType>().First(type => type != BeastType.Invalid));
        _service.CanEquipForceSensitiveWeapon(ItemA).Should().BeFalse();
    }

    [Test]
    public void CanEquipForceSensitiveWeapon_IsTrueForAnyOtherCreatureThatIsNotAPlayer()
    {
        _world.Add(Other);
        _service.CanEquipForceSensitiveWeapon(Other).Should().BeTrue();
    }

    [Test]
    public void CanEquipForceSensitiveWeapon_AnswersForADMOrAPossessedCreatureWithoutReadingAPlayerRecord()
    {
        _dms.Add(User);
        _service.CanEquipForceSensitiveWeapon(User).Should().BeTrue();
        _dms.Remove(User);
        _possessed.Add(User);
        _service.CanEquipForceSensitiveWeapon(User).Should().BeTrue();

        _db.Reads.Should().BeEmpty();
    }

    [Test]
    public void CanEquip_AppliesTheForceSensitiveLimitBeforeTheShortcutForCreaturesThatAreNotPlayers()
    {
        const uint beast = 1003;
        const uint plainCreature = 1004;
        _world.Add(ItemA, baseItem: BaseItem.Saberstaff);
        _world.Add(Other, resref: DroidService.DroidResref);
        _world.Add(beast);
        _engine.SetLocalInt(beast, "BEAST_TYPE", (int)Enum.GetValues<BeastType>().First(type => type != BeastType.Invalid));
        _world.Add(plainCreature);

        _service.CanEquip(Other, ItemA).Should().Be("Only Force Sensitive characters may equip that item.");
        _service.CanEquip(beast, ItemA).Should().Be("Only Force Sensitive characters may equip that item.");
        _service.CanEquip(plainCreature, ItemA).Should().BeEmpty();
    }

    [Test]
    public void CanEquipForceSensitiveWeapon_ReadsAPlayersCharacterType()
    {
        _service.CanEquipForceSensitiveWeapon(User).Should().BeFalse("a player with no record is not Force Sensitive");

        _db.With(new Player(PlayerId) { CharacterType = CharacterType.Standard });
        _service.CanEquipForceSensitiveWeapon(User).Should().BeFalse();

        _db.With(new Player(PlayerId) { CharacterType = CharacterType.ForceSensitive });
        _service.CanEquipForceSensitiveWeapon(User).Should().BeTrue();
    }

    // ---- scenery

    /// <summary>A main-hand Twin Pistols item and its generated off-hand companion, linked as the pair rules need.</summary>
    private (uint Main, uint Off) ArrangeLinkedPair()
    {
        _world.Add(ItemA, baseItem: BaseItem.Pistol);
        _world.Add(ItemB, baseItem: BaseItem.CompanionPistol);
        _engine.SetLocalInt(ItemA, TwinPistolEquipmentService.PairVariable, 1);
        _engine.SetLocalInt(ItemB, TwinPistolEquipmentService.SpareVariable, 1);
        _engine.SetLocalObject(ItemB, TwinPistolEquipmentService.MainWeaponVariable, ItemA);
        _engine.SetLocalObject(ItemB, TwinPistolEquipmentService.OwnerVariable, User);
        _world.Equip(User, InventorySlot.RightHand, ItemA);
        _world.Equip(User, InventorySlot.LeftHand, ItemB);
        return (ItemA, ItemB);
    }
}
