namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// The music category of a collectible song, as <see cref="IKeyItemSongLookup"/> tells the key item icons. The names and values are
    /// those of <c>MusicCategoryType</c>, which the music service converts from.
    /// </summary>
    public enum KeyItemSongCategory
    {
        Invalid = 0,
        Cantina = 1,
        Battle = 2,
        Theme = 3,
        Location = 4,
        Ambient = 5,
    }
}
