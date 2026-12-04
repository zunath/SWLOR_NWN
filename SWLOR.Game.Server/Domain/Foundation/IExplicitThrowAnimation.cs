using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Foundation
{
    /// <summary>
    /// The timed animation play that keeps a creature's pistol animation remap out of an explicit throw. Foundation's
    /// <see cref="NamedAnimationService"/> plays native previews through it; Combat owns the remap and answers the port
    /// (<c>IPistolAnimationService</c>).
    /// </summary>
    public interface IExplicitThrowAnimation
    {
        /// <summary>
        /// Plays a timed animation while preserving explicit throws from the persistent pistol remap. An <paramref name="immediate"/>
        /// play skips the action queue; <paramref name="releaseAuthoredPose"/> also releases the authored pose of an immediate play.
        /// </summary>
        void PlayAnimationPreservingExplicitThrow(
            uint creature,
            Animation animation,
            float speed,
            float durationSeconds,
            bool immediate,
            bool releaseAuthoredPose);
    }
}
