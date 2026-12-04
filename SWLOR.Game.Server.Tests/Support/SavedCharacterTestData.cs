#nullable enable
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The saved-character data service for a test: the container's own when a <see cref="FacadeContainer"/> is installed,
/// otherwise one whose ports do nothing (no stat rules to apply, no caches to fill), loaded by the test when it needs sizes.
/// </summary>
public static class SavedCharacterTestData
{
    /// <summary>A service with ports that do nothing and no data loaded.</summary>
    public static SavedCharacterDataService Create() => new(new NoEquipmentStatEffects(), new NoCacheWarmup());

    /// <summary>The installed container's service, or <see cref="Create"/> when no container is installed.</summary>
    public static ISavedCharacterDataService Current()
    {
        try
        {
            return GameServices.SavedCharacterData;
        }
        catch (ContainerNotBuiltException)
        {
            return Create();
        }
    }

    private sealed class NoEquipmentStatEffects : ISavedEquipmentStatEffects
    {
        public void Apply(SavedCharacter character, SavedItem item, ItemPropertyType type, int subtype, int amount, bool isAdding)
        {
        }
    }

    private sealed class NoCacheWarmup : ISavedCharacterCacheWarmup
    {
        public void FillCaches()
        {
        }
    }
}
