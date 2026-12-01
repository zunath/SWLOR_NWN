using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Companions;

/// <summary>
/// Answers Character's head scale port (<see cref="IHeadScaleAppearance"/>) by forwarding to <see cref="HelmetModelRenderer.SetHeadScale"/>,
/// which holds the base head scale of a helmet render. It takes no service.
/// </summary>
public sealed class HeadScaleAppearance : IHeadScaleAppearance
{
    public void SetHeadScale(uint creature, float scale) => HelmetModelRenderer.SetHeadScale(creature, scale);
}
