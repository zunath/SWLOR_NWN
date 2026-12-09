using System;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// Forwards <see cref="IEquippedItemAppearance"/> calls to the service registered through
    /// <see cref="IEquippedItemAppearanceRelay.Register"/>. It takes no service, so the renderers, the twin pistol and
    /// Power Glove equipment, and the wardrobe can hold the port without closing a construction loop through the refresh
    /// service (which takes the tint map services those same classes feed).
    /// </summary>
    public sealed class EquippedItemAppearanceRelay : IEquippedItemAppearanceRelay
    {
        private IEquippedItemAppearance _target;

        public void Register(IEquippedItemAppearance target)
        {
            _target = target ?? throw new ArgumentNullException(nameof(target));
        }

        public void Refresh(uint creature, uint item) => Target.Refresh(creature, item);

        public void Refresh(uint creature, uint item, bool resetShaderOverrides) =>
            Target.Refresh(creature, item, resetShaderOverrides);

        public void ApplyOutfit(uint creature, uint clothes, uint template) => Target.ApplyOutfit(creature, clothes, template);

        public void ApplyHelmet(uint creature, uint helmet, uint template) => Target.ApplyHelmet(creature, helmet, template);

        private IEquippedItemAppearance Target =>
            _target ?? throw new InvalidOperationException("No service has registered to redraw worn items yet.");
    }
}
