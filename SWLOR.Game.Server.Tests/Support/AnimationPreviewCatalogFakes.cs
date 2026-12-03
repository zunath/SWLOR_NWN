#nullable enable
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The animation preview catalog built over stand-ins that answer nothing, for a fixture without a container whose tests search
/// entries they build themselves (<c>CreateEntries</c> is static, and a search of given entries reads no service).
/// </summary>
public static class AnimationPreviewCatalogFakes
{
    public static AnimationPreviewCatalogService Create() => new(
        ScriptedProxy.Create<IAbilityCatalog>(out _),
        ScriptedProxy.Create<IAuthorizationService>(out _),
        ScriptedProxy.Create<INamedAnimationService>(out _),
        ScriptedProxy.Create<IPerkService>(out _));
}
