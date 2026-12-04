using System;
using System.Collections.Generic;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

/// <summary>
/// Repairs saved copies of Cooking dishes whose blueprints could not be eaten. Thirteen dishes were tagged with their
/// resref instead of FOOD, so the item system never handled eating them; six of those also changed their Food Bonus when
/// they were tagged. Dathomir Pie and Dantooine Flapjacks were tagged FOOD but carried properties eating ignores (Food
/// Enhancement and Force Attack) instead of a Food Bonus. Copies keep what their blueprint had when they were made, so
/// this retags them and swaps the old blueprint bonus for the current one, leaving bonuses crafting added in place.
/// Server migration 32 repairs stored items and craft records, and player migration 27 repairs character files.
/// </summary>
public static class FoodItemMigration
{
    public const string FoodTag = "FOOD";

    private static FoodRepairProperty Bonus(FoodItemPropertySubType subtype, int value) => new(ItemPropertyType.FoodBonus, (int)subtype, value);

    private static readonly FoodRepair RetagOnly = new(Array.Empty<FoodRepairProperty>(), Array.Empty<FoodRepairProperty>());

    // The six rare elite dishes all granted +1 STM Regen before they were given their own niches.
    private static FoodRepair FromStaminaRegen(params FoodRepairProperty[] current) =>
        new(new[] { Bonus(FoodItemPropertySubType.STMRegen, 1) }, current);

    private static readonly Dictionary<string, FoodRepair> Repairs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ss_skewer"] = RetagOnly,
        ["mb_braise"] = RetagOnly,
        ["gs_potpie"] = RetagOnly,
        ["rk_roast"] = RetagOnly,
        ["se_consomme"] = RetagOnly,
        ["rc_broth"] = RetagOnly,
        ["mv_tea"] = RetagOnly,
        ["ae_broth"] = FromStaminaRegen(Bonus(FoodItemPropertySubType.STMRegen, 1), Bonus(FoodItemPropertySubType.FPRegen, 1)),
        ["bl_chowder"] = FromStaminaRegen(Bonus(FoodItemPropertySubType.HPRegen, 3)),
        ["fr_stew"] = FromStaminaRegen(Bonus(FoodItemPropertySubType.CombatReadiness, 6)),
        ["sf_curry"] = FromStaminaRegen(Bonus(FoodItemPropertySubType.STM, 15)),
        ["mi_noodles"] = FromStaminaRegen(Bonus(FoodItemPropertySubType.FPRegen, 3)),
        ["dw_broth"] = FromStaminaRegen(Bonus(FoodItemPropertySubType.HP, 30)),
        ["dathomir_pie"] = new(
            new[] { new FoodRepairProperty(ItemPropertyType.FoodEnhancement, 64, 10), new FoodRepairProperty(ItemPropertyType.FoodEnhancement, 29, 5) },
            new[] { Bonus(FoodItemPropertySubType.HPRegen, 4), Bonus(FoodItemPropertySubType.ResistancePoison, 15) }),
        ["dan_flapjack"] = new(
            new[] { new FoodRepairProperty(ItemPropertyType.ForceAttack, 0, 15) },
            new[] { Bonus(FoodItemPropertySubType.Attack, 10) }),
    };

    /// <summary>The dishes whose saved copies are repaired, with their corrections.</summary>
    public static IReadOnlyDictionary<string, FoodRepair> RepairedDishes => Repairs;

    internal static FoodRepair GetRepair(string resref) =>
        resref != null && Repairs.TryGetValue(resref, out var repair) ? repair : null;
}
