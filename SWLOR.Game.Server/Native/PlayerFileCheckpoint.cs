using System.Text;
using NWN.Native.API;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// Persists the migration checkpoint and the craft file sequence in BIC exports, which omit creature locals. The craft file
    /// sequence (<c>CraftFileSeq</c>) is how a login tells whether the character file already holds an item transfer the player
    /// record says happened (see <c>CraftSessionLifecycle</c>); it is written only once it is above zero, so files of characters
    /// that never crafted carry no extra field. This file enables the hooks and holds the three GFF labels and the character id
    /// read, which name no game type; the hook bodies are in <c>Domain.Crafting.Minigame.PlayerFileCheckpointHook</c>, which
    /// reads the labels through <c>using static</c> (a static array in a <c>Domain</c> folder would break the static-state rule).
    /// </summary>
    public sealed class PlayerFileCheckpoint
    {
        private readonly IHookControl _hooks;

        public PlayerFileCheckpoint(IHookControl hooks)
        {
            _hooks = hooks;
        }

        internal const string FieldName = PlayerFileFieldNames.FileVersion;
        internal const string CraftSequenceFieldName = PlayerFileFieldNames.CraftSequence;

        internal static readonly byte[] FieldLabel = Encoding.ASCII.GetBytes(FieldName + "\0");
        internal const string CharacterIdFieldName = "UUID";
        internal static readonly byte[] CharacterIdLabel = Encoding.ASCII.GetBytes(CharacterIdFieldName + "\0");
        internal static readonly byte[] CraftSequenceLabel = Encoding.ASCII.GetBytes(CraftSequenceFieldName + "\0");

        [BootPhase(BootReload.NativeHook)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void RegisterHooks()
        {
            _hooks.Enable(NativeHookId.PlayerFileCheckpoint);
        }

        /// <summary>The character's UUID as the file stores it, or empty when the file has none.</summary>
        internal static unsafe string ReadCharacterId(void* resource, void* structure)
        {
            var found = 0;
            using var none = new CExoString(string.Empty);
            fixed (byte* field = CharacterIdLabel)
            {
                using var id = CResGFF.FromPointer(resource)
                    .ReadFieldCExoString(CResStruct.FromPointer(structure), field, &found, none);
                return found != 0 ? id.ToString() : string.Empty;
            }
        }
    }
}
