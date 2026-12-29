using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using NWN.Native.API;
using NWNX.NET;
using NWNX.NET.Native;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.LogService;
using BaseItem = SWLOR.NWN.API.NWScript.Enum.Item.BaseItem;
using EquipmentSlot = NWN.Native.API.EquipmentSlot;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// The engine sends the same deflect reaction for melee and ranged attacks, but the client turns
    /// that reaction into the shield block for every ranged attack, shield or not. A defender who holds
    /// a melee weapon and no shield gets the weapon parry reaction instead, which the client plays as
    /// the parry clip of the defender's grip, including any clip mapped over it. Unarmed defenders
    /// (katars and power gloves included) and ranged weapons keep the engine's reaction.
    /// </summary>
    public static unsafe class RangedDeflectionAnimation
    {
        public const byte DeflectedResult = 2;

        /// <summary>The engine's deflect reaction. The client plays it as shieldl for a ranged attack.</summary>
        public const ushort DeflectReaction = 12;

        /// <summary>
        /// The client's own parry reaction: 1hparryr, 2wparryr, 2hparryr or plparryr by grip.
        /// </summary>
        public const ushort ParryReaction = 207;

        /// <summary>
        /// Weapons held in the hand that parry with their own grip. Katars and power gloves fight unarmed.
        /// The kama trains Vibroknife but is missing from the vibroknife group.
        /// </summary>
        private static readonly HashSet<BaseItem> _parryingWeapons = new(new[] { BaseItem.Kama }
            .Concat(Item.VibrobladeBaseItemTypes)
            .Concat(Item.VibroknifeBaseItemTypes)
            .Concat(Item.LightsaberBaseItemTypes)
            .Concat(Item.HeavyVibrobladeBaseItemTypes)
            .Concat(Item.SpearBaseItemTypes)
            .Concat(Item.TwinBladeBaseItemTypes)
            .Concat(Item.SaberstaffBaseItemTypes)
            .Concat(Item.StaffBaseItemTypes));

        private static FunctionHook* _hook;

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void RegisterHook()
        {
            if (_hook != null)
                return;

            delegate* unmanaged<void*, void*, int, void> handler = &OnResolveRangedAnimations;
            _hook = NWNXAPI.RequestFunctionHook(
                NativeLibrary.GetExport(
                    NativeLibrary.GetMainProgramHandle(),
                    "_ZN12CNWSCreature23ResolveRangedAnimationsEP10CNWSObjecti"),
                (IntPtr)handler, HookOrder.Late);
        }

        /// <summary>
        /// The reaction a defender plays for one ranged attack, given the reaction the engine chose.
        /// </summary>
        public static ushort SelectReaction(ushort reaction, byte attackResult, BaseItem rightHand, BaseItem leftHand)
        {
            if (reaction != DeflectReaction || attackResult != DeflectedResult)
                return reaction;

            if (Item.ShieldBaseItemTypes.Contains(leftHand))
                return reaction;

            return _parryingWeapons.Contains(rightHand) || _parryingWeapons.Contains(leftHand) ? ParryReaction : reaction;
        }

        [UnmanagedCallersOnly]
        private static void OnResolveRangedAnimations(void* attacker, void* target, int animationTime)
        {
            var original = (delegate* unmanaged<void*, void*, int, void>)_hook->m_trampoline;
            original(attacker, target, animationTime);

            try
            {
                if (target == null)
                    return;

                var round = CNWSCreature.FromPointer(attacker).m_pcCombatRound;
                var attack = round.GetAttack(round.m_nCurrentAttack);
                if (attack.m_nReactionAnimation != DeflectReaction)
                    return;

                var defender = CNWSObject.FromPointer(target).AsNWSCreature();
                if (defender == null)
                    return;

                attack.m_nReactionAnimation = SelectReaction(
                    attack.m_nReactionAnimation,
                    attack.m_nAttackResult,
                    GetEquippedBaseItem(defender, EquipmentSlot.RightHand),
                    GetEquippedBaseItem(defender, EquipmentSlot.LeftHand));
            }
            catch (Exception ex)
            {
                // Never let a managed failure escape into the engine.
                Log.WriteError(ex, "Could not select a ranged deflection animation");
            }
        }

        private static BaseItem GetEquippedBaseItem(CNWSCreature creature, EquipmentSlot slot)
        {
            var item = creature.m_pInventory.GetItemInSlot((uint)slot);
            return item == null ? BaseItem.Invalid : (BaseItem)item.m_nBaseItem;
        }
    }
}
