using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>A status effect that follows a temporary hit point pool and keeps what it was told the pool was trimmed to.</summary>
internal sealed class PoolTrackerStatusEffect : StatusEffectBase, ITemporaryHitPointPoolStatusEffect
{
    // The status effect catalog creates every effect type it finds without arguments; such an instance follows no pool.
    public PoolTrackerStatusEffect()
    {
    }

    public PoolTrackerStatusEffect(string key)
    {
        TemporaryHitPointPoolKey = key;
    }

    public override string Name => "Pool Tracker";
    public override EffectIconType Icon => default;
    public string TemporaryHitPointPoolKey { get; } = string.Empty;
    public List<(uint Creature, int Remaining)> Trims { get; } = new();

    public void OnTemporaryHitPointPoolTrimmed(uint creature, int remaining) => Trims.Add((creature, remaining));
}
