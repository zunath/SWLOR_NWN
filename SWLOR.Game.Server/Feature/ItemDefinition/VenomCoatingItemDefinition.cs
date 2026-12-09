using System.Collections.Frozen;
using System.Collections.Generic;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.ItemDefinition
{
    public class VenomCoatingItemDefinition : IItemListDefinition
    {
        // Local variables set on the weapon. The combat-consumption side (owned elsewhere)
        // reads these three locals when resolving on-hit poison application.
        public const string PoisonCoatingTierVariable = "POISON_COATING_TIER";
        public const string PoisonCoatingChargesVariable = "POISON_COATING_CHARGES";
        public const string PoisonCoatingPotencyVariable = "POISON_COATING_POTENCY";

        public const int BaseCharges = 20;
        public const int ConcentratedCharges = 10;
        public const int ConcentratedDamageBonusPercent = 50;

        private static readonly FrozenDictionary<int, string> _tierLabels = new Dictionary<int, string>
        {
            [1] = "I", [2] = "II", [3] = "III", [4] = "IV", [5] = "V"
        }.ToFrozenDictionary();

        private readonly ItemBuilder _builder = new();

        public Dictionary<string, ItemDetail> BuildItems()
        {
            CreateVial("poison_vial_1", 1);
            CreateVial("poison_vial_2", 2);
            CreateVial("poison_vial_3", 3);
            CreateVial("poison_vial_4", 4);
            CreateVial("poison_vial_5", 5);
            CreateVial("conc_poison_1", 1, true);
            CreateVial("conc_poison_2", 2, true);
            CreateVial("conc_poison_3", 3, true);
            CreateVial("conc_poison_4", 4, true);
            CreateVial("conc_poison_5", 5, true);

            return _builder.Build();
        }

        private void CreateVial(string tag, int tier, bool concentrated = false)
        {
            _builder.Create(tag)
                .ActivationSpell(CastSpell.UNIQUE_POWER)
                .Delay(2f)
                .PlaysAnimation(Animation.LoopingGetMid)
                .MaxDistance(0.0f)
                .ValidationAction((user, item, target, location, itemPropertyIndex) =>
                {
                    if (!GetIsObjectValid(item) || GetItemPossessor(item) != user)
                        return "The coating must be in your inventory.";

                    if (!GetIsPC(user) || GetIsDM(user))
                    {
                        return "Only players may use this coating.";
                    }

                    if (!GetIsObjectValid(target) || GetItemPossessor(target) != user)
                        return "Select a weapon in your own inventory to coat.";

                    var baseItemType = GetBaseItemType(target);

                    if (!CanCoatWeapon(baseItemType))
                    {
                        return "Select a weapon to coat in venom.";
                    }

                    var existingTier = GetLocalInt(target, PoisonCoatingTierVariable);
                    if (existingTier > tier)
                    {
                        return $"This weapon is already coated with a stronger venom (Tier {_tierLabels[existingTier]}).";
                    }

                    return string.Empty;
                })
                .ApplyAction((user, item, target, location, itemPropertyIndex) =>
                {
                    var potency = Stat.GetStatAdjustment(user, StatType.PoisonBonus) + (concentrated ? ConcentratedDamageBonusPercent : 0);
                    var coatingDurationBonus = Stat.GetStatAdjustment(user, StatType.PoisonCoatingDurationPercent);
                    var charges = concentrated ? ConcentratedCharges : CalculateCharges(coatingDurationBonus);

                    SetLocalInt(target, PoisonCoatingTierVariable, tier);
                    SetLocalInt(target, PoisonCoatingChargesVariable, charges);
                    SetLocalInt(target, PoisonCoatingPotencyVariable, potency);

                    ItemInventory.ReduceItemStack(item, 1);

                    Log.Write(LogGroup.Crafting,
                        $"Player '{GetName(user)}' ({GetObjectUUID(user)}) applied Tier {_tierLabels[tier]}{(concentrated ? " concentrated" : string.Empty)} venom coating to '{GetName(target)}' (potency {potency}, {charges} charges).");
                    SendMessageToPC(user, $"You coat {GetName(target)} in Tier {_tierLabels[tier]}{(concentrated ? " concentrated" : string.Empty)} venom. ({charges} charges)");
                });
        }

        /// <summary>
        /// Short lines describing a coating's Venom for the recipe details window.
        /// </summary>
        public static List<string> BuildEffectSummary(int tier, bool concentrated)
        {
            var lines = new List<string>
            {
                $"{PoisonsCoatingTiers.GetVenomDamagePerTick(tier)} poison damage every {VenomStatusEffect.TickIntervalSeconds}s"
            };

            if (concentrated)
                lines.Add($"+{ConcentratedDamageBonusPercent}% Venom damage");

            lines.Add($"Venom lasts {PoisonsCoatingTiers.GetVenomDurationSeconds(tier):0}s");
            lines.Add($"{(concentrated ? ConcentratedCharges : BaseCharges)} charges, 1 use per {PoisonsService.InternalCooldownSeconds}s");

            return lines;
        }

        public static bool CanCoatWeapon(BaseItem baseItemType)
        {
            return Item.WeaponBaseItemTypes.Contains(baseItemType);
        }

        public static int CalculateCharges(int coatingDurationBonusPercent)
        {
            return BaseCharges * (100 + Math.Max(0, coatingDurationBonusPercent)) / 100;
        }
    }
}
