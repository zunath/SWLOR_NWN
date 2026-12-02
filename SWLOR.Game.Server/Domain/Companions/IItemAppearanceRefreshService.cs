using SWLOR.Game.Server.Domain.Items;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The container's answer to <see cref="IEquippedItemAppearance"/>: forwards each member to the static
    /// <c>EquippedItemAppearance</c>. Static callers reach the container's instance through
    /// <c>GameServices.ItemAppearanceRefresh</c>.
    /// </summary>
    public interface IItemAppearanceRefreshService : IEquippedItemAppearance
    {
    }
}
