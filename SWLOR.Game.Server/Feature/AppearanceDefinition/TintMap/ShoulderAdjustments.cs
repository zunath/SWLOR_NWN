using System.Globalization;
using System.Linq;
using AppearanceType = SWLOR.NWN.API.NWScript.Enum.AppearanceType;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum.Item;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using PhenoType = SWLOR.NWN.API.NWScript.Enum.PhenoType;

namespace SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;

/// <summary>Shoulder adjustments travel with the armor. Each side remembers its fit for each style.</summary>
public static class ShoulderAdjustments
{
    private static readonly AppearanceArmor[] Sides = { AppearanceArmor.LeftShoulder, AppearanceArmor.RightShoulder };
    // Outfit snapshots also carry inactive styles, keyed by authored IDs.
    private static readonly int[] Styles = ArmorAppearanceCatalog.Definitions.Values
        .SelectMany(definition => definition.Shoulder).Where(style => style > 2).Distinct().OrderBy(style => style).ToArray();
    private static readonly bool UseSideWideOverrides =
        bool.TryParse(Environment.GetEnvironmentVariable("NWNX_TWEAKS_MATERIAL_NAME_NULL_IS_ALL"), out var enabled) && enabled;

    private static string Key(AppearanceArmor side, int style) =>
        $"SW_SHO_{(side == AppearanceArmor.LeftShoulder ? 'L' : 'R')}_{style:D3}";

    internal static bool IsAdjustable(AppearanceType appearance, AppearanceArmor side, int style) =>
        style > 2 && side is (AppearanceArmor.LeftShoulder or AppearanceArmor.RightShoulder) &&
        ArmorAppearanceCatalog.Definitions.TryGetValue(appearance, out var definition) &&
        ArmorAppearanceCatalog.GetStyles(definition, side).Contains(style);

    // SWLOR's Large body is phenotype 2 (Big in NWScript), even under a robe.
    internal static bool SupportsBasePhenotype(int basePhenotype) => basePhenotype != (int)PhenoType.Big;

    internal static bool SupportsBody(uint creature) =>
        SupportsBasePhenotype(RobeModelRenderer.GetBasePhenotype(creature));

    private static bool TryResolve(uint creature, uint armor, AppearanceArmor side, out int style)
    {
        style = 0;
        if (side is not (AppearanceArmor.LeftShoulder or AppearanceArmor.RightShoulder) || !GetIsObjectValid(armor))
            return false;
        style = GetItemAppearance(armor, ItemAppearanceType.ArmorModel, (int)side);
        return IsAdjustable(GetAppearanceType(creature), side, style) && SupportsBody(creature);
    }

    private static string ResolveModel(uint creature, AppearanceArmor side, int style) =>
        ArmorPartAppearance.ResolveModel(NeckAppearance.GetBodyModel(creature, true), side, style,
            phenotype => int.TryParse(Get2DAString("phenotype", "DefaultPhenoType", phenotype), out var fallback) ? fallback : 0,
            ModelResource.Exists);

    public static bool Supports(uint creature, AppearanceArmor side) =>
        TryResolve(creature, GetItemInSlot(InventorySlot.Chest, creature), side, out var style) &&
        ResolveModel(creature, side, style).Length != 0;

    public static ShoulderFit Get(uint creature, AppearanceArmor side)
    {
        var armor = GetItemInSlot(InventorySlot.Chest, creature);
        return TryResolve(creature, armor, side, out var style)
            ? Decode(GetLocalString(armor, Key(side, style)))
            : ShoulderFit.Neutral;
    }

    public static void Set(uint creature, AppearanceArmor side, ShoulderFit value)
    {
        var armor = GetItemInSlot(InventorySlot.Chest, creature);
        if (!TryResolve(creature, armor, side, out var style)) return;
        var model = ResolveModel(creature, side, style);
        if (model.Length == 0) return;

        var fit = Normalize(value);
        Store(armor, Key(side, style), Encode(fit));
        ApplyFit(creature, side, style, model, fit);
        Droid.UpdateEquippedItemSnapshot(creature, armor);
    }

    public static void Reset(uint creature, AppearanceArmor side) => Set(creature, side, ShoulderFit.Neutral);

    public static void Mirror(uint creature, AppearanceArmor sourceSide)
    {
        if (!Supports(creature, sourceSide)) return;
        var other = sourceSide == AppearanceArmor.LeftShoulder ? AppearanceArmor.RightShoulder : AppearanceArmor.LeftShoulder;
        Set(creature, other, Reflected(Get(creature, sourceSide)));
    }

    private static float Angle(float value) =>
        !float.IsFinite(value) ? 0 : value < 0 || value >= 360 ? ((value % 360f) + 360f) % 360f : value;

    private static float Scale(float value) => float.IsFinite(value) ? Math.Clamp(value, .1f, 5f) : 1f;
    private static float Position(float value) => float.IsFinite(value) ? Math.Clamp(value, -5f, 5f) : 0f;

    private static ShoulderFit Normalize(ShoulderFit value) => new(
        Scale(value.Scale), Position(value.X), Position(value.Y), Position(value.Z),
        Angle(value.Pitch), Angle(value.Roll), Angle(value.Yaw),
        Scale(value.ScaleX), Scale(value.ScaleY), Scale(value.ScaleZ));

    internal static ShoulderFit SetAdjustment(ShoulderFit fit, int axis, float number)
    {
        if (!float.IsFinite(number)) return fit;
        return axis switch
        {
            0 => fit with { Scale = Scale(number) },
            1 => fit with { X = Position(number) },
            2 => fit with { Y = Position(number) },
            3 => fit with { Z = Position(number) },
            4 => fit with { Pitch = Angle(number) },
            5 => fit with { Roll = Angle(number) },
            6 => fit with { Yaw = Angle(number) },
            7 => fit with { ScaleX = Scale(number) },
            8 => fit with { ScaleY = Scale(number) },
            9 => fit with { ScaleZ = Scale(number) },
            _ => fit
        };
    }

    internal static ShoulderFit AdjustSetting(ShoulderFit fit, int axis, int direction, bool largeStep)
    {
        if (axis is < 0 or > 9 || direction is not (-1 or 1)) return fit;
        var amount = axis is >= 4 and <= 6 ? (largeStep ? 10f : 1f) : (largeStep ? .1f : .01f);
        return SetAdjustment(fit, axis, fit.Values()[axis] + direction * amount);
    }

    // Reflect across the wearer's YZ plane. Rz * Ry * Rx reverses yaw and roll.
    internal static ShoulderFit Reflected(ShoulderFit source) => source with
    {
        X = -source.X, Roll = Angle(-source.Roll), Yaw = Angle(-source.Yaw)
    };

    internal static string Encode(ShoulderFit fit)
    {
        if (fit == ShoulderFit.Neutral) return string.Empty;
        return FormattableString.Invariant($"{fit.Scale:R},{fit.X:R},{fit.Y:R},{fit.Z:R},{fit.Pitch:R},{fit.Roll:R},{fit.Yaw:R},{fit.ScaleX:R},{fit.ScaleY:R},{fit.ScaleZ:R}");
    }

    internal static ShoulderFit Decode(string saved)
    {
        if (string.IsNullOrEmpty(saved)) return ShoulderFit.Neutral;
        var fields = saved.Split(',');
        if (fields.Length != 10) return ShoulderFit.Neutral;
        Span<float> values = stackalloc float[10];
        for (var i = 0; i < fields.Length; i++)
            if (!float.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) ||
                !float.IsFinite(values[i]))
                return ShoulderFit.Neutral;
        return Normalize(new ShoulderFit(values[0], values[1], values[2], values[3], values[4],
            values[5], values[6], values[7], values[8], values[9]));
    }

    private static void Store(uint armor, string key, string saved)
    {
        if (string.IsNullOrEmpty(saved)) DeleteLocalString(armor, key);
        else SetLocalString(armor, key, saved);
    }

    internal static void ReplaceFromOutfit(uint template, uint armor) =>
        ReplaceSavedFits(key => GetLocalString(template, key), (key, saved) => Store(armor, key, saved));

    internal static void ReplaceSavedFits(Func<string, string> read, Action<string, string> write)
    {
        // Also clear values absent from older outfits, including inactive styles.
        foreach (var side in Sides)
        foreach (var style in Styles)
        {
            var key = Key(side, style);
            write(key, read(key));
        }
    }

    internal static void Apply(uint creature, bool resetShaderOverrides)
    {
        var armor = GetItemInSlot(InventorySlot.Chest, creature);
        foreach (var side in Sides)
        {
            if (!TryResolve(creature, armor, side, out var style)) continue;
            var saved = GetLocalString(armor, Key(side, style));
            // Incremental refreshes need identity values when a previous fit was cleared.
            if (resetShaderOverrides && string.IsNullOrEmpty(saved)) continue;
            var model = ResolveModel(creature, side, style);
            if (model.Length != 0) ApplyFit(creature, side, style, model, Decode(saved));
        }
    }

    private static void ApplyFit(uint creature, AppearanceArmor side, int style, string model, ShoulderFit fit)
    {
        var left = side == AppearanceArmor.LeftShoulder;
        var prefix = left ? "swShL" : "swShR";
        var move = ShoulderPivot.ShaderTranslation(model, fit);
        void Write(string material)
        {
            // Parameter-scoped resets can also drop dyes on modular creatures.
            SetMaterialShaderUniformVec4(creature, material, prefix + "Move", move.X, move.Y, move.Z, fit.Scale);
            SetMaterialShaderUniformVec4(creature, material, prefix + "Rotate", fit.Pitch, fit.Roll, fit.Yaw);
            SetMaterialShaderUniformVec4(creature, material, prefix + "Scale", fit.ScaleX, fit.ScaleY, fit.ScaleZ);
        }

        if (UseSideWideOverrides)
        {
            Write(string.Empty);
            return;
        }

        foreach (var material in TintMapMaterialRegistry.GetMaterials(model))
            Write(material.Resref);
        if (style == 19) Write(left ? "sw_sh_l_teeth" : "sw_sh_r_teeth");
    }
}
