using System.Collections.Generic;
using SWLOR.Game.Server.Service.DMToolService;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Service.StatService
{
    /// <summary>
    /// Reads the HP values creature and stat skin blueprints were authored with, straight from their templates, so a
    /// creature whose saved copy lost them can get them back. Each blueprint is read once.
    /// </summary>
    public static class NPCHitPointBlueprints
    {
        private const int CreatureArmorSlotStructId = 1 << 17;
        private static readonly Dictionary<string, int> _skinBudgets = new();
        private static readonly Dictionary<string, (int BaseHitPoints, int HitDice, string SkinResref)> _creatures = new();

        /// <summary>
        /// Returns the NPCHP budget a stat skin blueprint grants, or 0 when it grants none or does not exist.
        /// </summary>
        /// <param name="skinResref">The skin's blueprint resref.</param>
        public static int GetSkinHPBudget(string skinResref)
        {
            if (string.IsNullOrEmpty(skinResref))
                return 0;

            if (_skinBudgets.TryGetValue(skinResref, out var budget))
                return budget;

            var properties = DMTemplateFields.ReadList(TemplateToJson(skinResref, ResType.UTI), "PropertiesList");
            for (var index = 0; index < JsonGetLength(properties); index++)
            {
                var property = JsonArrayGet(properties, index);
                if (DMTemplateFields.ReadInt(property, "PropertyName", -1) == (int)ItemPropertyType.NPCHP)
                    budget += DMTemplateFields.ReadInt(property, "CostValue");
            }

            _skinBudgets[skinResref] = budget;
            return budget;
        }

        /// <summary>
        /// Gets the native base HP (UTC HitPoints) of the creature blueprint a creature was made from. It applies only
        /// while the creature still has the blueprint's levels and skin, since a DM may have changed either.
        /// </summary>
        /// <param name="creatureResref">The creature's blueprint resref.</param>
        /// <param name="skinResref">The blueprint resref of the skin the creature wears.</param>
        /// <param name="hitDice">The creature's current levels.</param>
        /// <param name="baseHitPoints">The blueprint's base HP.</param>
        public static bool TryGetBaseHitPoints(string creatureResref, string skinResref, int hitDice, out int baseHitPoints)
        {
            baseHitPoints = 0;
            if (string.IsNullOrEmpty(creatureResref))
                return false;

            if (!_creatures.TryGetValue(creatureResref, out var blueprint))
            {
                blueprint = ReadCreature(TemplateToJson(creatureResref, ResType.UTC));
                _creatures[creatureResref] = blueprint;
            }

            if (blueprint.BaseHitPoints <= 0 ||
                blueprint.HitDice != hitDice ||
                !string.Equals(blueprint.SkinResref, skinResref, System.StringComparison.OrdinalIgnoreCase))
                return false;

            baseHitPoints = blueprint.BaseHitPoints;
            return true;
        }

        private static (int BaseHitPoints, int HitDice, string SkinResref) ReadCreature(Json template)
        {
            var hitDice = 0;
            var classes = DMTemplateFields.ReadList(template, "ClassList");
            for (var index = 0; index < JsonGetLength(classes); index++)
                hitDice += DMTemplateFields.ReadInt(JsonArrayGet(classes, index), "ClassLevel");

            var skinResref = string.Empty;
            var equipped = DMTemplateFields.ReadList(template, "Equip_ItemList");
            for (var index = 0; index < JsonGetLength(equipped); index++)
            {
                var entry = JsonArrayGet(equipped, index);
                if (JsonGetInt(JsonObjectGet(entry, "__struct_id")) == CreatureArmorSlotStructId)
                    skinResref = DMTemplateFields.ReadString(entry, "EquippedRes");
            }

            return (DMTemplateFields.ReadInt(template, "HitPoints"), hitDice, skinResref);
        }
    }
}
