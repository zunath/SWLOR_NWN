using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.UI.Component;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// The checks that decide whether a worn armor's neck, robe and parts can be shown on the wearer's body: which body model the
/// wearer has, which styles the body offers, and when a saved style is left alone. The repairs themselves write native item data
/// and are covered in the engine.
/// </summary>
[TestFixture]
public class ArmorAppearanceRepairTests
{
    private const uint Creature = 10;
    private const uint Armor = 11;
    private const uint Other = 12;

    private TintMapWorld _world = null!;
    private FacadeContainer _container = null!;
    private INeckAppearanceService NeckAppearance => _container.Get<INeckAppearanceService>();
    private IRobeAppearanceService RobeAppearance => _container.Get<IRobeAppearanceService>();
    private IArmorPartAppearanceService ArmorPartAppearance => _container.Get<IArmorPartAppearanceService>();
    private IDisposable _installed = null!;
    private readonly HashSet<string> _models = new(StringComparer.OrdinalIgnoreCase);

    [SetUp]
    public void SetUp()
    {
        _world = new TintMapWorld();
        _container = new FacadeContainer();
        _installed = _container.Install();
        _world.Add(Creature, ObjectType.Creature);
        _world.Add(Armor, ObjectType.Item);
        _world.Add(Other, ObjectType.Item);
        _world.Engine.SetReturnHandler("GetAppearanceType", _ => AppearanceType.Human);
        _world.Set2DA("appearance", "MODELTYPE", (int)AppearanceType.Human, "P");
        _world.Set2DA("appearance", "RACE", (int)AppearanceType.Human, "H");
        // A model counts as present when its MDL resource is aliased; none has a LOD list.
        _world.Engine.SetReturnHandler("ResManGetAliasFor", args => _models.Contains((string)args[0]!) && (ResType)args[1]! == ResType.MDL ? "alias" : string.Empty);
        _world.Equip(Creature, InventorySlot.Chest, Armor);
    }

    [TearDown]
    public void TearDown()
    {
        _installed.Dispose();
        _container.Dispose();
        _world.Dispose();
    }

    [Test]
    public void GetBodyModel_NamesTheBodyOfAPartsCreatureAndNothingForOtherModels()
    {
        NeckAppearance.GetBodyModel(Creature).Should().Be("pmh0");
        NeckAppearance.GetBodyModel(Creature, canonical: true).Should().Be("pmh0");

        _world.Set2DA("appearance", "MODELTYPE", (int)AppearanceType.Human, "S");
        NeckAppearance.GetBodyModel(Creature).Should().BeEmpty("a creature without modular parts has no body model");

        _world.Set2DA("appearance", "MODELTYPE", (int)AppearanceType.Human, "P");
        _world.Set2DA("appearance", "RACE", (int)AppearanceType.Human, "HH");
        NeckAppearance.GetBodyModel(Creature).Should().BeEmpty("a race of more than one letter names no body");
    }

    [Test]
    public void GetAvailableStyles_KeepsZeroAndTheNeckStylesTheBodyHasAModelFor()
    {
        _models.Add("pmh0_neck257");

        NeckAppearance.GetModel(Creature, 257).Should().Be("pmh0_neck257");
        NeckAppearance.GetModel(Creature, 260).Should().BeEmpty();
        NeckAppearance.GetAvailableStyles(Creature, new[] { 0, 257, 260, 257 }).Should().Equal(0, 257);
    }

    [Test]
    public void RemoveUnavailableNeck_LeavesAnItemThatIsNotWornAndAStyleThatShowsAlone()
    {
        _world.SetAppearance(Armor, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.Neck, 260);

        NeckAppearance.RemoveUnavailableNeck(Creature, Other).Should().BeFalse("only the worn chest item is repaired");

        _models.Add("pmh0_neck260");
        NeckAppearance.RemoveUnavailableNeck(Creature, Armor).Should().BeFalse("a neck the body can show is kept");

        _world.SetAppearance(Armor, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.Neck, 0);
        NeckAppearance.RemoveUnavailableNeck(Creature, Armor).Should().BeFalse("the wearer's own neck needs no repair");

        _world.Set2DA("appearance", "MODELTYPE", (int)AppearanceType.Human, "S");
        NeckAppearance.RemoveUnavailableNeck(Creature, Armor).Should().BeFalse("a creature without modular parts keeps its saved neck");
    }

    [Test]
    public void RemoveUnavailableRobe_LeavesAnItemThatIsNotWornAndARobeThatHasNoModelToCheck()
    {
        RobeAppearance.RemoveUnavailableRobe(Creature, Other).Should().BeFalse("only the worn chest item is repaired");

        RobeAppearance.RemoveUnavailableRobe(Creature, Armor).Should().BeFalse("no robe is saved");

        _world.SetAppearance(Armor, ItemAppearanceType.ArmorModel, (int)AppearanceArmor.Robe, 187);
        _world.Set2DA("appearance", "MODELTYPE", (int)AppearanceType.Human, "S");
        RobeAppearance.RemoveUnavailableRobe(Creature, Armor).Should().BeFalse("a creature without modular parts has no robe model to validate");
    }

    [Test]
    public void GetAvailableStyles_ForRobesKeepsZeroAndDropsStylesWithoutAModel()
    {
        _world.Set2DA("appearance", "MODELTYPE", (int)AppearanceType.Human, "S");

        RobeAppearance.GetAvailableStyles(Creature, new[] { 0, 187, 0 }).Should().Equal(0);
    }

    [Test]
    public void GetAvailableOptions_OffersTheStylesOfThePartTheWearersBodyHasAModelFor()
    {
        _models.Add("pmh0_chest004");
        var options = new[] { new GuiComboEntry("None", 0), new GuiComboEntry("Four", 4), new GuiComboEntry("Five", 5) };

        var offered = ArmorPartAppearance.GetAvailableOptions(Creature, AppearanceArmor.Torso, options);

        offered.Select(option => option.Value).Should().Equal(0, 4);
    }

    [Test]
    public void RemoveUnavailableParts_LeavesAnItemThatIsNotWornAndPartsThatShowOnTheBody()
    {
        ArmorPartAppearance.RemoveUnavailableParts(Creature, Other).Should().BeFalse("only the worn chest item is repaired");

        ArmorPartAppearance.RemoveUnavailableParts(Creature, Armor).Should().BeFalse("saved parts of zero show the wearer's own body");
    }
}
