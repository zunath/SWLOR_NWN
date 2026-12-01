using System;

namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// Turns a <see cref="StatusEffectKey"/> into the effect's <see cref="Type"/>, so game logic that must recognise a status effect
    /// names a key and not the class. The status services extend this, so a caller that holds one already has the lookup.
    /// </summary>
    public interface IStatusEffectTypeLookup
    {
        /// <summary>The class a key stands for, the same <see cref="Type"/> object every time; <see cref="StatusEffectKey.Invalid"/> gives null.</summary>
        Type GetStatusEffectType(StatusEffectKey key);
    }
}
