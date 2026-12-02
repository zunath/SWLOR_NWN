namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Answers <see cref="IItemAppearanceRefreshService"/> by forwarding to the static <see cref="EquippedItemAppearance"/>.
    /// It takes no service.
    /// </summary>
    public class ItemAppearanceRefreshService : IItemAppearanceRefreshService
    {
        public void Refresh(uint creature, uint item) => EquippedItemAppearance.Refresh(creature, item);

        public void ApplyOutfit(uint creature, uint clothes, uint template) => EquippedItemAppearance.ApplyOutfit(creature, clothes, template);

        public void ApplyHelmet(uint creature, uint helmet, uint template) => EquippedItemAppearance.ApplyHelmet(creature, helmet, template);
    }
}
