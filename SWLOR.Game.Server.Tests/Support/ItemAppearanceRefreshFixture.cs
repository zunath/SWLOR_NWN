using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Items;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// Builds the item appearance refresh service for a test that needs Items' <see cref="IEquippedItemAppearance"/> port and
/// reaches no collaborator of it: every service it takes is a scripted proxy that answers nothing.
/// </summary>
public static class ItemAppearanceRefreshFixture
{
    public static ItemAppearanceRefreshService Create() => new(
        ScriptedProxy.Create<IDroidService>(out _),
        ScriptedProxy.Create<ITintMapApplyService>(out _),
        ScriptedProxy.Create<ITintMapModelResolverService>(out _),
        ScriptedProxy.Create<IRobeAppearanceService>(out _),
        ScriptedProxy.Create<INeckAppearanceService>(out _),
        ScriptedProxy.Create<IArmorPartAppearanceService>(out _),
        new EquippedItemAppearanceRelay());
}
