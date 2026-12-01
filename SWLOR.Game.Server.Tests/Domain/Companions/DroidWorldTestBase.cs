using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Creature;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.NWScript.Enum.Item.Property;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// The shared world of the droid tests that run over a <see cref="DroidWorld"/>: the world, the droid instance with its part accessors, and
/// the helpers that configure the controller, summon the droid and read the saved record. <see cref="DroidServiceWorldTests"/> (the stay-part and
/// the spawn and inventory code), <see cref="DroidEventServiceTests"/> and <see cref="DroidDespawnServiceTests"/> derive from it.
/// </summary>
public abstract class DroidWorldTestBase
{
    protected const uint Invalid = DroidWorld.ObjectInvalid;

    protected DroidWorld _world = null!;
    protected TestDroid _service = null!;

    [SetUp]
    public void SetUp()
    {
        _world = new DroidWorld();
        _service = new TestDroid(_world);
        _service.Droids.CacheData();
    }

    [TearDown]
    public void TearDown() => _world.Dispose();

    protected ConstructedDroid Saved() => _service.Droids.LoadConstructedDroid(DroidWorld.Controller);

    protected void Self(uint obj) => _world.Engine.SetReturn("OBJECT_SELF", obj);

    protected void ConfigureController()
    {
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.Tier, 3);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.HP, 40);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.STM, 7);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.MGT, 11);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.PER, 12);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.VIT, 13);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.WIL, 14);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.AGI, 15);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.SOC, 16);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.ResistanceFire, 5);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.Armor, 2);
        _world.AddStat(DroidWorld.Controller, DroidStatSubType.Rifle, 4);
        _world.AddProperty(DroidWorld.Controller, ItemPropertyType.DroidPersonality, (int)DroidPersonalityType.Sarcastic, 0);
        _service.Droids.SaveConstructedDroid(DroidWorld.Controller, new ConstructedDroid { Name = "Beepy" });
    }

    protected uint SpawnConfigured()
    {
        ConfigureController();
        _service.Spawn.SpawnDroid(DroidWorld.Player, DroidWorld.Controller);
        _world.Locals.ClearCalls();
        _world.GuiCalls.Calls.ToList();
        return _world.Droid;
    }
}
