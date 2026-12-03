using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Crafting;

/// <summary>
/// Reads what an enhancement item gives a crafted item and what it costs the craft. It is the shared form of the reading the
/// original crafting window did when an enhancement was slotted.
/// </summary>
public class CraftEnhancementReaderService : ICraftEnhancementReaderService
{
    private readonly ICraftEnhancementPropertyService _craftEnhancementProperty;

    public CraftEnhancementReaderService(ICraftEnhancementPropertyService craftEnhancementProperty)
    {
        _craftEnhancementProperty = craftEnhancementProperty;
    }

    /// <inheritdoc />
    public CraftEnhancementReading Read(uint enhancement, RecipeDetail recipe)
    {
        var reading = new CraftEnhancementReading();
        var weaponDamageType = CombatDamageType.Invalid;

        for (var ip = GetFirstItemProperty(enhancement); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(enhancement))
        {
            if (GetItemPropertyType(ip) != ItemPropertyType.WeaponDamageType)
                continue;

            var subType = GetItemPropertySubType(ip);
            if (Enum.IsDefined(typeof(CombatDamageType), subType))
                weaponDamageType = (CombatDamageType)subType;
        }

        for (var ip = GetFirstItemProperty(enhancement); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(enhancement))
        {
            var type = GetItemPropertyType(ip);
            var subType = (EnhancementSubType)GetItemPropertySubType(ip);
            var amount = GetItemPropertyCostTableValue(ip);

            if (type == ItemPropertyType.ProgressPenalty)
            {
                reading.ProgressPenalty += amount;
            }
            else if (type == ItemPropertyType.ArmorEnhancement && recipe.EnhancementType == RecipeEnhancementType.Armor ||
                     type == ItemPropertyType.StructureEnhancement && recipe.EnhancementType == RecipeEnhancementType.Structure ||
                     type == ItemPropertyType.FoodEnhancement && recipe.EnhancementType == RecipeEnhancementType.Food ||
                     type == ItemPropertyType.StarshipEnhancement && recipe.EnhancementType == RecipeEnhancementType.Starship ||
                     type == ItemPropertyType.ModuleEnhancement && recipe.EnhancementType == RecipeEnhancementType.Module ||
                     type == ItemPropertyType.DroidEnhancement && recipe.EnhancementType == RecipeEnhancementType.Droid)
            {
                reading.Properties.AddRange(_craftEnhancementProperty.BuildItemPropertiesForEnhancement(subType, amount));
            }
            else if (type == ItemPropertyType.WeaponEnhancement && recipe.EnhancementType == RecipeEnhancementType.Weapon)
            {
                reading.Properties.AddRange(_craftEnhancementProperty.BuildItemPropertiesForEnhancement(subType, amount, weaponDamageType));
            }
        }

        return reading;
    }
}
