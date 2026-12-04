using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Feature.MigrationDefinition;

/// <summary>A dish property as its blueprint saved it: type, subtype and cost table value.</summary>
public sealed record FoodRepairProperty(ItemPropertyType Type, int Subtype, int Value);
