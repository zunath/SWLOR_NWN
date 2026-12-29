#nullable enable
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Items;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The droid inventory part with the one seam that reads the native engine: the generated ammunition flags, which the item snapshot and the
/// rejected-item return call. A test sets <see cref="Flags"/> to answer it.
/// </summary>
public sealed class TestDroidInventory : DroidInventoryService
{
    public TestDroidInventory(IItemService item, IDroidService droid)
        : base(item, droid, new HelmetModelRendererService(ScriptedProxy.Create<IRacialHeadScaleLimits>(out _)))
    {
    }

    public (bool Arrows, bool Bullets, bool Bolts)? Flags { get; set; }

    protected override (bool Arrows, bool Bullets, bool Bolts)? ReadGeneratedAmmunitionFlags(uint droid) => Flags;
}
