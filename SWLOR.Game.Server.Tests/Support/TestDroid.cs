#nullable enable
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Gameplay;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.UI;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The droid instance, built either over a <see cref="DroidWorld"/> (the neighbours are its recording stand-ins) or over the facade forwarders
/// with a scripted window service. The seam of the code that reads the generated ammunition is on <see cref="TestDroidInventory"/>, the
/// inventory part. This class is the stay-part: the controller data and the constructed droid.
/// <para>
/// <see cref="Droids"/>, <see cref="Spawn"/>, <see cref="Inventory"/>, <see cref="Events"/>, <see cref="Despawn"/> and <see cref="Restore"/> are the
/// part accessors of the split (DR-1 to DR-6): each is the one instance until its part moves, and a test calls a member on the accessor of the part
/// that owns it, so the pull request that moves the part changes what the accessor returns and no test. <see cref="Spawn"/>,
/// <see cref="Inventory"/>, <see cref="Events"/>, <see cref="Despawn"/> and <see cref="Restore"/> are the real parts, built over this instance and the
/// world's recording stand-ins.
/// </para>
/// </summary>
public sealed class TestDroid : DroidService
{
    /// <summary>The planned restart the despawn part reads: a test sets <see cref="TestServerRestart.IsRestarting"/> to stand in for a restart that has started.</summary>
    public TestServerRestart Restart { get; } = new();

    public TestDroid(DroidWorld world)
        : base(world.Item, TestDroidInstructions.Create())
    {
        Inventory = new TestDroidInventory(world.Item, this);
        Restore = new DroidRestoreService(world.Race, world.Glove, world.Twin, world.Diagnostics, world.Recorder, this, Inventory);
        Spawn = new DroidSpawnService(world.Gui, world.Stat, world.Resistance, world.Perk, world.Ai, this, Restore);
        Events = new DroidEventService(world.Companion, world.Stat, world.StatusEffect, world.Gui, this, Inventory);
        Despawn = new DroidDespawnService(world.Companion, world.Recast, world.Gui, this, Inventory,
            Restart);
    }

    public TestDroid(IGuiService gui)
        : base(FacadeForwarder.For<IItemInventoryService>(), TestDroidInstructions.Create())
    {
        Inventory = new TestDroidInventory(FacadeForwarder.For<IItemInventoryService>(), this);
        Restore = new DroidRestoreService(
            FacadeForwarder.For<IRaceService>(),
            FacadeForwarder.For<IPowerGloveEquipmentService>(),
            FacadeForwarder.For<ITwinPistolEquipmentService>(),
            FacadeForwarder.For<IDroidEquipmentDiagnosticsService>(),
            FacadeForwarder.For<ICombatRecorderService>(),
            this,
            Inventory);
        Spawn = new DroidSpawnService(
            gui,
            FacadeForwarder.For<ICreatureStatService>(),
            FacadeForwarder.For<IResistanceService>(),
            FacadeForwarder.For<IPerkGrantedFeatService>(),
            FacadeForwarder.For<IAIService>(),
            this,
            Restore);
        Events = new DroidEventService(FacadeForwarder.For<ICompanionControlService>(), FacadeForwarder.For<ICreatureStatService>(),
            FacadeForwarder.For<IStatusEffectApplicationService>(), gui, this, Inventory);
        Despawn = new DroidDespawnService(FacadeForwarder.For<ICompanionControlService>(), FacadeForwarder.For<IRecastService>(), gui, this, Inventory,
            Restart);
    }

    /// <summary>DR-1, the stay-part: the controller data, the constructed droid and the item details.</summary>
    public TestDroid Droids => this;

    /// <summary>DR-2: summoning a droid: the real <see cref="DroidSpawnService"/> over this instance and <see cref="Restore"/>.</summary>
    public IDroidSpawnService Spawn { get; }

    /// <summary>DR-3: the inventory sync and the saved item snapshot: the real <see cref="DroidInventoryService"/> over this instance, with the ammunition seam.</summary>
    public TestDroidInventory Inventory { get; }

    /// <summary>DR-4: the droid event handlers, the assembly terminal and the appearance edit: the real <see cref="DroidEventService"/> over this instance.</summary>
    public IDroidEventService Events { get; }

    /// <summary>DR-5: despawn, the player exit and death: the real <see cref="DroidDespawnService"/> over this instance.</summary>
    public IDroidDespawnService Despawn { get; }

    /// <summary>DR-6: restoring the saved equipment, inventory and appearance: the real <see cref="DroidRestoreService"/> over this instance.</summary>
    public IDroidRestoreService Restore { get; }
}
