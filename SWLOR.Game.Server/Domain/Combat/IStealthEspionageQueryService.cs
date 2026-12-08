using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The stealth reads Espionage infiltration makes: a granted stealth window and Cloud Mind's blocked detection. A part of
    /// stealth that takes only the stat service, so infiltration reads it without reaching the stealth detection.
    /// </summary>
    public interface IStealthEspionageQueryService : IEspionageStealthQuery
    {
    }
}
