using NWN.Native.API;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Domain.Abilities
{
    /// <summary>Saved quickbars may contain either targeting representation of an ability.</summary>
    public sealed unsafe class QuickbarFeatLoadingHook : IQuickbarFeatLoadingHook
    {
        private readonly IQuickCastService _quickCast;

        public QuickbarFeatLoadingHook(IQuickCastService quickCast)
        {
            _quickCast = quickCast;
        }

        public void LoadQuickButtons(void* creature, void* resource, void* structure, nint original)
        {
            ((delegate* unmanaged<void*, void*, void*, void>)original)(creature, resource, structure);
            try
            {
                var id = CNWSCreature.FromPointer(creature).m_idSelf;
                ServerManager.Executor.ExecuteInScriptContext(() => _quickCast.ApplyPreferences(id), id);
            }
            catch (Exception exception) { Log.WriteError(exception, "Ability targeting quickbar restoration failed"); }
        }
    }
}
