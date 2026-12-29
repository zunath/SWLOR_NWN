using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Service.AbilityService;

/// <summary>
/// Native effects that leave a creature unable to start or keep using abilities: dazed, stunned,
/// asleep, paralyzed, petrified and knocked down creatures cannot use skills or feats.
/// </summary>
public static class AbilityIncapacitationPolicy
{
    public const string DenialMessage = "You cannot use an ability while incapacitated.";

    public static bool BlocksAbilityUse(EffectTypeScript effectType) => effectType is
        EffectTypeScript.Dazed or EffectTypeScript.Stunned or EffectTypeScript.Sleep or
        EffectTypeScript.Paralyze or EffectTypeScript.CutsceneParalyze or
        EffectTypeScript.Petrify or EffectTypeScript.Knockdown;
}
