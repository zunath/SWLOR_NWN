using System.Collections.Generic;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service.AnimationService;

/// <summary>Connects catalog motions to exact feat ranks without changing ability mechanics.</summary>
public static class AbilityAnimationBinding
{
    /// <summary>
    /// Playback speed of a release-paced clip on an instant cast, which has no window to pace it by, so its release
    /// would follow the impact. No live modifier makes a release-paced Force cast instant: nothing grants the stats behind
    /// next-ability no-delay, Dead Man's Hand's no-delay covers weapon skills only, and the one partial reduction,
    /// Reload Tempo, leaves 80% of the cast. ForceAbilityAnimationTests fails if content starts granting one.
    /// </summary>
    public const float InstantReleasePlaybackSpeed = 2f;

    /// <summary>
    /// How much longer than the cast a native windup holds. The impact motion replaces it as the cast completes, so it must
    /// not run out first and let a queued action start in between.
    /// </summary>
    public const float NativeWindupMarginSeconds = .5f;

    /// <summary>How long an instant cast holds the native gesture that stands in for a release-paced clip.</summary>
    public const float InstantNativeGestureSeconds = .5f;

    /// <summary>
    /// Opt-in cast gestures finish before combat resumes; an instant cast has no windup.
    /// A release-paced gesture instead reaches its release pose as the cast ends, however short the cast is.
    /// </summary>
    public static float? ImmediateDuration(AbilityDetail ability, float castWindow)
    {
        if (!ability.FitsAuthoredAnimationToCastWindow) return null;
        var window = CastWindow(castWindow);
        if (ability.AuthoredAnimationReleaseSeconds is not { } release)
            return Math.Min(ability.AuthoredAnimation.Duration, window);
        if (window > 0f) return ability.AuthoredAnimation.Duration * window / release;
        return ImpactOwnsRelease(ability) ? 0f : ability.AuthoredAnimation.Duration / InstantReleasePlaybackSpeed;
    }

    /// <summary>
    /// How long a creature that cannot play a release-paced clip holds the native cast gesture: the whole cast, so it
    /// ends as the ability lands, or is replaced by the impact motion. Null for other abilities, zero when an instant cast
    /// only plays its impact motion.
    /// </summary>
    public static float? NativeGestureDuration(AbilityDetail ability, float castWindow)
    {
        if (!IsReleasePaced(ability)) return null;
        var window = CastWindow(castWindow);
        if (window <= 0f) return ImpactOwnsRelease(ability) ? 0f : InstantNativeGestureSeconds;
        return ImpactOwnsRelease(ability) ? window + NativeWindupMarginSeconds : window;
    }

    /// <summary>The free arm pointing at the target, from the native spell casts. It leaves the weapon in its hand.</summary>
    public static readonly AnimationClip PointingWindup = new("castpointlp", 1f);

    /// <summary>
    /// The windup of a thrown weapon that does not fit the authored clip. This is for every such grip on purpose, from
    /// saberstaffs to rifles: after CastOutAnimation, which has no end phase, the client played the native throw's flight
    /// twice, while the carrier the authored clip uses leads into it once. Null for other abilities, and for creatures that
    /// lack the player animations and keep the native gesture.
    /// </summary>
    public static AnimationClip OtherGripWindup(AbilityDetail ability, bool playsAuthoredClips) =>
        playsAuthoredClips && IsReleasePaced(ability) && ImpactOwnsRelease(ability) ? PointingWindup : null;

    public static AnimationClip OtherGripWindup(AbilityDetail ability, uint creature) =>
        OtherGripWindup(ability, PlaysAuthoredClips(ability, creature));

    public static bool IsReleasePaced(AbilityDetail ability) => ability?.AuthoredAnimationReleaseSeconds != null;

    // The clip is only the windup when the impact plays the release itself, such as the thrown saber.
    private static bool ImpactOwnsRelease(AbilityDetail ability) => ability.ImpactAnimationType != Animation.Invalid;

    private static float CastWindow(float seconds) => float.IsFinite(seconds) ? Math.Max(0f, seconds) : 0f;

    /// <summary>
    /// Players play every authored clip. Other creatures play only release-paced ones, and only on the part-based
    /// player skeleton: every other model lacks the clips, so it keeps a native gesture.
    /// </summary>
    public static bool PlaysAuthoredClips(AbilityDetail ability, uint creature) =>
        GetIsPC(creature) || IsReleasePaced(ability) && HasPlayerSkeleton(creature);

    /// <summary>Only the part-based player skeleton carries the added clips.</summary>
    public static bool HasPlayerSkeleton(uint creature) => GetIsPC(creature) ||
        Get2DAString("appearance", "MODELTYPE", (int)GetAppearanceType(creature)).StartsWith("P", StringComparison.OrdinalIgnoreCase);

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
        UsesGestureFallback(ability) && (IsReleasePaced(ability) || isPlayer && !equipmentCompatible)
            ? Animation.CastOutAnimation : ability.NativeAnimationType;

    // A skipped grip-gated gesture with no native animation would otherwise play nothing.
    public static bool UsesGestureFallback(AbilityDetail ability) =>
        ability.UsesImmediateAuthoredAnimation && ability.HasGeneratedAnimationBinding && ability.NativeAnimationType == Animation.Invalid;

    // Gameplay callers resolve equipment before installing a gesture or queued swing replacement.
    public static AnimationClip ActivationClip(AbilityDetail ability, uint creature, float? animationWindow = null) =>
        ActivationClip(ability, PlaysAuthoredClips(ability, creature), animationWindow, IsEquipmentCompatible(ability, creature));

    public static AnimationClip ImpactClip(AbilityDetail ability, uint creature) =>
        ImpactClip(ability, GetIsPC(creature), IsEquipmentCompatible(ability, creature));

    public static PistolShotFallback ShotFallback(AbilityDetail ability, uint creature) =>
        ShotFallback(ability, GetIsPC(creature), IsEquipmentCompatible(ability, creature), AbilityAnimationEquipment.ReadHold(creature));

    public static AnimationClip QueuedClip(AbilityDetail ability, uint creature) =>
        QueuedClip(ability, GetIsPC(creature), IsEquipmentCompatible(ability, creature));

    public static Animation ActivationType(AbilityDetail ability, uint creature, float? animationWindow = null) =>
        ActivationType(ability, PlaysAuthoredClips(ability, creature), animationWindow, IsEquipmentCompatible(ability, creature));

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
