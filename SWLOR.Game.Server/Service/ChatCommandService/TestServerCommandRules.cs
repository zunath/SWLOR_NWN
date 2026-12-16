using SWLOR.Game.Server.Enumeration;

namespace SWLOR.Game.Server.Service.ChatCommandService
{
    /// <summary>Where the test-server shortcut commands exist.</summary>
    public static class TestServerCommandRules
    {
        /// <summary>
        /// Only an explicitly named test or development server gets them. Production never registers them, and neither does
        /// an unset or mistyped environment.
        /// </summary>
        public static bool IsAvailable(ServerEnvironmentType environment, bool environmentIsExplicit)
        {
            return environmentIsExplicit &&
                   environment is ServerEnvironmentType.Test or ServerEnvironmentType.Development;
        }
    }
}
