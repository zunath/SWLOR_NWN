using System.Collections.Generic;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service.AnimationService;

/// <summary>Connects catalog motions to exact feat ranks without changing ability mechanics.</summary>
public static class AbilityAnimationBinding
{
    /// <summary>Fastest playback of a release-paced clip, so a shortened or instant cast stays readable.</summary>
    public const float MaxReleasePlaybackSpeed = 2f;

    /// <summary>
    /// Opt-in cast gestures finish before combat resumes; an instant cast has no windup.
    /// A release-paced gesture instead reaches its release pose when the cast (less any release lead) ends.
    /// </summary>
    public static float? ImmediateDuration(AbilityDetail ability, float castWindow)
    {
        if (!ability.FitsAuthoredAnimationToCastWindow) return null;
        var window = float.IsFinite(castWindow) ? Math.Max(0f, castWindow) : 0f;
        if (ability.AuthoredAnimationReleaseSeconds is not { } release)
            return Math.Min(ability.AuthoredAnimation.Duration, window);
        if (ability.CastReleaseAction != null)
        {
            // The release action takes over from this windup, so without time to wind up only the release plays.
            window -= ability.CastReleaseLeadSeconds;
            if (window <= 0f) return 0f;
        }
        return Math.Max(ability.AuthoredAnimation.Duration * window / release,
            ability.AuthoredAnimation.Duration / MaxReleasePlaybackSpeed);
    }

    public static AnimationClip ActivationClip(AbilityDetail ability, bool isPlayer, float? animationWindow = null, bool equipmentCompatible = true) =>
        !equipmentCompatible || ability.HasGeneratedAnimationBinding && (!isPlayer || !ability.UsesImmediateAuthoredAnimation && animationWindow.HasValue &&
            (ability.AuthoredAnimation == null || ability.AuthoredAnimation.Duration > animationWindow.Value))
            ? null : ability.AuthoredAnimation;

    public static AnimationClip ImpactClip(AbilityDetail ability, bool isPlayer, bool equipmentCompatible = true) =>
        isPlayer && equipmentCompatible ? ability?.AuthoredImpactAnimation : null;

    /// <summary>The native rifle attack (<c>xbowshot</c>, one second in <c>a_ba</c>), fired by a rifle holding a pistol shot.</summary>
    public static readonly AnimationClip RifleShot = new("xbowshot", 1f);

    /// <summary>
    /// A player's pistol shot whose authored clip does not fit the hands plays the held weapon's own motion instead of
    /// the native Point Pistol pose, which points a sword straight up and holds a rifle one-handed.
    /// </summary>
    public static PistolShotFallback ShotFallback(AbilityDetail ability, bool isPlayer, bool equipmentCompatible, AnimationWeaponHold hold) =>
        !isPlayer || equipmentCompatible || ability?.AuthoredImpactAnimation == null ||
        ability.AnimationEquipmentRequirement is not (AnimationEquipmentRequirement.Pistol or AnimationEquipmentRequirement.PistolWithOffHand)
            ? PistolShotFallback.None
            : hold == AnimationWeaponHold.Rifle ? PistolShotFallback.RifleShot : PistolShotFallback.CastGesture;

    public static AnimationClip QueuedClip(AbilityDetail ability, bool isPlayer, bool equipmentCompatible = true) =>
        !equipmentCompatible || ability.HasGeneratedAnimationBinding && !isPlayer ? null : ability.QueuedAttackAnimation;

    public static Animation ActivationType(AbilityDetail ability, bool isPlayer, float? animationWindow = null, bool equipmentCompatible = true) =>
        !equipmentCompatible && !ability.HasGeneratedAnimationBinding && ability.AuthoredAnimation != null
            ? Animation.Invalid
            : ability.HasGeneratedAnimationBinding && ActivationClip(ability, isPlayer, animationWindow, equipmentCompatible) == null
                ? IncompatibleGestureFallback(ability, isPlayer, equipmentCompatible) : ability.AnimationType;

    private static Animation IncompatibleGestureFallback(AbilityDetail ability, bool isPlayer, bool equipmentCompatible) =>
        isPlayer && !equipmentCompatible && UsesGestureFallback(ability) ? Animation.CastOutAnimation : ability.NativeAnimationType;

    // A skipped grip-gated gesture with no native animation would otherwise play nothing.
    public static bool UsesGestureFallback(AbilityDetail ability) =>
        ability.UsesImmediateAuthoredAnimation && ability.HasGeneratedAnimationBinding && ability.NativeAnimationType == Animation.Invalid;

    // Gameplay callers resolve equipment before installing a gesture or queued swing replacement.
    public static AnimationClip ActivationClip(AbilityDetail ability, uint creature, float? animationWindow = null) =>
        ActivationClip(ability, GetIsPC(creature), animationWindow, IsEquipmentCompatible(ability, creature));

    public static AnimationClip ImpactClip(AbilityDetail ability, uint creature) =>
        ImpactClip(ability, GetIsPC(creature), IsEquipmentCompatible(ability, creature));

    public static PistolShotFallback ShotFallback(AbilityDetail ability, uint creature) =>
        ShotFallback(ability, GetIsPC(creature), IsEquipmentCompatible(ability, creature), AbilityAnimationEquipment.ReadHold(creature));

    public static AnimationClip QueuedClip(AbilityDetail ability, uint creature) =>
        QueuedClip(ability, GetIsPC(creature), IsEquipmentCompatible(ability, creature));

    public static Animation ActivationType(AbilityDetail ability, uint creature, float? animationWindow = null) =>
        ActivationType(ability, GetIsPC(creature), animationWindow, IsEquipmentCompatible(ability, creature));

    private static bool IsEquipmentCompatible(AbilityDetail ability, uint creature) =>
        AbilityAnimationEquipment.IsCompatible(ability?.AnimationEquipmentRequirement ?? AnimationEquipmentRequirement.Unrestricted, creature);

    public static void Apply(IReadOnlyDictionary<FeatType, AbilityDetail> abilities,
        IEnumerable<AbilityAnimationEntry> entries)
    {
        var assigned = new HashSet<FeatType>();
        foreach (var entry in entries)
        foreach (var feat in entry.Feats)
        {
            if (!assigned.Add(feat)) throw new InvalidOperationException($"Duplicate animation binding for {feat}.");
            if (!abilities.TryGetValue(feat, out var ability))
                throw new InvalidOperationException($"Animation {entry.Id} references missing ability {feat}.");
            if (ability.IsMimicryTrait)
                throw new InvalidOperationException($"Animation {entry.Id} references passive trait {feat}.");
            ability.PreviewAnimation = entry.Clip;
            ability.AnimationEquipmentRequirement = entry.EquipmentRequirement;
            if (ability.UsesImmediateAuthoredAnimation || ability.UsesAuthoredImpactAnimation)
            {
                if (ability.UsesImmediateAuthoredAnimation && ability.UsesAuthoredImpactAnimation ||
                    ability.ActivationType == AbilityActivationType.Weapon || ability.IsChanneled)
                    throw new InvalidOperationException($"Invalid immediate animation stage for {feat}.");
                if (!ability.HasGeneratedAnimationBinding)
                    ability.NativeAnimationType = ability.AnimationType;
                ability.HasGeneratedAnimationBinding = true;
                if (ability.UsesAuthoredImpactAnimation)
                    ability.AuthoredImpactAnimation = entry.Clip;
                else
                {
                    ability.AuthoredAnimation = entry.Clip;
                    ability.AnimationType = Animation.PointForward;
                }
                continue;
            }
            // Explicit authored bindings remain authoritative. Native replacements carry projectile,
            // equipment and channel semantics which an ordinary pose must not overwrite.
            if (ability.AuthoredAnimation != null || ability.QueuedAttackAnimation != null ||
                ability.IsChanneled || ability.CanBeUsedInSpace || ability.PreservesStealthDuringActivation ||
                ability.PreservesNativeAnimationChoreography ||
                ability.AnimationType == Animation.ThrowGrenade ||
                ability.SkillType is SkillType.Pistol or SkillType.Rifle or SkillType.Throwing ||
                !string.IsNullOrEmpty(ability.AnimationReplacementAnimationName) ||
                ability.ActivationType != AbilityActivationType.Weapon &&
                (ability.ImpactAnimationType != Animation.Invalid ||
                 !string.IsNullOrEmpty(ability.ImpactAnimationReplacementAnimationName))) continue;
            if (ability.ActivationType == AbilityActivationType.Weapon)
            {
                // QueuedAttackAnimation owns melee swing keys only. Native ranged fire/throw and
                // projectile release remain untouched, and no additional attack is enqueued.
                ability.QueuedAttackAnimation = entry.Clip;
                ability.HasGeneratedAnimationBinding = true;
            }
            else if (ability.ActivationType == AbilityActivationType.Casted)
            {
                ability.AuthoredAnimation = entry.Clip;
                ability.NativeAnimationType = ability.AnimationType;
                ability.HasGeneratedAnimationBinding = true;
                ability.AnimationType = Animation.PointForward;
            }
        }
    }
}
