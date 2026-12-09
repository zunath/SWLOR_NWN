using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.World;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// A crafting instance for a test that needs only the recipe cache and the item property rules: the database is in
/// memory and the neighbouring services are scripted stand-ins that answer nothing, so a call that reaches one fails.
/// </summary>
public static class CraftServices
{
    public static CraftService Create(IDBService? db = null, IPerkService? perk = null) => new(
        ScriptedProxy.Create<ICacheService>(out _),
        db ?? new InMemoryDBService(),
        ScriptedProxy.Create<IItemInventoryService>(out _),
        new CraftEnhancementPropertyService(FacadeForwarder.For<IResistanceService>()),
        FacadeForwarder.For<ISkillService>(),
        FacadeForwarder.For<ISkillXPService>(),
        FacadeForwarder.For<ICraftRankMilestonesService>(),
        FacadeForwarder.For<INamedAnimationService>(),
        FacadeForwarder.For<ICraftEnhancementReaderService>(),
        perk ?? FacadeForwarder.For<IPerkService>());

    /// <summary>The enhancement item property builders, whose resistance encoding reaches the installed container.</summary>
    public static CraftEnhancementPropertyService CreateEnhancementProperties() => new(FacadeForwarder.For<IResistanceService>());
}
