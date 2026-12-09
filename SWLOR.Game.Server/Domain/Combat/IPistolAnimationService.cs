using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The persistent pistol animation remap and the plays that keep it out of an explicit throw (the former static
    /// <c>PistolAnimationRemap</c>, folded into the service). It answers <see cref="IExplicitThrowAnimation"/> for the named
    /// animation service; static callers reach the container's instance through <c>GameServices.PistolAnimationRemap</c>.
    /// </summary>
    public interface IPistolAnimationService : IExplicitThrowAnimation
    {
        /// <summary>
        /// Synchronizes a player creature's pistol animation when it enters the module, run by
        /// <c>SavedAnimationMappings</c> after it clears the mappings the character brought back.
        /// </summary>
        void SynchronizeOnLogin(uint player);

        /// <summary>
        /// Determines whether the equipped loadout can safely use the former two-handed pistol attack.
        /// </summary>
        bool ShouldUseFormerPistolAttackAnimation(BaseItem? rightHandBaseItem, BaseItem? leftHandBaseItem);

        /// <summary>
        /// Determines whether an attack needs the shot sound normally emitted by the sling animation.
        /// </summary>
        bool ShouldPlayRemappedPistolShotSound(bool isRemapActive, int explicitThrowSuspendCount,
            BaseItem? rightHandBaseItem, BaseItem? leftHandBaseItem);

        /// <summary>
        /// Plays an animation while preserving explicit throws from the persistent pistol remap.
        /// </summary>
        void PlayAnimationPreservingExplicitThrow(uint creature, Animation animation);

        /// <summary>
        /// Plays a timed animation while preserving explicit throws from the persistent pistol remap. The same play as the
        /// port's, with its defaults for the callers that name the remap.
        /// </summary>
        new void PlayAnimationPreservingExplicitThrow(uint creature, Animation animation, float speed, float durationSeconds,
            bool immediate = false, bool releaseAuthoredPose = true);

        /// <summary>
        /// Plays an animation with its configured temporary replacement while preserving explicit
        /// throws from the persistent pistol remap.
        /// </summary>
        void PlayAnimationWithTemporaryReplacementPreservingExplicitThrow(uint creature, Animation animation, float speed,
            float durationSeconds, string sourceAnimationName, string replacementAnimationName, float replacementRestoreDelaySeconds);
    }
}
