namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The work of the hooks on coating visual effects and petrification (<see cref="ProgFxCoatEffectHook"/>). The
    /// <c>ProgFxCoatEffectHooksSink</c> of <c>NativeSinks</c> forwards each call here with the engine function's own
    /// parameters and its trampoline. Each member calls the engine function first, then queues the creature's tint refresh.
    /// </summary>
    public unsafe interface IProgFxCoatEffectHook
    {
        /// <summary>Applies a visual effect as the engine does, then queues a coat refresh when it is a coating.</summary>
        int ApplyVisualEffect(void* effectListHandler, void* pObject, void* pEffect, int bLoadingGame, nint original);

        /// <summary>Removes a visual effect as the engine does, then queues a coat refresh when it is a coating.</summary>
        int RemoveVisualEffect(void* effectListHandler, void* pObject, void* pEffect, nint original);

        /// <summary>Applies petrification as the engine does, then queues a coat refresh.</summary>
        int ApplyPetrify(void* effectListHandler, void* pObject, void* pEffect, int bLoadingGame, nint original);

        /// <summary>Removes petrification as the engine does, then queues a coat refresh.</summary>
        int RemovePetrify(void* effectListHandler, void* pObject, void* pEffect, nint original);
    }
}
