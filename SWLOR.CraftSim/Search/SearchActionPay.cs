namespace SWLOR.CraftSim.Search
{
    /// <summary>What one action of a Search board pays in Gathering XP, as the game pays it (<c>SearchRules.AttemptXp</c>).</summary>
    public enum SearchActionPay : byte
    {
        /// <summary>An action that pays no XP.</summary>
        Nothing = 0,

        /// <summary>A Search or Dig Deeper that found nothing, or a Sift: a quarter of what the site pays.</summary>
        Quarter = 1,

        /// <summary>A Search or Dig Deeper that found something: what the site pays.</summary>
        Find = 2
    }
}
