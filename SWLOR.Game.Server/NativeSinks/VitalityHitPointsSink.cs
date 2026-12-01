using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Native;

namespace SWLOR.Game.Server.NativeSinks;

/// <summary>
/// Gives player Vitality its half-level HP contribution at odd scores. The seven hooks forward to
/// <see cref="VitalityHitPointsHook"/>, which holds each player's cached Vitality state and the stats being destroyed.
/// </summary>
public sealed unsafe class VitalityHitPointsSink : IVitalityHitPointsSink
{
    private readonly VitalityHitPointsHook _hook;

    public VitalityHitPointsSink(VitalityHitPointsHook hook)
    {
        _hook = hook;
    }

    public short GetMaximum(void* pointer, int includeToughness, nint original)
        => _hook.GetMaximum(pointer, includeToughness, original);

    public void SetBase(void* pointer, byte score, int recalculateHP, nint original)
        => _hook.SetBase(pointer, score, recalculateHP, original);

    public void ApplyEffect(void* objectPointer, void* effectPointer, int loading, int initial, nint original)
        => _hook.ApplyEffect(objectPointer, effectPointer, loading, initial, original);

    public void RemoveEffect(void* objectPointer, void* effectPointer, nint original)
        => _hook.RemoveEffect(objectPointer, effectPointer, original);

    public int RemoveEffectById(void* objectPointer, ulong id, nint original)
        => _hook.RemoveEffectById(objectPointer, id, original);

    public sbyte CalculateModifier(void* pointer, byte score, nint original)
        => _hook.CalculateModifier(pointer, score, original);

    public void DestroyStats(void* pointer, nint original)
        => _hook.DestroyStats(pointer, original);
}
