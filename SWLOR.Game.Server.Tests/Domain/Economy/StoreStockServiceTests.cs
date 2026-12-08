using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Economy;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Economy;

/// <summary>
/// The store list of <see cref="StoreStockService"/> outside the boot handlers (which <c>StoreManagementBootTests</c> drive on a
/// scripted module): a new service holds no store and calls no engine, and a hot reload from a build that still kept the list on
/// <c>StoreManagement</c> hands it to the service.
/// </summary>
[TestFixture]
public class StoreStockServiceTests
{
    private const string FormerOwner = "SWLOR.Game.Server.Feature.StoreManagement";

    [Test]
    public void The_constructor_makes_no_engine_call_and_holds_no_store()
    {
        var engine = new FakeNWScript();
        using var scope = NWScriptRuntime.Override(engine);

        var service = new StoreStockService();

        service.Stores.Should().BeEmpty();
        engine.Calls.Should().BeEmpty();
    }

    [Test]
    public void A_build_that_kept_the_store_list_on_StoreManagement_hands_it_to_the_service()
    {
        var carrier = new ReloadStateCarrier(typeof(StoreStockService).Assembly);
        var store = new Dictionary<string, string>
        {
            // What the older build wrote for its static list: the same field name under the old class's key.
            [ReloadStateCarrier.KeyPrefix + FormerOwner] = "{\"_stores\":[201,203]}",
        };
        var newBuild = new StoreStockService();
        StoresList(newBuild).Add(204u);

        carrier.Invoking(c => c.AdoptAll(type => type == typeof(StoreStockService) ? newBuild : null,
            key => store.TryGetValue(key, out var text) ? text : null)).Should().NotThrow();

        newBuild.Stores.Should().Equal(new[] { 201u, 203u }, "the carried list replaces what the rerun found");
        StoresField().GetCustomAttribute<ReloadCarriedFromAttribute>()!.FormerOwner.Should().Be(FormerOwner);
        StoresField().GetCustomAttribute<ReloadStateAttribute>()!.Kind.Should().Be(ReloadStateKind.Carried);
    }

    private static FieldInfo StoresField() =>
        typeof(StoreStockService).GetField("_stores", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static List<uint> StoresList(StoreStockService service) => (List<uint>)StoresField().GetValue(service)!;
}
