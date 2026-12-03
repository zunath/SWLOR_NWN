#nullable enable
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Companions;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The droid instruction rules a droid test builds its controller reader with: the real rules over a perk service that answers nothing, so
/// a controller with no saved instructions reads as it always did, and one that names an instruction fails loudly instead of reaching a
/// container that was never built.
/// </summary>
public static class TestDroidInstructions
{
    public static IDroidInstructionsService Create() =>
        new DroidInstructionsService(
            ScriptedProxy.Create<IPerkService>(out _),
            ScriptedProxy.Create<IDroidInstructionsRegistry>(out _));
}
