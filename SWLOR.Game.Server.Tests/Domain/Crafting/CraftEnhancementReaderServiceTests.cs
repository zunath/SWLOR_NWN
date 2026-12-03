using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>
/// The enhancement reader instance: what an enhancement item gives a crafted item and costs the craft. It builds the item
/// properties through the service it is given, never through the static lookup.
/// </summary>
[TestFixture]
public class CraftEnhancementReaderServiceTests
{
    private const uint Enhancement = 5001;

    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private (ItemPropertyType Type, int SubType, int Amount)[] _properties = Array.Empty<(ItemPropertyType, int, int)>();
    private int _cursor;
    private ScriptedProxy _propertyScript = null!;
    private List<(EnhancementSubType SubType, int Amount, CombatDamageType DamageType)> _built = null!;
    private CraftEnhancementReaderService _reader = null!;

    [SetUp]
    public void SetUp()
    {
        _properties = Array.Empty<(ItemPropertyType, int, int)>();
        _built = new List<(EnhancementSubType, int, CombatDamageType)>();
        _engine = new FakeNWScript();
        var property = EngineStructures.Create<ItemProperty>(1);
        _engine.SetReturnHandler("GetFirstItemProperty", _ =>
        {
            _cursor = 0;
            return property;
        });
        _engine.SetReturnHandler("GetNextItemProperty", _ =>
        {
            _cursor++;
            return property;
        });
        _engine.SetReturnHandler("GetIsItemPropertyValid", _ => _cursor < _properties.Length);
        _engine.SetReturnHandler("GetItemPropertyType", _ => _properties[_cursor].Type);
        _engine.SetReturnHandler("GetItemPropertySubType", _ => _properties[_cursor].SubType);
        _engine.SetReturnHandler("GetItemPropertyCostTableValue", _ => _properties[_cursor].Amount);
        _scope = NWScriptRuntime.Override(_engine);

        var enhancement = ScriptedProxy.Create<ICraftEnhancementPropertyService>(out _propertyScript);
        _propertyScript.On("BuildItemPropertiesForEnhancement", args =>
        {
            _built.Add(((EnhancementSubType)args[0]!, (int)args[1]!, (CombatDamageType)args[2]!));
            return new List<ItemProperty> { property };
        });
        _reader = new CraftEnhancementReaderService(enhancement);
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    private static RecipeDetail Recipe(RecipeEnhancementType type) => new() { EnhancementType = type };

    [Test]
    public void Read_SumsTheProgressPenaltyAndBuildsNoPropertyForIt()
    {
        _properties = new[]
        {
            (ItemPropertyType.ProgressPenalty, 0, 3),
            (ItemPropertyType.ProgressPenalty, 0, 4)
        };

        var reading = _reader.Read(Enhancement, Recipe(RecipeEnhancementType.Armor));

        reading.ProgressPenalty.Should().Be(7);
        reading.Properties.Should().BeEmpty();
        _built.Should().BeEmpty();
    }

    [Test]
    public void Read_BuildsAnArmorEnhancementThroughTheInjectedServiceWithNoDamageType()
    {
        _properties = new[] { (ItemPropertyType.ArmorEnhancement, 4, 12) };

        var reading = _reader.Read(Enhancement, Recipe(RecipeEnhancementType.Armor));

        reading.Properties.Should().HaveCount(1);
        _built.Should().Equal((SubType: (EnhancementSubType)4, Amount: 12, DamageType: CombatDamageType.Invalid));
    }

    [Test]
    public void Read_IgnoresAPropertyMadeForAnotherKindOfItem()
    {
        _properties = new[]
        {
            (ItemPropertyType.ArmorEnhancement, 4, 12),
            (ItemPropertyType.WeaponEnhancement, 2, 6),
            (ItemPropertyType.FoodEnhancement, 1, 1)
        };

        var reading = _reader.Read(Enhancement, Recipe(RecipeEnhancementType.Weapon));

        reading.Properties.Should().HaveCount(1);
        _built.Should().Equal((SubType: (EnhancementSubType)2, Amount: 6, DamageType: CombatDamageType.Invalid));
    }

    [Test]
    public void Read_PassesTheWeaponDamageTypeTheEnhancementNamesToAWeaponEnhancement()
    {
        _properties = new[]
        {
            (ItemPropertyType.WeaponEnhancement, 2, 6),
            (ItemPropertyType.WeaponDamageType, (int)CombatDamageType.Force, 0)
        };

        _reader.Read(Enhancement, Recipe(RecipeEnhancementType.Weapon));

        _built.Should().Equal((SubType: (EnhancementSubType)2, Amount: 6, DamageType: CombatDamageType.Force));
    }

    [Test]
    public void Read_IgnoresAWeaponDamageTypeThatIsNotAKnownDamageType()
    {
        _properties = new[]
        {
            (ItemPropertyType.WeaponEnhancement, 2, 6),
            (ItemPropertyType.WeaponDamageType, 9999, 0)
        };

        _reader.Read(Enhancement, Recipe(RecipeEnhancementType.Weapon));

        _built.Should().Equal((SubType: (EnhancementSubType)2, Amount: 6, DamageType: CombatDamageType.Invalid));
    }
}
