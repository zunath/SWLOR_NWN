namespace SWLOR.Game.Server.Service.AnimationService;

/// <summary>What a player's pistol shot plays when the hands do not hold the pistol its clip was authored for.</summary>
public enum PistolShotFallback
{
    /// <summary>The authored clip plays, or the ability is not a pistol shot.</summary>
    None,
    /// <summary>A rifle or cannon fires its own native shot.</summary>
    RifleShot,
    /// <summary>A melee weapon or bare hands use the mismatched-grip cast gesture.</summary>
    CastGesture
}
