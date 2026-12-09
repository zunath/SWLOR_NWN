using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Items;

/// <summary>
/// Unit tests of the item display part: the icons, the economy flags and the legacy flag, over a recording engine fake
/// with a scripted world of items (<see cref="ItemWorld"/>). The part takes no service, and it answers the item cache's
/// questions (<see cref="IItemCacheInfo"/>) as itself.
/// </summary>
[TestFixture]
public class ItemDisplayServiceTests
{
    private const uint ItemA = 2001;
    private const uint ItemB = 2002;
    private const uint ItemC = 2004;

    private FakeNWScript _engine = null!;
    private ItemWorld _world = null!;
    private ItemDisplayService _service = null!;
    private IDisposable _scope = null!;
    private int _simpleModel;

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _ = new LocalVariables(_engine);
        _world = new ItemWorld(_engine);
        _simpleModel = 7;
        _engine.SetReturnHandler("GetItemAppearance", args => (ItemAppearanceType)args[1]! switch
        {
            ItemAppearanceType.SimpleModel => _simpleModel,
            ItemAppearanceType.WeaponModel => 2,
            _ => 1
        });
        _scope = NWScriptRuntime.Override(_engine);
        _service = new ItemDisplayService();
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    // ---- icons

    [Test]
    public void GetIconResref_UsesTheCloakIconWhenItExists()
    {
        _world.Add(ItemA, baseItem: BaseItem.Cloak);
        _world.Texture("iit_cloak", ResType.DDS);

        _service.GetIconResref(ItemA).Should().Be("iit_cloak");
        _service.HasInventoryIcon(ItemA).Should().BeTrue();
    }

    [Test]
    public void GetIconResref_TakesAScrollsIconFromItsCastSpellProperty()
    {
        _world.Add(ItemA, baseItem: BaseItem.SpellScroll);
        _world.AddProperty(ItemA, ItemPropertyType.DMG);
        _world.AddProperty(ItemA, ItemPropertyType.CastSpell, 12);
        _world.TwoDA("iprp_spells", "Icon", 12, "isp_fireball");
        _world.TwoDA("baseitems", "DefaultIcon", (int)BaseItem.SpellScroll, "iit_scroll");
        _world.Texture("isp_fireball");

        _service.GetIconResref(ItemA).Should().Be("isp_fireball");
    }

    [Test]
    public void GetIconResref_GivesAScrollWithoutACastSpellItsDefaultIcon()
    {
        _world.Add(ItemB, baseItem: BaseItem.EnchantedScroll);
        _world.TwoDA("baseitems", "DefaultIcon", (int)BaseItem.EnchantedScroll, "iit_scroll");
        _world.Texture("iit_scroll");

        _service.GetIconResref(ItemB).Should().Be("iit_scroll");
    }

    [Test]
    public void GetIconResref_BuildsASimpleModelIconFromItsItemClass()
    {
        _world.Add(ItemA, baseItem: BaseItem.MiscSmall);
        _world.TwoDA("baseitems", "ModelType", (int)BaseItem.MiscSmall, "0");
        _world.TwoDA("baseitems", "ItemClass", (int)BaseItem.MiscSmall, "MiscSm");
        _world.Texture("imiscsm_007");

        _service.GetIconResref(ItemA).Should().Be("imiscsm_007");
    }

    [TestCase(BaseItem.MiscSmall, "iit_smlmisc_")]
    [TestCase(BaseItem.MiscMedium, "iit_midmisc_")]
    [TestCase(BaseItem.MiscLarge, "iit_talmisc_")]
    [TestCase(BaseItem.MiscThin, "iit_thnmisc_")]
    public void GetIconResref_ChoosesThePrefixOfASimpleModelByItsSize(BaseItem baseItem, string prefix)
    {
        _world.Add(ItemA, baseItem: baseItem);
        _world.TwoDA("baseitems", "ModelType", (int)baseItem, "0");
        _world.TwoDA("baseitems", "DefaultIcon", (int)baseItem, "iinvalid_2x2");
        _world.Texture(prefix + "007");

        _service.GetIconResref(ItemA).Should().Be(prefix + "007");
    }

    [Test]
    public void GetIconResref_StripsTheNumberSuffixOfADefaultIconBeforeAddingTheModelNumber()
    {
        _world.Add(ItemA, baseItem: BaseItem.Gold);
        _world.TwoDA("baseitems", "ModelType", (int)BaseItem.Gold, "0");
        _world.TwoDA("baseitems", "DefaultIcon", (int)BaseItem.Gold, "iit_coin_001");
        _world.Texture("iit_coin_007");

        _service.GetIconResref(ItemA).Should().Be("iit_coin_007");
    }

    [Test]
    public void GetIconResref_FallsBackToTheDefaultIconAndThenToTheGenericOne()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);
        _world.TwoDA("baseitems", "DefaultIcon", (int)BaseItem.Longsword, "iwsword");

        _service.GetIconResref(ItemA).Should().Be("iit_smlmisc_001");
        _service.HasInventoryIcon(ItemA).Should().BeFalse("only the generic placeholder resolved");

        _world.Texture("iwsword_001");
        _service.GetIconResref(ItemA).Should().Be("iwsword_001", "some default icons keep a variant suffix the table omits");

        _world.Texture("iwsword");
        _service.GetIconResref(ItemA).Should().Be("iwsword");
        _service.HasInventoryIcon(ItemA).Should().BeTrue();
    }

    [Test]
    public void GetIconResref_NeverReturnsAnInvalidPlaceholderIcon()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword);
        _world.TwoDA("baseitems", "DefaultIcon", (int)BaseItem.Longsword, "iinvalid_2x2");
        _world.Texture("iinvalid_2x2");

        _service.GetIconResref(ItemA).Should().Be("iit_smlmisc_001");
    }

    [Test]
    public void GetIconLayers_GivesAThreePartWeaponOneIconPerModelPart()
    {
        _world.Add(ItemA, baseItem: BaseItem.Lightsaber);
        _world.TwoDA("baseitems", "ModelType", (int)BaseItem.Lightsaber, "2");
        _world.TwoDA("baseitems", "ItemClass", (int)BaseItem.Lightsaber, "WSwDg");
        foreach (var part in new[] { "b", "m", "t" })
            _world.Texture($"iwswdg_{part}_021");

        _service.GetIconLayers(ItemA).Should().Equal("iwswdg_b_021", "iwswdg_m_021", "iwswdg_t_021");
    }

    [Test]
    public void GetIconLayers_FallsBackToTheSingleIconWhenAPartIsMissingAndForOtherItems()
    {
        _world.Add(ItemA, baseItem: BaseItem.Lightsaber);
        _world.TwoDA("baseitems", "ModelType", (int)BaseItem.Lightsaber, "2");
        _world.TwoDA("baseitems", "ItemClass", (int)BaseItem.Lightsaber, "WSwDg");
        _world.TwoDA("baseitems", "DefaultIcon", (int)BaseItem.Lightsaber, "iwswdg_b_001");
        _world.Texture("iwswdg_b_021");
        _world.Texture("iwswdg_b_001");

        _service.GetIconLayers(ItemA).Should().Equal("iwswdg_b_001");

        _world.TwoDA("baseitems", "ItemClass", (int)BaseItem.Lightsaber, "");
        _service.GetIconLayers(ItemA).Should().Equal(new[] { "iwswdg_b_001" }, "without an item class there are no part icons");

        _world.Add(ItemB, baseItem: BaseItem.Longsword);
        _world.TwoDA("baseitems", "DefaultIcon", (int)BaseItem.Longsword, "iwsword");
        _world.Texture("iwsword");
        _service.GetIconLayers(ItemB).Should().Equal("iwsword");
    }

    // ---- economy

    [Test]
    public void IsEconomyRestricted_ChecksTheNoEconomyFlagTheNameTheBaseItemAndTheIcon()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword, name: "Basic Longsword");
        _world.TwoDA("baseitems", "DefaultIcon", (int)BaseItem.Longsword, "iwsword");
        _world.Texture("iwsword");

        _service.IsEconomyRestricted(ItemA).Should().BeFalse();

        _engine.SetLocalInt(ItemA, ItemService.NoEconomyVariable, 1);
        _service.IsEconomyRestricted(ItemA).Should().BeTrue("a blueprint can opt out of the economy");
    }

    [Test]
    public void IsEconomyRestricted_HidesNpcGearCreatureItemsAndItemsWithoutARealIcon()
    {
        _world.Add(ItemA, baseItem: BaseItem.Longsword, name: "[NPC] Longsword");
        _world.Add(ItemB, baseItem: BaseItem.CreatureItem, name: "Skin");
        _world.Add(ItemC, baseItem: BaseItem.Longsword, name: "Plain Longsword");

        _service.IsEconomyRestricted(ItemA).Should().BeTrue();
        _service.IsEconomyRestricted(ItemB).Should().BeTrue();
        _service.IsEconomyRestricted(ItemC).Should().BeTrue("it has no real inventory icon");
    }

    [Test]
    public void TheDataOnlyEconomyChecksAreTheOnesTheModuleEditorUses()
    {
        _service.IsEconomyRestricted(BaseItem.Longsword, "Basic Longsword", false, true).Should().BeFalse();
        _service.IsEconomyRestricted(BaseItem.Longsword, "Basic Longsword", true, true).Should().BeTrue();
        _service.IsEconomyRestricted(BaseItem.Longsword, "Basic Longsword", false, false).Should().BeTrue();
        _service.IsEconomyRestricted(BaseItem.CompanionPowerGlove, "Glove", false, true).Should().BeTrue();
        _service.IsEconomyRestricted(BaseItem.Longsword, "(NPC 2) Sword", false, true).Should().BeTrue();
        _service.IsEconomyRestrictedName("  [npc] Sword").Should().BeTrue();
        _service.IsEconomyRestrictedName("Sword").Should().BeFalse();
    }

    // ---- the legacy flag

    [Test]
    public void TheItemTagFlagsAreReadFromTheItem()
    {
        _world.Add(ItemA, "LEGACY_ITEM");
        _world.Add(ItemB, "OTHER");

        _service.IsLegacyItem(ItemA).Should().BeTrue();
        _service.IsLegacyItem(ItemB).Should().BeFalse();
    }

    // ---- the item cache's questions

    [Test]
    public void Each_read_is_the_item_services_answer_for_that_item()
    {
        _world.Add(ItemA, "LEGACY_ITEM", BaseItem.Longsword, name: "Basic Longsword");
        _world.TwoDA("baseitems", "DefaultIcon", (int)BaseItem.Longsword, "iwsword");
        _world.Texture("iwsword");
        _world.Add(ItemB, "OTHER", BaseItem.Longsword, name: "[NPC] Longsword");
        IItemCacheInfo info = _service;

        foreach (var item in new[] { ItemA, ItemB })
        {
            info.GetIconResref(item).Should().Be(_service.GetIconResref(item));
            info.IsLegacyItem(item).Should().Be(_service.IsLegacyItem(item));
            info.IsEconomyRestricted(item).Should().Be(_service.IsEconomyRestricted(item));
        }

        info.GetIconResref(ItemA).Should().Be("iwsword");
        info.IsLegacyItem(ItemA).Should().BeTrue();
        info.IsEconomyRestricted(ItemA).Should().BeFalse();
        info.IsEconomyRestricted(ItemB).Should().BeTrue();
    }

    [Test]
    public void The_container_answers_the_item_cache_interface_with_the_display_part()
    {
        var host = new ContainerHost();
        CompositionRoot.Build(host);

        typeof(IItemDisplayService).Should().BeAssignableTo<IItemCacheInfo>();
        host.Provider.GetRequiredService<IItemCacheInfo>().Should().BeOfType<ItemDisplayService>()
            .And.BeSameAs(host.Provider.GetRequiredService<IItemDisplayService>());
    }
}
