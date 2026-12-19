using System;
using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;

/// <summary>
/// Keeps a held lightsaber or saberstaff hilt at its authored size so its blade meets it at every body height.
/// The blades are particle emitters, which the client draws at their authored size and offset from the hand
/// whatever the wielder's or the item's scale; only the hilt mesh follows those scales. On a short body the
/// hilt therefore ends below its blade, and on a tall one it runs up into the blade. The item's own scale
/// cancels the wielder's (and any scale set on the item itself), so the hilt renders at 1.0 like the blade.
/// </summary>
public static class SaberScaleFit
{
    private const string FittedVariable = "SABER_SCALE_FIT";
    private const float Tolerance = .0001f;

    [NWNEventHandler(ScriptName.OnModuleEnter)]
    public static void OnModuleEnter() => Apply(GetEnteringObject());

    [NWNEventHandler(ScriptName.OnModuleEquip)]
    public static void OnModuleEquip() => Apply(GetPCItemLastEquippedBy());

    [NWNEventHandler(ScriptName.OnItemEquipValidateAfter)]
    public static void OnItemEquipValidateAfter() => Apply(OBJECT_SELF);

    [NWNEventHandler(ScriptName.OnItemUnequipAfter)]
    public static void OnItemUnequipAfter() => Release(StringToObject(EventsPlugin.GetEventData("ITEM")));

    [NWNEventHandler(ScriptName.OnModuleUnacquire)]
    public static void OnModuleUnacquire() => Release(GetModuleItemLost());

    /// <summary>Refits after the wielder's height or a held saber's scale changes.</summary>
    [NWNEventHandler(ScriptName.OnObjectScaled)]
    public static void OnObjectScaled()
    {
        var scaled = OBJECT_SELF;
        Apply(GetObjectType(scaled) == ObjectType.Item ? GetItemPossessor(scaled) : scaled);
    }

    public static bool IsSaber(BaseItem type) => type is BaseItem.Lightsaber or BaseItem.Saberstaff;

    /// <summary>The item scale that shows a held hilt at its authored size on a wielder of this scale.</summary>
    public static float GetFitScale(float wielderScale) =>
        wielderScale > 0f && float.IsFinite(wielderScale) ? 1f / wielderScale : 1f;

    /// <summary>Fits the sabers the creature holds now to its current scale.</summary>
    public static void Apply(uint creature)
    {
        if (!GetIsObjectValid(creature) || GetObjectType(creature) != ObjectType.Creature)
            return;
        var scale = GetFitScale(GetObjectVisualTransform(creature, ObjectVisualTransform.Scale));
        Fit(GetItemInSlot(InventorySlot.RightHand, creature), scale);
        Fit(GetItemInSlot(InventorySlot.LeftHand, creature), scale);
    }

    private static void Fit(uint item, float scale)
    {
        if (!GetIsObjectValid(item) || !IsSaber(GetBaseItemType(item)))
            return;
        SetScale(item, scale);
        SetLocalInt(item, FittedVariable, 1);
    }

    /// <summary>A saber out of hand returns to its authored size; its blade sits there too.</summary>
    private static void Release(uint item)
    {
        if (!GetIsObjectValid(item) || GetLocalInt(item, FittedVariable) == 0)
            return;
        DeleteLocalInt(item, FittedVariable);
        SetScale(item, 1f);
    }

    private static void SetScale(uint item, float scale)
    {
        if (Math.Abs(GetObjectVisualTransform(item, ObjectVisualTransform.Scale) - scale) > Tolerance)
            SetObjectVisualTransform(item, ObjectVisualTransform.Scale, scale);
    }
}
