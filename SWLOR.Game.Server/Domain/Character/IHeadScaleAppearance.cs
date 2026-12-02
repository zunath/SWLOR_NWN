namespace SWLOR.Game.Server.Domain.Character;

/// <summary>
/// Setting the scale of a creature's head. Character owns it so the login effects can apply the saved head scale without naming
/// Companions, which answers it through <c>HeadScaleAppearance</c>; static code reaches it through <c>GameServices.HeadScaleAppearance</c>.
/// </summary>
public interface IHeadScaleAppearance
{
    /// <summary>Scales the creature's head, keeping the base scale a helmet render projects from.</summary>
    void SetHeadScale(uint creature, float scale);
}
