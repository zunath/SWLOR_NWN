using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.World;

namespace SWLOR.Game.Server.Tests.Domain.Items;

/// <summary>
/// The icon of a key item over stand-ins for the two ports the field notes and the music answer. The icon files themselves, the
/// counts per category and their uniqueness are checked by <c>KeyItemIconTests</c> against the whole catalog.
/// </summary>
[TestFixture]
public class KeyItemIconServiceTests
{
    private Lookups _lookups = null!;

    [SetUp]
    public void SetUp() => _lookups = new Lookups();

    private KeyItemIconService Service => new(_lookups, _lookups);

    [Test]
    public void An_inactive_key_item_has_no_icon()
    {
        var inactive = Enum.GetValues<KeyItemType>().First(type => !Attribute(type).IsActive);

        Service.GetIconResref(inactive).Should().BeEmpty();
    }

    [TestCase(KeyItemCategoryType.QuestItems)]
    [TestCase(KeyItemCategoryType.Documents)]
    [TestCase(KeyItemCategoryType.Keys)]
    public void A_quest_item_document_or_key_has_an_icon_of_its_own_numbered_by_its_id(KeyItemCategoryType category)
    {
        var keyItem = ActiveOf(category).First();

        Service.GetIconResref(keyItem).Should().Be($"iki_{(int)keyItem:D4}");
    }

    [TestCase("Orbit", "iki_map_orbit")]
    [TestCase("Ruin", "iki_map_ruins")]
    [TestCase("Cavern", "iki_map_cavern")]
    [TestCase("Facility", "iki_map_facility")]
    [TestCase("Outpost", "iki_map_settle")]
    public void A_map_takes_the_icon_its_name_points_at(string namePart, string expected)
    {
        var map = ActiveOf(KeyItemCategoryType.Maps).First(type => type.ToString().Contains(namePart, StringComparison.OrdinalIgnoreCase));

        Service.GetIconResref(map).Should().Be(expected);
    }

    [Test]
    public void Every_active_map_takes_one_of_the_six_map_icons()
    {
        ActiveOf(KeyItemCategoryType.Maps).Select(map => Service.GetIconResref(map)).Should().OnlyContain(resref => KeyItemIconService.MapIconResrefs.Contains(resref));
    }

    [Test]
    public void A_field_note_alternates_between_two_icons_by_the_parity_of_its_id_within_its_acquisition()
    {
        var notes = ActiveOf(KeyItemCategoryType.FieldNotes).ToList();
        var even = notes.First(type => (int)type % 2 == 0);
        var odd = notes.First(type => (int)type % 2 != 0);

        Expect(even, KeyItemFieldNoteAcquisition.Store, "iki_fn_guide");
        Expect(odd, KeyItemFieldNoteAcquisition.Store, "iki_fn_datapad");
        Expect(even, KeyItemFieldNoteAcquisition.RareSpawnDrop, "iki_fn_journal");
        Expect(odd, KeyItemFieldNoteAcquisition.RareSpawnDrop, "iki_fn_holo");
        Expect(even, KeyItemFieldNoteAcquisition.BossDrop, "iki_fn_dossier");
        Expect(odd, KeyItemFieldNoteAcquisition.BossDrop, "iki_fn_restrict");
    }

    [Test]
    public void A_field_note_nothing_registered_is_an_error_that_names_the_key_item()
    {
        var note = ActiveOf(KeyItemCategoryType.FieldNotes).First();

        var icon = () => Service.GetIconResref(note);

        icon.Should().Throw<InvalidOperationException>().WithMessage($"Field note key item '{note}' is not registered.");
    }

    [Test]
    public void A_field_note_with_an_acquisition_that_has_no_icon_is_an_error_that_names_it()
    {
        var note = ActiveOf(KeyItemCategoryType.FieldNotes).First();
        _lookups.Notes[note] = KeyItemFieldNoteAcquisition.Invalid;

        var icon = () => Service.GetIconResref(note);

        icon.Should().Throw<InvalidOperationException>()
            .WithMessage($"Field note key item '{note}' has invalid acquisition type 'Invalid'.");
    }

    [Test]
    public void A_song_takes_one_icon_per_music_category()
    {
        var song = ActiveOf(KeyItemCategoryType.Music).First();

        Expect(song, KeyItemSongCategory.Cantina, "iki_mus_cant");
        Expect(song, KeyItemSongCategory.Battle, "iki_mus_batl");
        Expect(song, KeyItemSongCategory.Theme, "iki_mus_theme");
        Expect(song, KeyItemSongCategory.Location, "iki_mus_place");
        Expect(song, KeyItemSongCategory.Ambient, "iki_mus_ambi");
    }

    [Test]
    public void A_song_nothing_catalogs_is_an_error_that_names_the_key_item()
    {
        var song = ActiveOf(KeyItemCategoryType.Music).First();

        var icon = () => Service.GetIconResref(song);

        icon.Should().Throw<InvalidOperationException>().WithMessage($"Music key item '{song}' is not in the song catalog.");
    }

    [Test]
    public void A_song_with_a_category_that_has_no_icon_is_an_error_that_names_it()
    {
        var song = ActiveOf(KeyItemCategoryType.Music).First();
        _lookups.Songs[song] = KeyItemSongCategory.Invalid;

        var icon = () => Service.GetIconResref(song);

        icon.Should().Throw<InvalidOperationException>().WithMessage($"Music key item '{song}' has invalid category 'Invalid'.");
    }

    [Test]
    public void The_port_enums_carry_the_names_and_values_of_the_enums_the_services_convert_from()
    {
        Names<KeyItemFieldNoteAcquisition>().Should().Equal(Names<FieldNoteAcquisitionType>());
        Names<KeyItemSongCategory>().Should().Equal(Names<MusicCategoryType>());
    }

    [Test]
    public void The_icon_resrefs_fit_a_resource_name_and_the_default_is_listed_nowhere_else()
    {
        var all = KeyItemIconService.FieldNoteIconResrefs.Concat(KeyItemIconService.MapIconResrefs)
            .Concat(KeyItemIconService.MusicIconResrefs).ToList();

        all.Should().OnlyHaveUniqueItems().And.OnlyContain(resref => resref.Length <= 16);
        all.Should().NotContain(KeyItemIconService.Default);
    }

    private void Expect(KeyItemType keyItem, KeyItemFieldNoteAcquisition acquisition, string resref)
    {
        _lookups.Notes[keyItem] = acquisition;
        Service.GetIconResref(keyItem).Should().Be(resref, $"{keyItem} is a {acquisition} note");
    }

    private void Expect(KeyItemType keyItem, KeyItemSongCategory category, string resref)
    {
        _lookups.Songs[keyItem] = category;
        Service.GetIconResref(keyItem).Should().Be(resref, $"{keyItem} is a {category} song");
    }

    private static IEnumerable<KeyItemType> ActiveOf(KeyItemCategoryType category) =>
        Enum.GetValues<KeyItemType>().Where(type => Attribute(type).IsActive && Attribute(type).Category == category);

    private static KeyItemAttribute Attribute(KeyItemType type) =>
        typeof(KeyItemType).GetField(type.ToString())!.GetCustomAttribute<KeyItemAttribute>()!;

    private static List<string> Names<TEnum>()
        where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Select(value => $"{value}={Convert.ToInt32(value)}").ToList();

    private sealed class Lookups : IKeyItemFieldNoteLookup, IKeyItemSongLookup
    {
        public Dictionary<KeyItemType, KeyItemFieldNoteAcquisition> Notes { get; } = new();

        public Dictionary<KeyItemType, KeyItemSongCategory> Songs { get; } = new();

        public bool TryGetFieldNoteAcquisition(KeyItemType keyItem, out KeyItemFieldNoteAcquisition acquisition) =>
            Notes.TryGetValue(keyItem, out acquisition);

        public bool TryGetSongCategory(KeyItemType keyItem, out KeyItemSongCategory category) =>
            Songs.TryGetValue(keyItem, out category);
    }
}
