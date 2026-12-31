using System;
using System.Globalization;
using SWLOR.Game.Server.Feature.AppearanceDefinition.AppearancePreview;
using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;

public partial class AppearanceEditorViewModel
{
    public const string ShoulderColorsPartial = "APPEARANCE_SHOULDER_COLORS";
    public const string ShoulderAdjustPartial = "APPEARANCE_SHOULDER_ADJUST";
    private const int ShoulderColorsTabId = 6;
    private const int ShoulderAdjustTabId = 7;
    private static readonly GuiToggleGroupSync ShoulderTools = new(ShoulderColorsTabId, ShoulderAdjustTabId);
    private int _selectedShoulderTool;
    private int _activeEditorPanel = AppearanceTabId;

    private static int ArmorPanelId(bool shoulder, int tool) =>
        !shoulder ? EquipmentTabId : tool == 1 ? ShoulderAdjustTabId : ShoulderColorsTabId;

    private (uint Item, AppearanceArmor Side, int Style)? _shoulderSelection;
    private int _shoulderGeneration;
    private int _pendingShoulderAxes;

    public bool CanAdjustShoulder { get => Get<bool>(); private set => Set(value); }
    public bool CanMirrorShoulder { get => Get<bool>(); private set => Set(value); }
    public string ShoulderMirrorLabel { get => Get<string>(); private set => Set(value); }
    public string ShoulderStatus { get => Get<string>(); private set => Set(value); }

    public int ShoulderToolToggleValue
    {
        get => Get<int>();
        set
        {
            Set(value);
            ShoulderTools.HandleClientChange(value, SelectShoulderTool);
        }
    }

    private void SelectShoulderTool(int tabId)
    {
        if (!_shoulderSelection.HasValue || tabId == _activeEditorPanel)
            return;
        if (tabId == ShoulderColorsTabId)
            CommitShoulderInput();
        else
        {
            FlushPendingPickerColor();
            CommitCustomTintComponents();
        }
        _selectedShoulderTool = ShoulderTools.LocalIndexFor(tabId);
        RefreshShoulderControls(force: true);
    }

    public string ShoulderValue0 { get => Get<string>(); set => SetShoulderText(value, 0); }
    public string ShoulderValue1 { get => Get<string>(); set => SetShoulderText(value, 1); }
    public string ShoulderValue2 { get => Get<string>(); set => SetShoulderText(value, 2); }
    public string ShoulderValue3 { get => Get<string>(); set => SetShoulderText(value, 3); }
    public string ShoulderValue4 { get => Get<string>(); set => SetShoulderText(value, 4); }
    public string ShoulderValue5 { get => Get<string>(); set => SetShoulderText(value, 5); }
    public string ShoulderValue6 { get => Get<string>(); set => SetShoulderText(value, 6); }
    public string ShoulderValue7 { get => Get<string>(); set => SetShoulderText(value, 7); }
    public string ShoulderValue8 { get => Get<string>(); set => SetShoulderText(value, 8); }
    public string ShoulderValue9 { get => Get<string>(); set => SetShoulderText(value, 9); }

    private void InitializeShoulderControls()
    {
        _shoulderSelection = null;
        _pendingShoulderAxes = 0;
        _shoulderGeneration++;
        _activeEditorPanel = AppearanceTabId;
        CanAdjustShoulder = false;
        CanMirrorShoulder = false;
        ShoulderMirrorLabel = string.Empty;
        ShoulderStatus = string.Empty;
        _selectedShoulderTool = 0;
        Set(_selectedShoulderTool, nameof(ShoulderToolToggleValue));
        PublishShoulderValues(ShoulderFit.Neutral, initializing: true);
        WatchOnClient(m => m.ShoulderToolToggleValue);
        WatchOnClient(m => m.ShoulderValue0);
        WatchOnClient(m => m.ShoulderValue1);
        WatchOnClient(m => m.ShoulderValue2);
        WatchOnClient(m => m.ShoulderValue3);
        WatchOnClient(m => m.ShoulderValue4);
        WatchOnClient(m => m.ShoulderValue5);
        WatchOnClient(m => m.ShoulderValue6);
        WatchOnClient(m => m.ShoulderValue7);
        WatchOnClient(m => m.ShoulderValue8);
        WatchOnClient(m => m.ShoulderValue9);
    }

    private (uint Item, AppearanceArmor Side, int Style)? CurrentShoulder()
    {
        if (!IsEquipmentSelected || SelectedItemTypeIndex != 0 ||
            !HasItemEquipped || _selectedSlot is not (AppearanceEditorSlot.LeftShoulder or AppearanceEditorSlot.RightShoulder))
            return null;
        var item = GetItem();
        // Keep the ordinary armor color editor available on unsupported bodies.
        if (!GetIsObjectValid(item) || !ShoulderAdjustments.SupportsBody(_target)) return null;
        var side = AppearancePreview.ToArmorPart(_selectedSlot);
        return (item, side, GetItemAppearance(item, ItemAppearanceType.ArmorModel, (int)side));
    }

    private static AppearanceArmor OppositeShoulder(AppearanceArmor side) =>
        side == AppearanceArmor.LeftShoulder ? AppearanceArmor.RightShoulder : AppearanceArmor.LeftShoulder;

    private void RefreshShoulderControls(bool force = false)
    {
        var selection = CurrentShoulder();
        // Preserve the current controls and scroll position while the panel stays the same.
        if (IsEquipmentSelected && SelectedItemTypeIndex == 0 &&
            _activeEditorPanel is EquipmentTabId or ShoulderColorsTabId or ShoulderAdjustTabId &&
            _activeEditorPanel != ArmorPanelId(selection.HasValue, _selectedShoulderTool))
        {
            LoadItemTypeEditor();
            return;
        }
        if (!force && selection == _shoulderSelection) return;
        _shoulderGeneration++;
        _pendingShoulderAxes = 0;
        _shoulderSelection = selection;
        if (selection is not { } selected)
        {
            CanAdjustShoulder = CanMirrorShoulder = false;
            return;
        }

        SetIfChanged(nameof(ShoulderToolToggleValue), _selectedShoulderTool);
        var side = selected.Side;
        var left = side == AppearanceArmor.LeftShoulder;
        CanAdjustShoulder = ShoulderAdjustments.Supports(_target, side);
        CanMirrorShoulder = CanAdjustShoulder && ShoulderAdjustments.Supports(_target, OppositeShoulder(side));
        ShoulderMirrorLabel = left ? "Mirror fit to right shoulder" : "Mirror fit to left shoulder";
        ShoulderStatus = CanAdjustShoulder ? (left ? "Left shoulder" : "Right shoulder")
            : selected.Style <= 2 ? "Choose a shoulder piece to adjust." : "No shoulder model for this body.";
        PublishShoulderValues(CanAdjustShoulder ? ShoulderAdjustments.Get(_target, side) : ShoulderFit.Neutral);
    }

    private bool TryGetShoulder(out AppearanceArmor side)
    {
        side = AppearanceArmor.Invalid;
        if (_activeEditorPanel != ShoulderAdjustTabId || !CanAdjustShoulder || _shoulderSelection is not { } selected ||
            CurrentShoulder() != selected || !ShoulderAdjustments.Supports(_target, selected.Side))
            return false;
        side = selected.Side;
        return true;
    }

    private void PublishShoulderValues(ShoulderFit fit, bool initializing = false, float[] entered = null)
    {
        var values = fit.Values();
        for (var axis = 0; axis < values.Length; axis++)
        {
            // Do not replace valid input as the player types. Echo only corrections to a bounded value.
            if (entered != null && MathF.Abs(values[axis] - entered[axis]) < 0.0001f) continue;
            var name = "ShoulderValue" + axis;
            if (!initializing) NuiSetBindWatch(Player, WindowToken, name, false);
            try
            {
                Set(values[axis].ToString(axis is >= 4 and <= 6 ? "0.###" : "0.00##", CultureInfo.InvariantCulture), name);
            }
            finally
            {
                if (!initializing) NuiSetBindWatch(Player, WindowToken, name, true);
            }
        }
    }

    private void SetShoulderText(string text, int axis)
    {
        if (!TryGetShoulder(out _)) return;
        Set(text, "ShoulderValue" + axis);
        _pendingShoulderAxes |= 1 << axis;
        var generation = ++_shoulderGeneration;
        var token = WindowToken;
        DelayCommand(0.4f, () =>
        {
            if (generation == _shoulderGeneration && token == WindowToken && Gui.IsWindowOpen(Player, WindowType))
                CommitShoulderInput();
        });
    }

    private bool CommitShoulderInput()
    {
        if (_pendingShoulderAxes == 0) return true;
        if (!TryGetShoulder(out var side)) return false;
        var fit = ShoulderAdjustments.Get(_target, side);
        var entered = fit.Values();
        for (var axis = 0; axis < entered.Length; axis++)
        {
            if ((_pendingShoulderAxes & (1 << axis)) == 0) continue;
            if (!float.TryParse(Get<string>("ShoulderValue" + axis), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var input) || !float.IsFinite(input))
            {
                ShoulderStatus = "Enter a valid number.";
                return false;
            }
            entered[axis] = input;
            fit = ShoulderAdjustments.SetAdjustment(fit, axis, input);
        }
        _pendingShoulderAxes = 0;
        _shoulderGeneration++;
        ShoulderAdjustments.Set(_target, side, fit);
        PublishShoulderValues(fit, entered: entered);
        ShoulderStatus = side == AppearanceArmor.LeftShoulder ? "Left shoulder" : "Right shoulder";
        return true;
    }

    public Action OnShoulderAdjust(int axis, int direction, bool largeStep) => () =>
    {
        if (axis is < 0 or > 9 || direction is not (-1 or 1) ||
            !TryGetShoulder(out var side) || !CommitShoulderInput()) return;
        var fit = ShoulderAdjustments.AdjustSetting(ShoulderAdjustments.Get(_target, side), axis, direction, largeStep);
        ShoulderAdjustments.Set(_target, side, fit);
        RefreshShoulderControls(force: true);
    };

    public Action OnShoulderReset() => () =>
    {
        if (!TryGetShoulder(out var side)) return;
        ShoulderAdjustments.Reset(_target, side);
        RefreshShoulderControls(force: true);
    };

    public Action OnShoulderMirror() => () =>
    {
        if (!TryGetShoulder(out var side) || !ShoulderAdjustments.Supports(_target, OppositeShoulder(side)) ||
            !CommitShoulderInput()) return;
        ShoulderAdjustments.Mirror(_target, side);
        ShoulderStatus = side == AppearanceArmor.LeftShoulder ? "Fit mirrored to right shoulder." : "Fit mirrored to left shoulder.";
    };
}
