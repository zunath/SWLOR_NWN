using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Items;

/// <summary>
/// Unit tests of the item requirement part: the engine is a recording fake with real local variables and a scripted world of items
/// (<see cref="ItemWorld"/>), and the perk and skill reads are answered by <see cref="TestItemRequirementService"/>. The container
/// holds the same instance, so the item service and the twin pistol rules it builds read the levels and ranks the test sets.
/// </summary>
[TestFixture]
public class ItemRequirementServiceTests
{
    private const uint User = 1001;
    private const uint ItemA = 2001;
    private const uint ItemB = 2002;

    private FakeNWScript _engine = null!;
    private FakeCreaturePlugin _creaturePlugin = null!;
    private LocalVariables _locals = null!;
    private ItemWorld _world = null!;
    private TestItemRequirementService _service = null!;
    private FacadeContainer _container = null!;
    private readonly List<IDisposable> _scopes = new();

    private IItemInventoryService ItemInventory => _container.Get<IItemInventoryService>();

    private ITwinPistolEquipmentService TwinPistolEquipment => _container.Get<ITwinPistolEquipmentService>();

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _creaturePlugin = new FakeCreaturePlugin();
        _locals = new LocalVariables(_engine);
        _world = new ItemWorld(_engine);
        _scopes.Add(NWScriptRuntime.Override(_engine));
        _scopes.Add(CreaturePluginRuntime.Override(_creaturePlugin));

        _world.Add(User);
        _service = new TestItemRequirementService();
        _container = new FacadeContainer(services => services.Replace(ServiceDescriptor.Singleton<IItemRequirementService>(_service)));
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

    // ---- use limits

    [Test]
    public void GetCreatureItemUseError_NamesTheFirstUnmetPerkRequirement()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);
        _world.AddProperty(ItemA, ItemPropertyType.UseLimitationPerk, (int)PerkType.Invalid, 5);
        _world.AddProperty(ItemA, ItemPropertyType.UseLimitationPerk, (int)PerkType.AlphaRhythm, 3);
        _service.PerkLevels[PerkType.AlphaRhythm] = 2;

        _service.GetCreatureItemUseError(User, ItemA).Should().Be($"This item requires '{PerkType.AlphaRhythm}' level 3 to use.");

        _service.PerkLevels[PerkType.AlphaRhythm] = 3;
        _service.GetCreatureItemUseError(User, ItemA).Should().BeEmpty();
        ItemInventory.CanCreatureUseItem(User, ItemA).Should().BeTrue();
    }

    [Test]
    public void GetCreatureItemUseError_NamesTheFirstUnmetSkillRequirement()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);
        _world.AddProperty(ItemA, ItemPropertyType.RequiresSkill, (int)SkillType.Vibroblade, 40);
        _service.SkillRanks[SkillType.Vibroblade] = 39;

        _service.GetCreatureItemUseError(User, ItemA).Should().Be($"This item requires {SkillType.Vibroblade} rank 40 to use.");
        ItemInventory.CanCreatureUseItem(User, ItemA).Should().BeFalse();

        _service.SkillRanks[SkillType.Vibroblade] = 40;
        _service.GetCreatureItemUseError(User, ItemA).Should().BeEmpty();
    }

    [Test]
    public void GetCreatureItemUseError_ChecksTheRawAbilityScoreAndNamesTheAbilityFromTheTable()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);
        _world.AddProperty(ItemA, ItemPropertyType.RequiresStat, (int)AbilityType.Might, 25);
        _creaturePlugin.SetReturn("GetRawAbilityScore", 24);

        _service.GetCreatureItemUseError(User, ItemA).Should().Be($"This item requires {AbilityType.Might} 25 to use.");

        _world.TwoDA("iprp_reqstat", "Name", (int)AbilityType.Might, "500");
        _world.StrRef(500, "Might");
        _service.GetCreatureItemUseError(User, ItemA).Should().Be("This item requires Might 25 to use.");

        _creaturePlugin.SetReturn("GetRawAbilityScore", 25);
        _service.GetCreatureItemUseError(User, ItemA).Should().BeEmpty();
    }

    [Test]
    public void GetCreatureItemUseError_ReadsAPairedMainHandPistolsSkillRequirementAsTwinPistol()
    {
        _world.Add(ItemA, baseItem: BaseItem.Pistol);
        _world.AddProperty(ItemA, ItemPropertyType.RequiresSkill, (int)SkillType.Pistol, 30);
        _service.SkillRanks[SkillType.Pistol] = 100;
        _service.SkillRanks[SkillType.TwinPistol] = 10;

        _service.GetCreatureItemUseError(User, ItemA).Should().BeEmpty();
        _service.GetCreatureItemUseError(User, ItemA, SkillType.TwinPistol)
            .Should().Be($"This item requires {SkillType.TwinPistol} rank 30 to use.");
    }

    // ---- the pair's requirement skill

    [Test]
    public void ResolveRequirementSkill_IsTheTwinPistolRulesPairTestForEveryItemRequirementAndPairing()
    {
        // The rule used to ask the twin pistol service whether the item pairs with a companion pistol; it now names the pistols.
        var pairRules = new TwinPistolEquipmentService(null!, null!, null!, null!);
        foreach (var itemType in Enum.GetValues<BaseItem>())
        foreach (var requirement in Enum.GetValues<SkillType>())
        foreach (var paired in new[] { false, true })
        {
            var expected = paired && requirement == SkillType.Pistol && pairRules.IsPair(itemType, BaseItem.CompanionPistol)
                ? SkillType.TwinPistol
                : requirement;
            _service.ResolveRequirementSkill(itemType, requirement, paired)
                .Should().Be(expected, $"{itemType} with a {requirement} requirement, paired {paired}");
        }
    }

    [Test]
    public void TheTwinPistolPairReadsTheRequirementPartTheContainerHolds()
    {
        _world.Add(ItemA, baseItem: BaseItem.Pistol);
        _world.Add(ItemB, baseItem: BaseItem.CompanionPistol);
        _engine.SetLocalInt(ItemA, TwinPistolEquipmentService.PairVariable, 1);
        _engine.SetLocalInt(ItemB, TwinPistolEquipmentService.SpareVariable, 1);
        _engine.SetLocalObject(ItemB, TwinPistolEquipmentService.MainWeaponVariable, ItemA);
        _engine.SetLocalObject(ItemB, TwinPistolEquipmentService.OwnerVariable, User);
        _world.Equip(User, InventorySlot.RightHand, ItemA);
        _world.Equip(User, InventorySlot.LeftHand, ItemB);
        _world.AddProperty(ItemA, ItemPropertyType.RequiresSkill, (int)SkillType.Pistol, 10);
        _service.SkillRanks[SkillType.Pistol] = 10;
        _service.SkillRanks[SkillType.TwinPistol] = 9;

        TwinPistolEquipment.IsActivePair(User).Should().BeFalse("the paired main hand's Pistol requirement is read as Twin Pistol");
        ItemInventory.CanCreatureUseItem(User, ItemA).Should().BeTrue("outside an active pair the main hand keeps its Pistol requirement");

        _service.SkillRanks[SkillType.TwinPistol] = 10;
        TwinPistolEquipment.IsActivePair(User).Should().BeTrue();
        ItemInventory.CanCreatureUseItem(User, ItemA).Should().BeTrue();
    }
}
