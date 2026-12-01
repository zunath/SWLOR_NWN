using System;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// The class each <see cref="StatusEffectKey"/> stands for. The content implements it (<c>StatusEffectKeyTable</c>) because only the
    /// content knows the effect classes; <see cref="StatusEffectCatalogService"/> answers <see cref="IStatusEffectTypeLookup"/> through it.
    /// </summary>
    public interface IStatusEffectKeyTable
    {
        /// <summary>The class a key stands for; <see cref="StatusEffectKey.Invalid"/> gives null and a value outside the enum throws <see cref="ArgumentOutOfRangeException"/>.</summary>
        Type GetStatusEffectType(StatusEffectKey key);
    }
}
