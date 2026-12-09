using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Space;

/// <summary>
/// Unit tests of the examine details, a part of the space service: a ship module's description added to its item and the
/// perks a module or a ship requires added as item properties, for both examine handlers and for the direct call the examine
/// window makes. The engine and its plugins are fakes; the ship and module catalog is scripted.
/// </summary>
[TestFixture]
public class SpaceExamineServiceTests
{
    private const uint Module = 301;
    private const uint Ship = 302;
    private const uint Creature = 303;
    private const string ModuleTag = "probe_laser";
    private const string ShipTag = "probe_ship";

    private FakeNWScript _engine = null!;
    private FakeEventsPlugin _events = null!;
    private readonly List<IDisposable> _scopes = new();
    private readonly Dictionary<uint, string> _tags = new();
    private ScriptedProxy _space = null!;
    private SpaceExamineService _examine = null!;

    [SetUp]
    public void SetUp()
    {
        _tags.Clear();
        _tags[Module] = ModuleTag;
        _tags[Ship] = ShipTag;
        _tags[Creature] = ModuleTag;

        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetObjectType", args => (uint)args[0]! == Creature ? ObjectType.Creature : ObjectType.Item);
        _engine.SetReturnHandler("GetTag", args => _tags[(uint)args[0]!]);
        _engine.SetReturn("GetDescription", "A salvaged laser.");
        _engine.SetReturn("GetStringByStrRef", "Electronic Components 1");
        _engine.SetReturn("Get2DAString", "0");
        _scopes.Add(NWScriptRuntime.Override(_engine));
        _events = new FakeEventsPlugin();
        _events.SetReturnHandler("GetEventData", _ => "x");
        _scopes.Add(EventsPluginRuntime.Override(_events));

        var space = ScriptedProxy.Create<ISpaceService>(out _space);
        _space.On("IsRegisteredShipModule", args => (string)args[0]! == ModuleTag)
            .On("IsRegisteredShip", args => (string)args[0]! == ShipTag)
            .On("GetShipModuleDetailByItemTag", _ => new ShipModuleDetail
            {
                Description = "Deals 18 thermal DMG to your target.",
                RequiredPerks = new Dictionary<PerkType, int> { [PerkType.IntuitivePiloting] = 2 }
            })
            .On("GetShipDetailByItemTag", _ => new ShipDetail
            {
                RequiredPerks = new Dictionary<PerkType, int> { [PerkType.IntuitivePiloting] = 1 }
            });
        _examine = new SpaceExamineService(space);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var scope in _scopes)
            scope.Dispose();
        _scopes.Clear();
    }

    [Test]
    public void BuildShipModuleDescription_DropsAPlaceholderAndKeepsAnAuthoredText()
    {
        const string module = "Deals 18 thermal DMG to your target.";

        _examine.BuildShipModuleDescription("Electronic Components 1", "Electronic Components 1", module).Should().Be(module);
        _examine.BuildShipModuleDescription(null, "Electronic Components 1", module).Should().Be(module);
        _examine.BuildShipModuleDescription("A salvaged laser.\n", "Electronic Components 1", module).Should().Be("A salvaged laser.\n" + module);
    }

    [Test]
    public void ApplyExamineDetails_ForAModuleAddsItsDescriptionAndItsPerkRequirement()
    {
        _examine.ApplyExamineDetails(Module);

        _engine.CallsTo("SetDescription").Should().ContainSingle().Which.Arguments.Take(2)
            .Should().Equal(Module, "A salvaged laser.\nDeals 18 thermal DMG to your target.");
        _engine.CallsTo("ItemPropertyCustom").Should().ContainSingle().Which.Arguments.Skip(1).Take(2).Should().Equal((int)PerkType.IntuitivePiloting, 2);
    }

    [Test]
    public void ApplyExamineDetails_ForAShipAddsItsPerkRequirementAndNoDescription()
    {
        _examine.ApplyExamineDetails(Ship);

        _engine.CallsTo("SetDescription").Should().BeEmpty();
        _engine.CallsTo("ItemPropertyCustom").Should().ContainSingle().Which.Arguments.Skip(1).Take(2).Should().Equal((int)PerkType.IntuitivePiloting, 1);
    }

    [Test]
    public void ApplyExamineDetails_IgnoresACreatureAndAnUnregisteredTag()
    {
        _examine.ApplyExamineDetails(Creature);
        _tags[Module] = "something_else";
        _examine.ApplyExamineDetails(Module);

        _engine.CallsTo("SetDescription").Should().BeEmpty();
        _engine.CallsTo("ItemPropertyCustom").Should().BeEmpty();
    }

    [Test]
    public void TheTwoExamineHandlersReadTheExamineeAndApplyTheirOwnHalf()
    {
        _events.SetReturnHandler("GetEventData", _ => "module");
        _engine.SetReturnHandler("StringToObject", _ => Module);

        _examine.ExamineShipModuleItem();
        _engine.CallsTo("SetDescription").Should().ContainSingle("the module handler adds the description");
        _engine.CallsTo("ItemPropertyCustom").Should().ContainSingle();

        _engine.SetReturnHandler("StringToObject", _ => Ship);
        _examine.ExamineShipItem();
        _engine.CallsTo("ItemPropertyCustom").Should().HaveCount(2, "the ship handler adds the ship's perk");
        _engine.CallsTo("SetDescription").Should().ContainSingle("the ship handler adds no description");
    }
}
