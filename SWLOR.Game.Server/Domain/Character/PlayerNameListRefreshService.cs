using System.Collections.Generic;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The relay between the services that publish a player list refresh (<c>PlayerKnownNameService</c>,
    /// <c>PlayerNameOverrideService</c>, <c>HoloComService</c>) and the list that answers it. They take it as their
    /// <see cref="IPlayerListRefresh"/>; each request goes to every registered listener, in registration order. The list registers
    /// in a boot handler that a hot reload reruns (<c>PlayerListService.RegisterPlayerListRefresh</c> in Social), so it is full before
    /// any player can ask for a refresh, and a request with no listener registered throws instead of refreshing nothing.
    /// </summary>
    public class PlayerNameListRefreshService : IPlayerNameListRefreshService
    {
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly List<IPlayerListRefresh> _listeners = new();

        public void RegisterPlayerListRefresh(IPlayerListRefresh listener)
        {
            if (!_listeners.Contains(listener))
                _listeners.Add(listener);
        }

        public void QueueRefresh()
        {
            if (_listeners.Count == 0)
                throw new InvalidOperationException("No player list refresh listener is registered with the player name list refresh.");

            foreach (var listener in _listeners)
                listener.QueueRefresh();
        }
    }
}
