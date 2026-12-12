using System.Collections.Generic;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.ChatCommandService;
using SWLOR.Game.Server.Service.GuiService;

namespace SWLOR.Game.Server.Feature.ChatCommandDefinition
{
    /// <summary>
    /// Test-server shortcut for Capital construction: moves the caller's job clock back some days and settles it through the real
    /// rules, so a multi-day build can be checked in minutes. It exists only on a server whose SWLOR_ENVIRONMENT is explicitly test (every
    /// player) or dev (Admin); production never registers it, and neither does an unset or mistyped environment.
    /// </summary>
    public class ShipyardTestChatCommand : IChatCommandListDefinition
    {
        public const int MaxDays = 30;

        private readonly ChatCommandBuilder _builder = new();

        public Dictionary<string, ChatCommandDetail> BuildChatCommands()
        {
            var settings = ApplicationSettings.Get();
            return BuildChatCommands(settings.ServerEnvironment, settings.ServerEnvironmentIsExplicit);
        }

        public Dictionary<string, ChatCommandDetail> BuildChatCommands(ServerEnvironmentType environment, bool environmentIsExplicit)
        {
            if (!IsAvailable(environment, environmentIsExplicit))
                return new Dictionary<string, ChatCommandDetail>();

            ShipyardDay();

            return _builder.Build();
        }

        /// <summary>Only an explicitly named test or development server gets this command.</summary>
        public static bool IsAvailable(ServerEnvironmentType environment, bool environmentIsExplicit)
        {
            return environmentIsExplicit &&
                   environment is ServerEnvironmentType.Test or ServerEnvironmentType.Development;
        }

        /// <summary>The days the command moves: 1 without an argument, else a whole number from 1 to <see cref="MaxDays"/>.</summary>
        public static bool TryParseDays(string[] args, out int days)
        {
            if (args == null || args.Length == 0 || string.IsNullOrWhiteSpace(args[0]))
            {
                days = 1;
                return true;
            }

            return int.TryParse(args[0].Trim(), out days) && days >= 1 && days <= MaxDays;
        }

        private void ShipyardDay()
        {
            _builder.Create("shipyardday")
                .Description($"Test server: moves your Capital construction back a day (or /shipyardday n, up to {MaxDays}) and settles it.")
                .Permissions(AuthorizationLevel.Admin)
                .AvailableToAllOnTestEnvironment()
                .Validate((user, args) => TryParseDays(args, out _)
                    ? string.Empty
                    : $"Give a whole number of days from 1 to {MaxDays}, such as /shipyardday 3.")
                .Action((user, target, location, args) =>
                {
                    TryParseDays(args, out var days);
                    SendMessageToPC(user, CapitalConstruction.ShiftForTest(user, days));

                    // The open window would keep showing the old progress.
                    Gui.CloseWindow(user, GuiWindowType.CapitalConstruction, user);
                });
        }
    }
}
