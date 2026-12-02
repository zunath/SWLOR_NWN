using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The droid event handlers: the eleven scripts a spawned droid runs, the droid assembly terminal and the appearance edit. The
    /// stay-part <see cref="DroidService"/> keeps the controller data, which is reached through <see cref="IDroidService"/>; the item
    /// acquire check, the stored-item test and the saved item snapshot a disturbed droid needs are on <see cref="IDroidInventoryService"/>.
    /// </summary>
    public class DroidEventService : IDroidEventService
    {
        private readonly ICompanionControlService _companionControl;
        private readonly ICreatureStatService _stat;
        private readonly IStatusEffectApplicationService _statusEffect;
        private readonly IGuiService _gui;
        private readonly IDroidService _droid;
        private readonly IDroidInventoryService _inventory;

        public DroidEventService(
            ICompanionControlService companionControl,
            ICreatureStatService stat,
            IStatusEffectApplicationService statusEffect,
            IGuiService gui,
            IDroidService droid,
            IDroidInventoryService inventory)
        {
            _companionControl = companionControl;
            _stat = stat;
            _statusEffect = statusEffect;
            _gui = gui;
            _droid = droid;
            _inventory = inventory;
        }

        /// <summary>
        /// When a player uses a droid assembly terminal, displays the UI.
        /// </summary>
        [NWNEventHandler(ScriptName.OnDroidAssociateUsed)]
        public void UseDroidAssemblyTerminal()
        {
            var player = GetLastUsedBy();
            if (!GetIsPC(player) || GetIsDM(player))
                return;

            _gui.TogglePlayerWindow(player, GuiWindowType.DroidAssembly, null, OBJECT_SELF);
        }

        /// <summary>
        /// When the appearance of a droid is changed, update the data on the local variable.
        /// </summary>
        [NWNEventHandler(ScriptName.OnAppearanceEdit)]
        public void EditDroidAppearance()
        {
            var droid = OBJECT_SELF;
            if (!_droid.IsDroid(droid))
                return;
            var controller = _droid.GetControllerItem(droid);

            var constructedDroid = _droid.LoadConstructedDroid(controller);

            constructedDroid.AppearanceParts[CreaturePart.Head] = GetCreatureBodyPart(CreaturePart.Head, droid);
            constructedDroid.AppearanceParts[CreaturePart.Torso] = GetCreatureBodyPart(CreaturePart.Torso, droid);
            constructedDroid.AppearanceParts[CreaturePart.Pelvis] = GetCreatureBodyPart(CreaturePart.Pelvis, droid);

            constructedDroid.AppearanceParts[CreaturePart.RightBicep] = GetCreatureBodyPart(CreaturePart.RightBicep, droid);
            constructedDroid.AppearanceParts[CreaturePart.RightForearm] = GetCreatureBodyPart(CreaturePart.RightForearm, droid);
            constructedDroid.AppearanceParts[CreaturePart.RightHand] = GetCreatureBodyPart(CreaturePart.RightHand, droid);
            constructedDroid.AppearanceParts[CreaturePart.RightThigh] = GetCreatureBodyPart(CreaturePart.RightThigh, droid);
            constructedDroid.AppearanceParts[CreaturePart.RightShin] = GetCreatureBodyPart(CreaturePart.RightShin, droid);
            constructedDroid.AppearanceParts[CreaturePart.RightFoot] = GetCreatureBodyPart(CreaturePart.RightFoot, droid);

            constructedDroid.AppearanceParts[CreaturePart.LeftBicep] = GetCreatureBodyPart(CreaturePart.LeftBicep, droid);
            constructedDroid.AppearanceParts[CreaturePart.LeftForearm] = GetCreatureBodyPart(CreaturePart.LeftForearm, droid);
            constructedDroid.AppearanceParts[CreaturePart.LeftHand] = GetCreatureBodyPart(CreaturePart.LeftHand, droid);
            constructedDroid.AppearanceParts[CreaturePart.LeftThigh] = GetCreatureBodyPart(CreaturePart.LeftThigh, droid);
            constructedDroid.AppearanceParts[CreaturePart.LeftShin] = GetCreatureBodyPart(CreaturePart.LeftShin, droid);
            constructedDroid.AppearanceParts[CreaturePart.LeftFoot] = GetCreatureBodyPart(CreaturePart.LeftFoot, droid);

            _droid.SaveConstructedDroid(controller, constructedDroid);
        }

        [NWNEventHandler(ScriptName.OnDroidBlocked)]
        public void DroidOnBlocked()
        {
            ExecuteScript("x0_ch_hen_block", OBJECT_SELF);
        }

        [NWNEventHandler(ScriptName.OnDroidRoundEnd)]
        public void DroidOnEndCombatRound()
        {
            _companionControl.ProcessCombatRound(OBJECT_SELF);
        }

        [NWNEventHandler(ScriptName.OnDroidConversation)]
        public void DroidOnConversation()
        {
            if (!_companionControl.HandleConversation(OBJECT_SELF))
                ExecuteScript("x0_ch_hen_conv", OBJECT_SELF);
        }

        [NWNEventHandler(ScriptName.OnDroidDamaged)]
        public void DroidOnDamaged()
        {
            _companionControl.RegisterDefensiveThreat(OBJECT_SELF, GetLastDamager(OBJECT_SELF));
        }

        [NWNEventHandler(ScriptName.OnDroidDisturbed)]
        public void DroidOnDisturbed()
        {
            var droid = OBJECT_SELF;
            var item = GetInventoryDisturbItem(droid);
            var disturbType = GetInventoryDisturbType(droid);
            if (disturbType == DisturbType.Added)
            {
                _inventory.AcquireDroidItem(droid, item);
            }
            else
            {
                if (GetIsObjectValid(item) && _inventory.IsStoredItem(item))
                    SetDroppableFlag(item, true);
                _inventory.SaveItemSnapshot(droid);
            }
            // The stock henchman reaction can switch ranged weapons to melee.
            // Preserve theft retaliation through the companion's combat handlers.
            if (disturbType == DisturbType.Stolen)
                _companionControl.RegisterDefensiveThreat(droid, GetLastDisturbed());
        }

        [NWNEventHandler(ScriptName.OnDroidHeartbeat)]
        public void DroidOnHeartbeat()
        {
            _stat.RestoreNPCStats(false, null);
            _companionControl.ProcessHeartbeat(OBJECT_SELF);
        }

        [NWNEventHandler(ScriptName.OnDroidAttacked)]
        public void DroidOnPhysicalAttacked()
        {
            _companionControl.RegisterDefensiveThreat(OBJECT_SELF, GetLastAttacker(OBJECT_SELF));
        }

        [NWNEventHandler(ScriptName.OnDroidRest)]
        public void DroidOnRested()
        {
            var droid = OBJECT_SELF;
            ExecuteScript("x0_ch_hen_rest", droid);

            AssignCommand(droid, () => ClearAllActions());

            _statusEffect.ApplyStatusEffect(droid, droid, _statusEffect.GetStatusEffectType(StatusEffectKey.Rest), 0f);
        }

        [NWNEventHandler(ScriptName.OnDroidSpawn)]
        public void DroidOnSpawn()
        {
            var droid = OBJECT_SELF;
            AssignCommand(droid, () =>
            {
                SetIsDestroyable(true, false, false);
            });
            _stat.LoadNPCStats();
            _stat.ApplyCreatureMovementRate(droid);
            _companionControl.Initialize(droid, true);
        }

        [NWNEventHandler(ScriptName.OnDroidSpellCast)]
        public void DroidOnSpellCastAt()
        {
            if (GetLastSpellHarmful())
                _companionControl.RegisterDefensiveThreat(OBJECT_SELF, GetLastSpellCaster());
        }

        [NWNEventHandler(ScriptName.OnDroidUserDefined)]
        public void DroidOnUserDefined()
        {
            ExecuteScript("x0_ch_hen_usrdef", OBJECT_SELF);

        }
    }
}
