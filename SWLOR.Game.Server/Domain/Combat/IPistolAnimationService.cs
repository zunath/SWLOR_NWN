using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The container's answer to <see cref="IExplicitThrowAnimation"/>: forwards the play to the static
    /// <see cref="PistolAnimationRemap"/>. The static callers still name the remap itself.
    /// </summary>
    public interface IPistolAnimationService : IExplicitThrowAnimation
    {
    }
}
