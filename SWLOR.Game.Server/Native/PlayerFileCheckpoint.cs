using System.Runtime.InteropServices;
using NWN.Native.API;
using NWNX.NET;
using NWNX.NET.Native;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.CraftService.Minigame;
using SWLOR.Game.Server.Service.ScavengeService;
using SWLOR.Game.Server.Service.ShuttleService;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// Persists the migration checkpoint, craft sequence and outstanding Search and shuttle receipts in BIC exports. The craft file
    /// sequence (<c>CraftFileSeq</c>) is how a login tells whether the character file already holds an item transfer the player
    /// record says happened (see <c>CraftSessionLifecycle</c>); it is written only once it is above zero, so files of characters
    /// that never crafted carry no extra field.
    /// </summary>
    public static unsafe class PlayerFileCheckpoint
    {
        internal const string FieldName = "PlayerFileVer";
        internal const string CraftSequenceFieldName = "CraftFileSeq";
        private const string CharacterIdFieldName = "UUID";
        private static readonly byte[] FieldLabel = System.Text.Encoding.ASCII.GetBytes(FieldName + "\0");
        private static readonly byte[] CraftSequenceLabel = System.Text.Encoding.ASCII.GetBytes(CraftSequenceFieldName + "\0");
        private static readonly byte[] CharacterIdLabel = System.Text.Encoding.ASCII.GetBytes(CharacterIdFieldName + "\0");
        private static readonly byte[] ScavengeReceiptLabel = System.Text.Encoding.ASCII.GetBytes("ScavengeReceipt\0");
        private static readonly byte[] ScavengeSequenceLabel = System.Text.Encoding.ASCII.GetBytes("ScavFileSeq\0");
        private static readonly byte[] ShuttleReceiptLabel = System.Text.Encoding.ASCII.GetBytes("ShuttleReceipt\0");
        private static FunctionHook* _saveHook;
        private static FunctionHook* _loadHook;
        private static FunctionHook* _readStatsHook;

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void RegisterHooks()
        {
            if (_saveHook != null)
                return;
            delegate* unmanaged<void*, void*, void*, int, int, int, int, int> save = &Save;
            delegate* unmanaged<void*, void*, void*, int, int, int, int, int> load = &Load;
            delegate* unmanaged<void*, void*, void*, void*, int, int, int, int, uint> readStats = &ReadStats;
            var program = NativeLibrary.GetMainProgramHandle();
            _saveHook = NWNXAPI.RequestFunctionHook(NativeLibrary.GetExport(program,
                "_ZN12CNWSCreature12SaveCreatureEP7CResGFFP10CResStructiiii"), (IntPtr)save, HookOrder.Early);
            _loadHook = NWNXAPI.RequestFunctionHook(NativeLibrary.GetExport(program,
                "_ZN12CNWSCreature12LoadCreatureEP7CResGFFP10CResStructiiii"), (IntPtr)load, HookOrder.Early);
            _readStatsHook = NWNXAPI.RequestFunctionHook(NativeLibrary.GetExport(program,
                "_ZN17CNWSCreatureStats16ReadStatsFromGffEP7CResGFFP10CResStructP26CNWSCreatureAppearanceInfoiiii"),
                (IntPtr)readStats, HookOrder.Early);
        }

        /// <summary>
        /// Puts the craft file sequence the character file loaded with back on the entering player, after the engine has copied the
        /// locals of an earlier login over it. The login checks that read it call <see cref="NwnCraftSessionWorld.LoadedSequence"/>, which
        /// does the same, so they need not run after this.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleEnter)]
        public static void ApplyLoadedCraftSequence()
        {
            NwnCraftSessionWorld.ApplyLoadedSequence(GetEnteringObject());
        }

        [UnmanagedCallersOnly]
        private static int Save(void* creature, void* resource, void* structure,
            int associates, int desiredArea, int exporting, int objectIds)
        {
            try
            {
                var original = (delegate* unmanaged<void*, void*, void*, int, int, int, int, int>)_saveHook->m_trampoline;
                var saved = original(creature, resource, structure, associates, desiredArea, exporting, objectIds);
                if (saved == 0)
                    return 0;
                using var name = new CExoString(Migration.PlayerFileVersionVariable);
                var scriptVars = CNWSCreature.FromPointer(creature).m_ScriptVars;
                var version = scriptVars.GetInt(name);
                if (version > 0)
                {
                    fixed (byte* field = FieldLabel)
                        saved = CResGFF.FromPointer(resource)
                            .WriteFieldINT(CResStruct.FromPointer(structure), version, field);
                }

                if (saved == 0)
                    return 0;

                using var craftName = new CExoString(CraftSessionFileSequence.Variable);
                var craftSequence = scriptVars.GetInt(craftName);
                if (ScavengeReceipt.HasReceipts)
                {
                    var id = ReadCharacterId(resource, structure);
                    if (ScavengeReceipt.ForExport(id) is { } receipt)
                    {
                        var file = CResGFF.FromPointer(resource);
                        var root = CResStruct.FromPointer(structure);
                        using var value = new CExoString(receipt);
                        fixed (byte* field = ScavengeReceiptLabel)
                            saved = file.WriteFieldCExoString(root, value, field);
                        if (saved == 0)
                            return 0;

                        var sequence = ScavengeReceipt.SequenceForExport(id, craftSequence);
                        fixed (byte* field = ScavengeSequenceLabel)
                            saved = file.WriteFieldINT(root, sequence, field);
                        if (saved == 0)
                            return 0;
                    }
                }

                if (ShuttleReceipt.HasReceipts && ShuttleReceipt.ForExport(ReadCharacterId(resource, structure)) is { } ticket)
                {
                    using var value = new CExoString(ticket);
                    fixed (byte* field = ShuttleReceiptLabel)
                        saved = CResGFF.FromPointer(resource)
                            .WriteFieldCExoString(CResStruct.FromPointer(structure), value, field);
                    if (saved == 0)
                        return 0;
                }

                if (craftSequence <= 0)
                    return saved;
                fixed (byte* field = CraftSequenceLabel)
                    return CResGFF.FromPointer(resource)
                        .WriteFieldINT(CResStruct.FromPointer(structure), craftSequence, field);
            }
            catch (Exception exception)
            {
                Log.WriteError(exception, "Character checkpoint serialization failed");
                return 0;
            }
        }

        [UnmanagedCallersOnly]
        private static int Load(void* creature, void* resource, void* structure,
            int saveGame, int associate, int preserveIds, int copyObject)
        {
            try
            {
                var original = (delegate* unmanaged<void*, void*, void*, int, int, int, int, int>)_loadHook->m_trampoline;
                using var inventory = SavedPlayerInventory.BeginLoad(CResGFF.FromPointer(resource), CResStruct.FromPointer(structure));
                using var normalized = SavedPlayerClassLayout.Normalize(CResGFF.FromPointer(resource), CResStruct.FromPointer(structure));
                var loaded = original(creature,
                    normalized == null ? resource : (void*)normalized.File.Pointer,
                    normalized == null ? structure : (void*)normalized.Root.Pointer,
                    saveGame, associate, preserveIds, copyObject);
                if (loaded == 0)
                    return 0;
                RestoreCheckpoint(CNWSCreature.FromPointer(creature), resource, structure, false);
                return loaded;
            }
            catch (Exception exception)
            {
                Log.WriteError(exception, "Character checkpoint deserialization failed");
                return 0;
            }
        }

        [UnmanagedCallersOnly]
        private static uint ReadStats(void* stats, void* resource, void* structure, void* appearance,
            int saveGame, int playerCharacter, int copyObject, int loadObjectId)
        {
            try
            {
                var original = (delegate* unmanaged<void*, void*, void*, void*, int, int, int, int, uint>)_readStatsHook->m_trampoline;
                var result = original(stats, resource, structure, appearance, saveGame, playerCharacter, copyObject, loadObjectId);
                // CNWSPlayer.LoadCreatureData bypasses LoadCreature and reads stats directly.
                // Its return convention is zero on success, unlike LoadCreature.
                if (result == 0 && playerCharacter != 0)
                    RestoreCheckpoint(CNWSCreatureStats.FromPointer(stats).m_pBaseCreature, resource, structure, true);
                return result;
            }
            catch (Exception exception)
            {
                Log.WriteError(exception, "Player login checkpoint deserialization failed");
                return uint.MaxValue;
            }
        }

        /// <summary>The character's UUID as the file stores it, or empty when the file has none.</summary>
        private static string ReadCharacterId(void* resource, void* structure)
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

        private static void RestoreCheckpoint(CNWSCreature creature, void* resource, void* structure, bool playerLogin)
        {
            var found = 0;
            int version;
            fixed (byte* field = FieldLabel)
                version = CResGFF.FromPointer(resource)
                    .ReadFieldINT(CResStruct.FromPointer(structure), field, &found, 0);
            if (found != 0 && version > 0)
            {
                using var name = new CExoString(Migration.PlayerFileVersionVariable);
                creature.m_ScriptVars.SetInt(name, version);
            }

            // The sequence loaded from the file is also what the file is known to hold, until this session exports again.
            found = 0;
            int craftSequence;
            fixed (byte* field = CraftSequenceLabel)
                craftSequence = CResGFF.FromPointer(resource)
                    .ReadFieldINT(CResStruct.FromPointer(structure), field, &found, 0);
            // A player logging back in before a restart has the locals they left with copied over these afterwards, so the value the
            // file loaded with is also kept outside the locals until the player enters the module.
            if (playerLogin)
            {
                var characterId = ReadCharacterId(resource, structure);
                var fileSequence = found != 0 ? craftSequence : 0;
                LoadedCraftFileSequences.Record(characterId, fileSequence, DateTime.UtcNow);
                var hasReceipt = 0;
                using var none = new CExoString(string.Empty);
                fixed (byte* field = ShuttleReceiptLabel)
                {
                    var hasTicket = 0;
                    using var ticket = CResGFF.FromPointer(resource)
                        .ReadFieldCExoString(CResStruct.FromPointer(structure), field, &hasTicket, none);
                    ShuttleReceipt.Load(characterId, hasTicket == 0 ? null : ticket.ToString());
                }

                fixed (byte* field = ScavengeReceiptLabel)
                {
                    using var receipt = CResGFF.FromPointer(resource)
                        .ReadFieldCExoString(CResStruct.FromPointer(structure), field, &hasReceipt, none);
                    if (hasReceipt == 0)
                        ScavengeReceipt.Load(characterId, null);
                    else
                    {
                        // Older files only stored CraftFileSeq. Zero is a valid initial sequence.
                        var hasSequence = 0;
                        int receiptSequence;
                        fixed (byte* label = ScavengeSequenceLabel)
                            receiptSequence = CResGFF.FromPointer(resource)
                                .ReadFieldINT(CResStruct.FromPointer(structure), label, &hasSequence, fileSequence);
                        ScavengeReceipt.Load(characterId, receipt.ToString(), hasSequence != 0 ? receiptSequence : fileSequence);
                    }
                }
            }

            if (found != 0 && craftSequence > 0)
            {
                using var sequenceName = new CExoString(CraftSessionFileSequence.Variable);
                creature.m_ScriptVars.SetInt(sequenceName, craftSequence);
                using var exportedName = new CExoString(CraftSessionFileSequence.ExportedVariable);
                creature.m_ScriptVars.SetInt(exportedName, craftSequence);
                using var loadedName = new CExoString(CraftSessionFileSequence.LoadedVariable);
                creature.m_ScriptVars.SetInt(loadedName, craftSequence);
            }
        }
    }
}
