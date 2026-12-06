using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Economy;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Tests.Domain.Economy;

/// <summary>
/// The active market categories: the module-load handler copies the categories the player market says are active, in its order,
/// into the type list and the name list every market window binds to.
/// </summary>
[TestFixture]
public class MarketCategoryServiceTests
{
    public class ScriptedMarket : DispatchProxy
    {
        public Dictionary<MarketCategoryType, MarketCategoryAttribute> Active { get; set; } = new();

        public int Reads { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name != nameof(IPlayerMarketService.GetActiveCategories))
                throw new NotSupportedException(targetMethod.Name);

            Reads++;
            return Active;
        }
    }

    private ScriptedMarket _market = null!;
    private MarketCategoryService _service = null!;

    [SetUp]
    public void SetUp()
    {
        var market = DispatchProxy.Create<IPlayerMarketService, ScriptedMarket>();
        _market = (ScriptedMarket)(object)market;
        _market.Active = new Dictionary<MarketCategoryType, MarketCategoryAttribute>
        {
            [MarketCategoryType.Vibroblade] = new("Vibroblade", true),
            [MarketCategoryType.Spear] = new("Spear", true),
            [MarketCategoryType.Miscellaneous] = new("Miscellaneous", true),
        };
        _service = new MarketCategoryService(market);
    }

    [Test]
    public void A_new_service_asks_the_market_nothing_and_holds_no_category()
    {
        _market.Reads.Should().Be(0);
        _service.CategoryTypes.Should().BeEmpty();
        _service.Categories.Should().BeEmpty();
    }

    [Test]
    public void LoadCategories_keeps_the_active_categories_and_their_names_in_the_markets_order()
    {
        _service.LoadCategories();

        _service.CategoryTypes.Should().Equal(MarketCategoryType.Vibroblade, MarketCategoryType.Spear, MarketCategoryType.Miscellaneous);
        _service.Categories.Should().Equal("Vibroblade", "Spear", "Miscellaneous");
        _market.Reads.Should().Be(1);
    }

    [Test]
    public void Every_reader_gets_the_same_name_list()
    {
        _service.LoadCategories();

        _service.Categories.Should().BeSameAs(_service.Categories, "every market window binds its category names to the one list");
    }
}
