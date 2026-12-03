namespace SWLOR.Game.Server.Domain.Crafting.Minigame;

/// <summary>
/// The work of the hooks on the character file's save, load and stats read (<see cref="PlayerFileCheckpointHook"/>). The
/// <c>PlayerFileCheckpointSink</c> of <c>NativeSinks</c> forwards each call here with the engine function's own parameters and its
/// trampoline. Each member calls the engine function first, then writes or restores the migration checkpoint and the craft file sequence.
/// </summary>
public unsafe interface IPlayerFileCheckpointHook
{
    /// <summary>Saves the creature as the engine does, then adds the migration version and the craft file sequence to the file.</summary>
    int Save(void* creature, void* resource, void* structure,
        int associates, int desiredArea, int exporting, int objectIds, nint original);

    /// <summary>Loads the creature as the engine does, then restores the migration version and the craft file sequence from the file.</summary>
    int Load(void* creature, void* resource, void* structure,
        int saveGame, int associate, int preserveIds, int copyObject, nint original);

    /// <summary>Reads the creature's stats as the engine does, then restores the checkpoint for a player logging in.</summary>
    uint ReadStats(void* stats, void* resource, void* structure, void* appearance,
        int saveGame, int playerCharacter, int copyObject, int loadObjectId, nint original);
}
