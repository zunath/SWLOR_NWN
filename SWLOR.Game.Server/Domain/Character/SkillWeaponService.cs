using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SkillType = SWLOR.Game.Server.Domain.Foundation.SkillType;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The skill an equipped weapon attacks with: its base item's attack skill, or Twin Pistol for both items of an active pair.
    /// A Character service above <see cref="SkillService"/>, so the skill catalog does not read the pairing, whose requirement
    /// check reads skill ranks.
    /// </summary>
    public class SkillWeaponService : ISkillWeaponService
    {
        private readonly ISkillService _skill;
        private readonly ITwinPistolPairQuery _twinPistolEquipment;

        public SkillWeaponService(ISkillService skill, ITwinPistolPairQuery twinPistolEquipment)
        {
            _skill = skill;
            _twinPistolEquipment = twinPistolEquipment;
        }

        /// <summary>Resolves equipped attack identity without rewriting a weapon's stored requirements.</summary>
        public SkillType GetWeaponSkill(uint creature, uint weapon, SkillType? explicitOverride = null)
        {
            if (explicitOverride.HasValue && explicitOverride != SkillType.Invalid)
                return explicitOverride.Value;
            if (!GetIsObjectValid(weapon)) return SkillType.Invalid;

            var weaponType = GetBaseItemType(weapon);
            var main = GetItemInSlot(InventorySlot.RightHand, creature);
            var off = GetItemInSlot(InventorySlot.LeftHand, creature);
            if ((weapon == main || weapon == off) && _twinPistolEquipment.IsActivePair(creature))
                return SkillType.TwinPistol;
            return weaponType == BaseItem.CompanionPistol ? SkillType.Invalid : _skill.GetAttackSkillTypeByBaseItem(weaponType);
        }
    }
}
