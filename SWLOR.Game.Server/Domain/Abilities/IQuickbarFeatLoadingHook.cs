namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>
    /// The work of the hook on the engine's quickbar loading (<see cref="QuickbarFeatLoadingHook"/>). The
    /// <c>QuickbarFeatLoadingSink</c> of <c>NativeSinks</c> forwards the call here with the engine function's own parameters
    /// and its trampoline.
    /// </summary>
    public unsafe interface IQuickbarFeatLoadingHook
    {
        /// <summary>Loads the quickbar as the engine does, then applies the creature's saved targeting preferences.</summary>
        void LoadQuickButtons(void* creature, void* resource, void* structure, nint original);
    }
}
