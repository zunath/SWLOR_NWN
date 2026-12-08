using System.Collections.Generic;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The relay between the FP and Stamina pools and what a restore sets off. <see cref="StatService"/> takes it as its
    /// <see cref="IResourceRestoredListener"/>; each restore it is told about goes to every registered listener, in registration
    /// order, with the same creature and stat reader. The listeners register in boot handlers that a hot reload reruns
    /// (<c>ResourceRestoredEffectsService.RegisterResourceRestoredListener</c> in Combat), so the list is full before any
    /// player can restore a resource, and a restore with no listener registered throws instead of granting nothing.
    /// </summary>
    public class StatRestoreListenersService : IStatRestoreListenersService
    {
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly List<IResourceRestoredListener> _listeners = new();

        public void RegisterResourceRestoredListener(IResourceRestoredListener listener)
        {
            if (!_listeners.Contains(listener))
                _listeners.Add(listener);
        }

        public void ApplyFPRestoredEffects(uint creature, IStatService statReader)
        {
            RequireListeners();
            foreach (var listener in _listeners)
                listener.ApplyFPRestoredEffects(creature, statReader);
        }

        public void ApplyStaminaRestoredEffects(uint creature, IStatService statReader)
        {
            RequireListeners();
            foreach (var listener in _listeners)
                listener.ApplyStaminaRestoredEffects(creature, statReader);
        }

        private void RequireListeners()
        {
            if (_listeners.Count == 0)
                throw new InvalidOperationException("No resource restored listener is registered with the stat restore listeners.");
        }
    }
}
