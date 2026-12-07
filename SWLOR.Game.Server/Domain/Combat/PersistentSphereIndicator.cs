using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Domain.Combat;

/// <summary>
/// The sphere a persistent area effect shows around its source while it lasts: one telegraph that is replaced when the
/// effect moves and cancelled when it ends. The effect hands in the telegraph service, so the indicator takes no service.
/// </summary>
public sealed class PersistentSphereIndicator
{
    private string _id = string.Empty;

    /// <summary>Shows a friendly sphere at <paramref name="location"/>, replacing the one already shown.</summary>
    public void Show(ITelegraphService telegraph, uint source, Location location, float radius, float durationSeconds)
    {
        Cancel(telegraph);

        if (!GetIsObjectValid(source) || !GetIsObjectValid(GetAreaFromLocation(location)))
        {
            Log.Write(
                LogGroup.Error,
                $"Skipped persistent sphere indicator: source={source}, radius={radius}, durationSeconds={durationSeconds}.");
            return;
        }

        _id = telegraph.CreateSphereTelegraph(
            source,
            GetPositionFromLocation(location),
            radius,
            durationSeconds,
            false,
            null,
            isPersistentAreaIndicator: true);
    }

    /// <summary>Removes the sphere when one is shown.</summary>
    public void Cancel(ITelegraphService telegraph)
    {
        if (string.IsNullOrWhiteSpace(_id))
            return;

        telegraph.CancelTelegraph(_id);
        _id = string.Empty;
    }
}
