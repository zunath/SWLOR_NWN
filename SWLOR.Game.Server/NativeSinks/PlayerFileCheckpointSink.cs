using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Domain.Crafting.Minigame;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Forwards the character file's save, load and stats read to <see cref="IPlayerFileCheckpointHook"/>, which persists the
/// migration checkpoint and the craft file sequence in BIC exports.
/// </summary>
public sealed unsafe class PlayerFileCheckpointSink : IPlayerFileCheckpointSink
{
    private readonly IPlayerFileCheckpointHook _hook;

    public PlayerFileCheckpointSink(IPlayerFileCheckpointHook hook)
    {
        _hook = hook;
    }

    public int Save(void* creature, void* resource, void* structure,
        int associates, int desiredArea, int exporting, int objectIds, nint original)
        => _hook.Save(creature, resource, structure, associates, desiredArea, exporting, objectIds, original);

    public int Load(void* creature, void* resource, void* structure,
        int saveGame, int associate, int preserveIds, int copyObject, nint original)
        => _hook.Load(creature, resource, structure, saveGame, associate, preserveIds, copyObject, original);

    public uint ReadStats(void* stats, void* resource, void* structure, void* appearance,
        int saveGame, int playerCharacter, int copyObject, int loadObjectId, nint original)
        => _hook.ReadStats(stats, resource, structure, appearance, saveGame, playerCharacter, copyObject, loadObjectId, original);
}
