using NWN.Native.API;
using SWLOR.Game.Contracts;
using SWLOR.Game.NativeHooks;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// Enables the hook that keeps saved item stacks intact while a player file is being loaded, and decides each stack
    /// comparison (<c>NativeSinks.SavedPlayerInventorySink</c> only forwards to <see cref="CompareItem"/>). The count of
    /// player files the thread is loading lives beside the trampolines (<see cref="PlayerFileLoadDepth"/>), since the
    /// engine thread outlives every game build.
    /// </summary>
    internal sealed unsafe class SavedPlayerInventory
    {
        private readonly IHookControl _hooks;

        public SavedPlayerInventory(IHookControl hooks)
        {
            _hooks = hooks;
        }

        private static readonly byte[] IsPCLabel = System.Text.Encoding.ASCII.GetBytes("IsPC\0");

        /// <summary>How many player files this thread is loading right now.</summary>
        internal static int LoadDepth => PlayerFileLoadDepth.Current;

        [BootPhase(BootReload.NativeHook)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void RegisterHook()
        {
            _hooks.Enable(NativeHookId.SavedPlayerInventory);
        }

        internal readonly struct LoadScope : IDisposable
        {
            private readonly bool _playerFile;

            internal LoadScope(bool playerFile)
            {
                _playerFile = playerFile;
                if (playerFile) PlayerFileLoadDepth.Enter();
            }

            public void Dispose()
            {
                if (_playerFile) PlayerFileLoadDepth.Exit();
            }
        }

        internal static LoadScope BeginLoad(CResGFF file, CResStruct root)
        {
            var found = 0;
            fixed (byte* label = IsPCLabel)
                return new LoadScope(file.ReadFieldBYTE(root, label, &found, 0) == 1 && found != 0);
        }

        internal static int CompareItem(void* item, void* other, nint original)
        {
            // Native loading can combine differently priced blueprints before migrations
            // see them. Keep each saved stack; ordinary gameplay merging stays unchanged.
            if (SavedPlayerInventory.LoadDepth > 0)
                return 0;
            return ((delegate* unmanaged<void*, void*, int>)original)(item, other);
        }
    }
}
