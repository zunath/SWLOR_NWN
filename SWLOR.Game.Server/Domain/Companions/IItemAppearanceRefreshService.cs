using SWLOR.Game.Server.Domain.Items;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Redraws a worn item for the client and its observers and copies a saved outfit or helmet onto one. It answers
    /// Items' <see cref="IEquippedItemAppearance"/>. Static callers reach the container's instance through
    /// <c>GameServices.EquippedItemAppearance</c>; <c>Set</c>, which writes one appearance field and reads no service, stays
    /// a static member of <c>ItemAppearanceRefreshService</c>.
    /// </summary>
    public interface IItemAppearanceRefreshService : IEquippedItemAppearance
    {
    }
}
