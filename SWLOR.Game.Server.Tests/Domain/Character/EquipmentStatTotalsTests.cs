using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum.Item;
using BaseItem = SWLOR.NWN.API.NWScript.Enum.Item.BaseItem;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The gear totals over the two ports their creator passes, and the two ports as the item and resistance services answer them.
/// </summary>
[TestFixture]
public class EquipmentStatTotalsTests
{
    private FacadeContainer _container = null!;

    [OneTimeSetUp]
    public void BuildContainer() => _container = new FacadeContainer();

    [OneTimeTearDown]
    public void DisposeContainer() => _container.Dispose();

    [Test]
    public void Accuracy_counts_only_when_the_port_says_the_base_item_is_not_a_weapon()
    {
        var weapons = new Weapons { BaseItem.Longsword };
        var totals = new EquipmentStatTotals(weapons, new Resistances());

        totals.Add(ItemPropertyType.Accuracy, -1, 4, BaseItem.Longsword);
        totals.Add(ItemPropertyType.Accuracy, -1, 6, BaseItem.Ring);
        totals.Add(ItemPropertyType.Accuracy, -1, 9, BaseItem.CreatureItem);

        totals.GetTotal(EquipmentRecordStats.Accuracy).Should().Be(6);
        weapons.Asked.Should().Equal(BaseItem.Longsword, BaseItem.Ring, BaseItem.CreatureItem);
    }

    [Test]
    public void Resistance_counts_the_decoded_amount_of_each_valid_type_only()
    {
        var resistances = new Resistances { ResistanceType.Fire };
        var totals = new EquipmentStatTotals(new Weapons(), resistances);

        totals.Add(ItemPropertyType.Resistance, (int)ResistanceType.Fire, 12);
        totals.Add(ItemPropertyType.Resistance, (int)ResistanceType.Fire, 3);
        totals.Add(ItemPropertyType.Resistance, (int)ResistanceType.Ice, 50);

        totals.GetResistance(ResistanceType.Fire).Should().Be(30, "each amount decodes through the port (twice the cost table value here)");
        totals.GetResistance(ResistanceType.Ice).Should().Be(0, "an invalid type is skipped");
        resistances.Decoded.Should().Equal(12, 3);
    }

    [Test]
    public void The_item_service_answers_the_weapon_port_as_its_own_weapon_check()
    {
        var item = _container.Get<IItemService>();
        var port = _container.Get<IAttackWeaponTypes>();

        port.Should().BeSameAs(item, "the port is an alias, not a second instance");
        foreach (var baseItem in Enum.GetValues<BaseItem>())
            port.IsAttackWeaponType(baseItem).Should().Be(item.IsAttackWeaponType(baseItem), baseItem.ToString());
        port.IsAttackWeaponType(BaseItem.Longsword).Should().BeTrue();
        port.IsAttackWeaponType(BaseItem.Ring).Should().BeFalse();
    }

    [Test]
    public void The_resistance_service_answers_the_resistance_port_as_its_own_reads()
    {
        var resistance = _container.Get<IResistanceService>();
        var port = _container.Get<IResistanceTypes>();

        port.Should().BeSameAs(resistance, "the port is an alias, not a second instance");
        foreach (var type in Enum.GetValues<ResistanceType>())
            port.IsValidResistanceType(type).Should().Be(resistance.IsValidResistanceType(type), type.ToString());
        port.IsValidResistanceType(ResistanceType.Fire).Should().BeTrue();
        foreach (var amount in new[] { -3, -1, 0, 1, 10, 25 })
            port.DecodeItemPropertyCostTableValue(resistance.EncodeItemPropertyCostTableValue(amount)).Should().Be(amount);
    }

    [Test]
    public void Totals_over_the_real_ports_match_the_values_the_old_lookups_gave()
    {
        var resistance = _container.Get<IResistanceService>();
        var totals = new EquipmentStatTotals(_container.Get<IAttackWeaponTypes>(), _container.Get<IResistanceTypes>());

        totals.Add(ItemPropertyType.Accuracy, -1, 9, BaseItem.Longsword);
        totals.Add(ItemPropertyType.Accuracy, -1, 6, BaseItem.Ring);
        totals.Add(ItemPropertyType.Resistance, (int)ResistanceType.Fire, resistance.EncodeItemPropertyCostTableValue(10));
        totals.Add(ItemPropertyType.Resistance, (int)ResistanceType.Ice, resistance.EncodeItemPropertyCostTableValue(-5));

        totals.GetTotal(EquipmentRecordStats.Accuracy).Should().Be(6);
        totals.GetResistance(ResistanceType.Fire).Should().Be(10);
        totals.GetResistance(ResistanceType.Ice).Should().Be(-5);
    }

    private sealed class Weapons : List<BaseItem>, IAttackWeaponTypes
    {
        public List<BaseItem> Asked { get; } = new();

        public bool IsAttackWeaponType(BaseItem baseItem)
        {
            Asked.Add(baseItem);
            return Contains(baseItem);
        }
    }

    private sealed class Resistances : List<ResistanceType>, IResistanceTypes
    {
        public List<int> Decoded { get; } = new();

        public bool IsValidResistanceType(ResistanceType type) => Contains(type);

        public int DecodeItemPropertyCostTableValue(int costTableValue)
        {
            Decoded.Add(costTableValue);
            return costTableValue * 2;
        }
    }
}
