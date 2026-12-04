using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// Answers <see cref="IPistolAnimationService"/> by forwarding to the static <see cref="PistolAnimationRemap"/>.
    /// It takes no service.
    /// </summary>
    public class PistolAnimationService : IPistolAnimationService
    {
        public void PlayAnimationPreservingExplicitThrow(
            uint creature,
            Animation animation,
            float speed,
            float durationSeconds,
            bool immediate,
            bool releaseAuthoredPose) =>
            PistolAnimationRemap.PlayAnimationPreservingExplicitThrow(
                creature, animation, speed, durationSeconds, immediate, releaseAuthoredPose);
    }
}
