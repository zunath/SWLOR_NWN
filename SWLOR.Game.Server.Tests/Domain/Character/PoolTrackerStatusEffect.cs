using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>A status effect that follows a temporary hit point pool and keeps what it was told the pool was trimmed to.</summary>
internal sealed class PoolTrackerStatusEffect : StatusEffectBase, ITemporaryHitPointPoolStatusEffect
{
    private readonly string _key;

    public PoolTrackerStatusEffect(string key)
    {
        _key = key;
    }

    public override string Name => "Pool Tracker";
    public override EffectIconType Icon => default;
    public string TemporaryHitPointPoolKey => _key;
    public List<(uint Creature, int Remaining)> Trims { get; } = new();

    public void OnTemporaryHitPointPoolTrimmed(uint creature, int remaining) => Trims.Add((creature, remaining));
}
