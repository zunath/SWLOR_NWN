using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Economy;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.UI.Component;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public class LightsaberWorkbenchViewModel : GuiViewModelBase<LightsaberWorkbenchViewModel, GuiPayloadBase>
    {
        private const string BlankTexture = "Blank";
        private const int EnhancementSlotCount = 2;

        private BaseItem _weaponType;
        private int _topIndex;
        private int _bottomIndex;

        // The top the player last picked with the top arrows. Browsing hilts or switching weapon
        // type passes through configurations that cannot take every emitter (shoto and crossguard
        // emitters fit straight hilts only); the pick is kept and restored once a configuration
        // takes it again, instead of being replaced by the first top for good.
        private SaberBladeColor _chosenTop;
        private bool _isChosenTopWarningShown;

        // Selection never removes an item from the inventory. UUIDs prevent a destroyed item's
        // recycled object handle from silently selecting a different input.
        private readonly uint[] _enhancementItems = { OBJECT_INVALID, OBJECT_INVALID };
        private readonly string[] _enhancementIds = new string[EnhancementSlotCount];
        private readonly List<ItemProperty>[] _enhancementProperties =
        {
            new List<ItemProperty>(),
            new List<ItemProperty>()
        };

        private uint _submissionItem = OBJECT_INVALID;
        private string _submissionId;
        private bool _isConstructing;

        public bool IsLightsaberSelected
        {
            get => Get<bool>();
            set => Set(value);
        }

        public bool IsSaberstaffSelected
        {
            get => Get<bool>();
            set => Set(value);
        }

        public int SelectedLightBrightnessIndex
        {
            get => Get<int>();
            set => Set(value);
        }

        public int SelectedLightColor
        {
            get => Get<int>();
            set => Set(value);
        }

        public string TopName
        {
            get => Get<string>();
            set => Set(value);
        }

        public string TopPreview
        {
            get => Get<string>();
            set => Set(value);
        }

        public string TopCountText
        {
            get => Get<string>();
            set => Set(value);
        }

        public string BottomName
        {
            get => Get<string>();
            set => Set(value);
        }

        public string BottomPreview
        {
            get => Get<string>();
            set => Set(value);
        }

        public string BottomCountText
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Enhancement1Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Enhancement1Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Enhancement2Tooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string Enhancement2Resref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string SubmissionTooltip
        {
            get => Get<string>();
            set => Set(value);
        }

        public string SubmissionResref
        {
            get => Get<string>();
            set => Set(value);
        }

        public string StatusText
        {
            get => Get<string>();
            set => Set(value);
        }

        public GuiColor StatusColor
        {
            get => Get<GuiColor>();
            set => Set(value);
        }

        private IReadOnlyList<SaberHiltPart> Bottoms => LightsaberWorkbench.GetHilts(_weaponType);

        private SaberHiltPart SelectedBottom => Bottoms[_bottomIndex];

        // The top (emitter) model carries the blade color; curved bottom hilts
        // require the curved emitter set, so the available tops depend on the bottom.
        private IReadOnlyList<SaberBladeColor> AvailableTops =>
            LightsaberWorkbench.GetBladeColors(_weaponType, SelectedBottom.IsCurved);

        private SaberBladeColor SelectedTop => AvailableTops[_topIndex];

        protected override void Initialize(GuiPayloadBase initialPayload)
        {
            _isConstructing = false;
            _weaponType = BaseItem.Lightsaber;
            _topIndex = 0;
            _bottomIndex = 0;
            _chosenTop = null;
            _isChosenTopWarningShown = false;

            for (var slot = 0; slot < EnhancementSlotCount; slot++)
            {
                _enhancementItems[slot] = OBJECT_INVALID;
                _enhancementIds[slot] = string.Empty;
                _enhancementProperties[slot].Clear();
            }

            Enhancement1Tooltip = "Select Enhancement #1";
            Enhancement1Resref = BlankTexture;
            Enhancement2Tooltip = "Select Enhancement #2";
            Enhancement2Resref = BlankTexture;

            _submissionItem = OBJECT_INVALID;
            _submissionId = string.Empty;
            SubmissionTooltip = "Select Weapon Submission Token";
            SubmissionResref = BlankTexture;

            StatusText = string.Empty;
            StatusColor = GuiColor.Green;

            RefreshWeaponType();
            _chosenTop = SelectedTop;
            SelectedLightColor = LightsaberWorkbenchService.MatchBladeLightColor;
            // Dim (5m) by default; the larger Normal (15m) light is opt-in.
            SelectedLightBrightnessIndex = 0;
            WatchOnClient(model => model.SelectedLightColor);
            WatchOnClient(model => model.SelectedLightBrightnessIndex);
        }

        private void RefreshWeaponType()
        {
            IsLightsaberSelected = _weaponType == BaseItem.Lightsaber;
            IsSaberstaffSelected = _weaponType == BaseItem.Saberstaff;

            RefreshBottom();
        }

        private void RefreshBottom()
        {
            var bottoms = Bottoms;
            if (_bottomIndex >= bottoms.Count)
                _bottomIndex = 0;

            BottomName = SelectedBottom.Name;
            BottomPreview = SelectedBottom.PreviewResref;
            BottomCountText = $"{_bottomIndex + 1} / {bottoms.Count}";

            RefreshTop();
        }

        private void RefreshTop()
        {
            var tops = AvailableTops;
            if (_topIndex >= tops.Count)
                _topIndex = 0;

            TopName = SelectedTop.Name;
            TopPreview = SelectedTop.PreviewResref;
            TopCountText = $"{_topIndex + 1} / {tops.Count}";
            RefreshChosenTopWarning();
        }

        // Tells the player when the shown top is a stand-in for a pick this hilt cannot take,
        // so a construct never silently builds a different blade than the one they chose.
        private void RefreshChosenTopWarning()
        {
            var isChosenTopUnavailable = _chosenTop != null &&
                LightsaberWorkbench.FindTopIndex(AvailableTops, _chosenTop) < 0;
            if (isChosenTopUnavailable)
            {
                // The status label fits one short line.
                StatusText = $"{_chosenTop.Name} does not fit this hilt.";
                StatusColor = GuiColor.Red;
                _isChosenTopWarningShown = true;
            }
            else if (_isChosenTopWarningShown)
            {
                StatusText = string.Empty;
                StatusColor = GuiColor.Green;
                _isChosenTopWarningShown = false;
            }
        }

        private void SwitchWeaponType(BaseItem weaponType)
        {
            if (_isConstructing || _weaponType == weaponType)
            {
                RefreshWeaponType();
                return;
            }

            _weaponType = weaponType;
            _bottomIndex = 0;
            RestoreChosenTop();
            RefreshWeaponType();
        }

        private void ChangeBottom(int direction)
        {
            if (_isConstructing)
                return;

            var count = Bottoms.Count;
            _bottomIndex = (_bottomIndex + direction + count) % count;
            RestoreChosenTop();
            RefreshBottom();
        }

        private void ChangeTop(int direction)
        {
            if (_isConstructing)
                return;

            var count = AvailableTops.Count;
            _topIndex = (_topIndex + direction + count) % count;
            _chosenTop = SelectedTop;
            RefreshTop();
        }

        // Shows the player's chosen top on the current hilt and weapon type, or the first top
        // while this configuration cannot take it. The choice itself only changes through the
        // top arrows, so it comes back as soon as a hilt that takes it is selected again.
        private void RestoreChosenTop()
        {
            var index = LightsaberWorkbench.FindTopIndex(AvailableTops, _chosenTop);
            _topIndex = index > -1 ? index : 0;
        }

        public Action OnClickLightsaber() => () => SwitchWeaponType(BaseItem.Lightsaber);

        public Action OnClickSaberstaff() => () => SwitchWeaponType(BaseItem.Saberstaff);

        public Action OnClickPreviousTop() => () => ChangeTop(-1);

        public Action OnClickNextTop() => () => ChangeTop(1);

        public Action OnClickPreviousBottom() => () => ChangeBottom(-1);

        public Action OnClickNextBottom() => () => ChangeBottom(1);

        private bool IsValidEnhancement(uint item)
        {
            if (GetItemPossessor(item) != Player)
            {
                FloatingTextStringOnCreature("Item must be in your inventory.", Player, false);
                return false;
            }

            var foundWeaponEnhancement = false;
            var enhancementLevel = -1;
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                var type = GetItemPropertyType(ip);
                if (type == ItemPropertyType.WeaponEnhancement)
                {
                    foundWeaponEnhancement = true;
                }

                if (type == ItemPropertyType.EnhancementLevel)
                {
                    enhancementLevel = GetItemPropertyCostTableValue(ip);
                }

                if (foundWeaponEnhancement && enhancementLevel > -1)
                    break;
            }

            if (!foundWeaponEnhancement || enhancementLevel == -1)
            {
                FloatingTextStringOnCreature("Item must be a weapon enhancement.", Player, false);
                return false;
            }

            if (enhancementLevel - LightsaberWorkbenchService.EnhancementRecipeLevel > 5)
            {
                FloatingTextStringOnCreature("That enhancement is too advanced for this workbench.", Player, false);
                return false;
            }

            return true;
        }

        private void CollectEnhancementProperties(uint item, List<ItemProperty> itemProperties)
        {
            var weaponDamageType = CombatDamageType.Invalid;
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) == ItemPropertyType.WeaponDamageType)
                {
                    var subType = GetItemPropertySubType(ip);
                    if (Enum.IsDefined(typeof(CombatDamageType), subType))
                        weaponDamageType = (CombatDamageType)subType;
                }
            }

            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) != ItemPropertyType.WeaponEnhancement)
                    continue;

                var subType = (EnhancementSubType)GetItemPropertySubType(ip);
                var amount = GetItemPropertyCostTableValue(ip);
                itemProperties.AddRange(CraftEnhancementProperty.BuildItemPropertiesForEnhancement(subType, amount, weaponDamageType));
            }
        }

        private void ToggleEnhancementSlot(int slot, Action<string> setTooltip, Action<string> setResref)
        {
            if (_isConstructing)
                return;

            if (_enhancementItems[slot] == OBJECT_INVALID)
            {
                Targeting.EnterTargetingMode(Player, ObjectType.Item, "Please click on an enhancement within your inventory.",
                    item =>
                    {
                        if (_isConstructing || !SelectEnhancement(slot, item))
                            return;
                        setTooltip(GetName(item));
                        setResref(ItemDisplay.GetIconResref(item));

                    });
            }
            else
            {
                ShowModal("Will you remove the enhancement?", () =>
                {
                    ReturnEnhancement(slot);
                    setTooltip($"Select Enhancement #{slot + 1}");
                    setResref(BlankTexture);
                });
            }
        }

        private bool SelectEnhancement(int slot, uint item)
        {
            if (!IsValidEnhancement(item))
                return false;
            if (_enhancementItems.Contains(item) || item == _submissionItem)
            {
                FloatingTextStringOnCreature("That item is already selected. Choose a separate enhancement.", Player, false);
                return false;
            }

            _enhancementItems[slot] = item;
            _enhancementIds[slot] = GetObjectUUID(item);
            return true;
        }

        private void ReturnEnhancement(int slot)
        {
            _enhancementItems[slot] = OBJECT_INVALID;
            _enhancementIds[slot] = string.Empty;
            _enhancementProperties[slot].Clear();
        }

        public Action OnClickEnhancement1() => () =>
        {
            ToggleEnhancementSlot(0, tooltip => Enhancement1Tooltip = tooltip, resref => Enhancement1Resref = resref);
        };

        public Action OnClickEnhancement2() => () =>
        {
            ToggleEnhancementSlot(1, tooltip => Enhancement2Tooltip = tooltip, resref => Enhancement2Resref = resref);
        };

        public Action OnClickSubmissionToken() => () =>
        {
            if (_isConstructing)
                return;

            if (_submissionItem == OBJECT_INVALID)
            {
                Targeting.EnterTargetingMode(Player, ObjectType.Item, "Please click on a Weapon Submission Token within your inventory.",
                    item =>
                    {
                        if (_isConstructing)
                            return;
                        if (GetItemPossessor(item) != Player)
                        {
                            FloatingTextStringOnCreature("Item must be in your inventory.", Player, false);
                            return;
                        }

                        if (GetTag(item) != LightsaberWorkbenchService.WeaponSubmissionTokenTag)
                        {
                            FloatingTextStringOnCreature("Item must be a Weapon Submission Token.", Player, false);
                            return;
                        }

                        if (_enhancementItems.Contains(item))
                            return;
                        _submissionItem = item;
                        _submissionId = GetObjectUUID(item);
                        SubmissionTooltip = GetName(item);
                        SubmissionResref = ItemDisplay.GetIconResref(item);

                    });
            }
            else
            {
                ShowModal("Will you remove the Weapon Submission Token?", () =>
                {
                    ReturnSubmissionToken();
                    SubmissionTooltip = "Select Weapon Submission Token";
                    SubmissionResref = BlankTexture;
                });
            }
        };

        private void ReturnSubmissionToken()
        {
            _submissionItem = OBJECT_INVALID;
            _submissionId = string.Empty;
        }

        private bool IsSelectedInputAvailable(uint item, string id)
        {
            return GetIsObjectValid(item) && GetItemPossessor(item) == Player && GetObjectUUID(item) == id;
        }

        private bool ValidateSelectedInputs()
        {
            for (var slot = 0; slot < EnhancementSlotCount; slot++)
            {
                _enhancementProperties[slot].Clear();
                var input = _enhancementItems[slot];
                if (input == OBJECT_INVALID)
                    continue;
                if (!IsSelectedInputAvailable(input, _enhancementIds[slot]) || !IsValidEnhancement(input))
                    return false;
                CollectEnhancementProperties(input, _enhancementProperties[slot]);
            }

            return _submissionItem == OBJECT_INVALID ||
                (IsSelectedInputAvailable(_submissionItem, _submissionId) &&
                 GetTag(_submissionItem) == LightsaberWorkbenchService.WeaponSubmissionTokenTag);
        }

        public Action OnClickConstruct() => () =>
        {
            if (_isConstructing)
                return;

            var error = LightsaberWorkbench.ValidateAccess(Player);
            if (!string.IsNullOrWhiteSpace(error))
            {
                StatusText = error;
                StatusColor = GuiColor.Red;
                return;
            }

            var weaponName = _weaponType == BaseItem.Saberstaff ? "saberstaff" : "lightsaber";
            var consumed = _submissionItem == OBJECT_INVALID
                ? "The Kyber Token and socketed enhancements will be consumed."
                : "The Kyber Token, socketed enhancements, and Weapon Submission Token will be consumed.";
            // Name the parts that will be built so the player confirms the exact blade and hilt.
            ShowModal($"Construct this {weaponName} ({SelectedTop.Name} top, {SelectedBottom.Name})? {consumed}", () =>
            {
                _isConstructing = true;
                try { ConstructSaber(); }
                finally { _isConstructing = false; }
            });
        };

        private void ConstructSaber()
        {
            if (!TryResolveLight(out var lightColor, out var lightBrightness))
                return;

            if (!HasConstructionInputs())
                return;

            var bottom = SelectedBottom;
            var top = SelectedTop;
            var topValue = LightsaberWorkbench.GetTopValue(top, _weaponType, bottom.IsCurved);
            if (topValue <= -1)
            {
                StatusText = "That blade color is not available for the selected hilt.";
                StatusColor = GuiColor.Red;
                return;
            }

            if (!TryAssembleWeapon(bottom, topValue, out var item))
                return;

            ApplyEnhancementsAndSubmission(item);

            ApplyBladeLight(item, lightColor, lightBrightness);
            var lightRange = lightBrightness == LightBrightness.Dim ? "Dim (5m)" : "Low (10m)";
            var description = GetDescription(item);
            SetDescription(item, $"{description}\n\nLight Color: {lightColor}\nLight Range: {lightRange}");

            Currency.TakeCurrency(Player, CurrencyType.KyberToken, 1);
            SendMessageToPC(Player, $"You spend a Kyber Token constructing your {GetName(item)}. Total Kyber Tokens: {Currency.GetCurrency(Player, CurrencyType.KyberToken)}");

            var playerId = GetObjectUUID(Player);
            Log.Write(LogGroup.Crafting, $"{GetName(Player)} ({playerId}) constructed '{GetName(item)}' (bottom: {bottom.Name}, top: {top.Name}) at a lightsaber workbench.");
            FloatingTextStringOnCreature($"You have constructed your {GetName(item)}!", Player, false);

            Gui.TogglePlayerWindow(Player, GuiWindowType.LightsaberWorkbench);
        }

        /// <summary>
        /// Reads the selected light color and brightness. False, with the reason in the status text, when either is not valid.
        /// </summary>
        private bool TryResolveLight(out LightColor lightColor, out LightBrightness lightBrightness)
        {
            lightColor = default;
            lightBrightness = default;

            // "Match Blade" resolves to the blade's catalog color now; the crafted item stores the concrete color.
            var resolvedLightColor = LightsaberWorkbench.ResolveLightColor(SelectedTop, SelectedLightColor);
            if (!Enum.IsDefined(typeof(LightColor), resolvedLightColor))
            {
                StatusText = "Select a valid light color.";
                StatusColor = GuiColor.Red;
                return false;
            }

            if (SelectedLightBrightnessIndex != 0 &&
                SelectedLightBrightnessIndex != 1)
            {
                StatusText = "Select Dim (5m) or Low (10m) lighting.";
                StatusColor = GuiColor.Red;
                return false;
            }

            lightColor = (LightColor)resolvedLightColor;
            lightBrightness = SelectedLightBrightnessIndex == 0
                ? LightBrightness.Dim
                : LightBrightness.Low;
            return true;
        }

        /// <summary>
        /// Checks the selected inputs and the Kyber Token are still there. False, with the reason in the status text, when not.
        /// </summary>
        private bool HasConstructionInputs()
        {
            if (!ValidateSelectedInputs())
            {
                StatusText = "A selected input is no longer available. Reselect your inputs and try again.";
                StatusColor = GuiColor.Red;
                return false;
            }

            if (Currency.GetCurrency(Player, CurrencyType.KyberToken) < 1)
            {
                StatusText = "You need a Kyber Token to construct this weapon.";
                StatusColor = GuiColor.Red;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Builds the weapon in the temporary storage, checks its appearance and hands it to the player. False, with the reason
        /// in the status text, when any step fails.
        /// </summary>
        private bool TryAssembleWeapon(SaberHiltPart bottom, int topValue, out uint item)
        {
            item = OBJECT_INVALID;

            var resref = _weaponType == BaseItem.Saberstaff
                ? LightsaberWorkbenchService.SaberstaffResref
                : LightsaberWorkbenchService.LightsaberResref;

            // Assemble and verify the appearance before handing the weapon to the player.
            var storage = GetObjectByTag("TEMP_ITEM_STORAGE");
            if (!GetIsObjectValid(storage))
            {
                StatusText = "The workbench is missing its assembly module. Please notify staff.";
                StatusColor = GuiColor.Red;
                return false;
            }

            item = CreateItemOnObject(resref, storage);
            item = ModifyWeaponPart(item, AppearanceWeapon.Bottom, bottom.PartValue);
            item = ModifyWeaponPart(item, AppearanceWeapon.Middle, LightsaberWorkbenchService.MiddlePartValue);
            item = ModifyWeaponPart(item, AppearanceWeapon.Top, topValue);

            if (!GetIsObjectValid(item))
            {
                StatusText = "Something went wrong constructing that weapon. Your Kyber Token was not consumed.";
                StatusColor = GuiColor.Red;
                return false;
            }

            SetLocalBool(item, ItemService.PlayerProducedItemVariable, true);

            // Hand the weapon to the player BEFORE its properties are edited. Merging two
            // enhancements of the same stat removes the pre-merge property, and that
            // removal is not committed to the item's underlying property list right away:
            // GetFirstItemProperty already skips it, but a CopyItem taken later in the same
            // execution still snapshots it, resurrecting the pre-merge value alongside the
            // merged one. That is what put a stray "Accuracy Bonus: +5" next to the merged
            // "+10" when two accuracy kits were socketed - one kit never removed anything,
            // so it copied clean, which is why only the two-kit case was affected.
            //
            // Nothing may copy the weapon after its item properties have been edited.
            var finishedItem = CopyItem(item, Player, true);
            DestroyObject(item);
            item = finishedItem;

            if (!GetIsObjectValid(item) || GetItemPossessor(item) != Player)
            {
                if (GetIsObjectValid(item))
                    DestroyObject(item);
                StatusText = "Your inventory cannot receive the weapon. Your inputs and Kyber Token were not consumed.";
                StatusColor = GuiColor.Red;
                return false;
            }

            return true;
        }

        /// <summary>
        /// Puts the socketed enhancements and the Weapon Submission Token's crafted stats on the weapon and uses them up.
        /// </summary>
        private void ApplyEnhancementsAndSubmission(uint item)
        {
            foreach (var property in _enhancementProperties.SelectMany(x => x))
            {
                CraftEnhancementProperty.ApplyCraftedItemProperty(item, property);
            }

            // Transfer the Weapon Submission Token's crafted stats onto the saber through
            // the same merge the enhancement slots use, so a token behaves like socketing
            // its kits directly: DMG adds to the saber's tier DMG, and an elemental
            // damage type carries over. The token blueprint carries no DMG of its own,
            // so every DMG point on it came from a crafted enhancement. The blueprint's
            // dagger delay, skill requirement, and anti-equip perk lock stay behind, as
            // does a Physical damage type that must not displace an elemental type an
            // enhancement slot applied.
            if (_submissionItem != OBJECT_INVALID)
            {
                var submissionToken = _submissionItem;
                if (GetIsObjectValid(submissionToken))
                {
                    for (var ip = GetFirstItemProperty(submissionToken); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(submissionToken))
                    {
                        if (!LightsaberWorkbench.ShouldTransferSubmissionProperty(GetItemPropertyType(ip), GetItemPropertySubType(ip)))
                            continue;

                        CraftEnhancementProperty.ApplyCraftedItemProperty(item, ip);
                    }

                    ItemInventory.ReduceItemStack(submissionToken, 1);
                }

                _submissionItem = OBJECT_INVALID;
                _submissionId = string.Empty;
            }

            for (var slot = 0; slot < EnhancementSlotCount; slot++)
            {
                if (_enhancementItems[slot] != OBJECT_INVALID)
                    ItemInventory.ReduceItemStack(_enhancementItems[slot], 1);
                ReturnEnhancement(slot);
            }
        }

        private static void ApplyBladeLight(uint item, LightColor lightColor, LightBrightness lightBrightness)
        {
            // The output blueprints carry a neutral white fallback light. Replace it
            // with the UI-selected color after all enhancement/token properties are applied.
            // Scan first because removing properties while iterating skips entries.
            var existingLights = new List<ItemProperty>();
            for (var ip = GetFirstItemProperty(item); GetIsItemPropertyValid(ip); ip = GetNextItemProperty(item))
            {
                if (GetItemPropertyType(ip) == ItemPropertyType.Light)
                    existingLights.Add(ip);
            }

            foreach (var light in existingLights)
            {
                RemoveItemProperty(item, light);
            }

            var bladeLight = ItemPropertyLight(lightBrightness, lightColor);
            AddItemProperty(DurationType.Permanent, bladeLight, item);
        }

        private static uint ModifyWeaponPart(uint item, AppearanceWeapon partSlot, int partValue)
        {
            if (!GetIsObjectValid(item))
                return OBJECT_INVALID;

            var modelId = partValue / 10;
            var colorId = partValue % 10;
            // Set custom weapon parts directly, as the Appearance Editor does.
            // CopyItemAndModify can reject custom models and leave the template's
            // model behind even though changing its color succeeded.
            ItemPlugin.SetItemAppearance(item, ItemAppearanceType.WeaponModel, (int)partSlot, modelId);
            ItemPlugin.SetItemAppearance(item, ItemAppearanceType.WeaponColor, (int)partSlot, colorId);
            if (GetItemAppearance(item, ItemAppearanceType.WeaponModel, (int)partSlot) != modelId ||
                GetItemAppearance(item, ItemAppearanceType.WeaponColor, (int)partSlot) != colorId)
            {
                Log.Write(LogGroup.Crafting, $"Workbench could not apply {partSlot} appearance {partValue}.");
                DestroyObject(item);
                return OBJECT_INVALID;
            }

            return item;
        }

        public override Action OnWindowClosed() => () =>
        {
            for (var slot = 0; slot < EnhancementSlotCount; slot++)
            {
                ReturnEnhancement(slot);
            }

            ReturnSubmissionToken();
        };
    }
}
