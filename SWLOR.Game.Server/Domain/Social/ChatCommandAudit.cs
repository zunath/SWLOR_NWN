using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Core;
using System.Collections.Generic;
using SWLOR.Game.Server.Enumeration;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Domain.Social
{
    /// <summary>
    /// Writes the staff chat command audit log: each staff command that runs, who ran it and through which
    /// character (their player character, their DM avatar, or a possessed creature), where they stood, and what it targeted.
    /// </summary>
    public static class ChatCommandAudit
    {
        /// <summary>
        /// Staff commands are the ones players cannot run on the live server. Some are open to everyone on the test
        /// server and are still recorded there.
        /// </summary>
        /// <param name="command">The command about to run.</param>
        public static bool IsAudited(ChatCommandDetail command)
        {
            return !command.Authorization.HasFlag(AuthorizationLevel.Player);
        }

        /// <summary>
        /// Rebuilds the command as it was typed, with its arguments.
        /// </summary>
        /// <param name="commandName">The command's name, without the slash.</param>
        /// <param name="args">The arguments the user typed.</param>
        public static string FormatCommand(string commandName, IReadOnlyCollection<string> args)
        {
            return args.Count == 0
                ? $"/{commandName}"
                : $"/{commandName} {string.Join(" ", args)}";
        }

        /// <summary>
        /// Builds the audit entry for a command that is about to run.
        /// </summary>
        /// <param name="commandName">The command's name, without the slash.</param>
        /// <param name="args">The arguments the user typed.</param>
        /// <param name="authorization">The user's authorization level.</param>
        /// <param name="user">The player, DM avatar, or DM-possessed creature running the command.</param>
        /// <param name="target">The object the user clicked, or OBJECT_INVALID.</param>
        /// <param name="targetLocation">The spot the user clicked, or a location that was never set.</param>
        public static string BuildEntry(
            string commandName,
            IReadOnlyCollection<string> args,
            AuthorizationLevel authorization,
            uint user,
            uint target,
            Location targetLocation)
        {
            var entry = $"{FormatCommand(commandName, args)}" +
                        $" | User: {AuditDescription.DescribeActor(user)}" +
                        $" | Authorization: {authorization}" +
                        $" | User location: {AuditDescription.DescribePlace(user)}" +
                        $" | Target: {AuditDescription.DescribeObject(target)}";

            // A click on bare ground targets the area itself, or nothing, so the clicked spot is what identifies it.
            var targetsObject = GetIsObjectValid(target) && GetArea(target) != target;
            var hasLocation = targetLocation != null && targetLocation.Handle != IntPtr.Zero;
            if (!targetsObject && hasLocation)
            {
                entry += $" | Target location: {AuditDescription.DescribeLocation(targetLocation)}";
            }

            return entry;
        }

        /// <summary>
        /// Records a command that is about to run. A failure to describe it is logged as an error and never stops the command.
        /// </summary>
        /// <param name="commandName">The command's name, without the slash.</param>
        /// <param name="args">The arguments the user typed.</param>
        /// <param name="authorization">The user's authorization level.</param>
        /// <param name="user">The player, DM avatar, or DM-possessed creature running the command.</param>
        /// <param name="target">The object the user clicked, or OBJECT_INVALID.</param>
        /// <param name="targetLocation">The spot the user clicked, or a location that was never set.</param>
        public static void Write(
            string commandName,
            IReadOnlyCollection<string> args,
            AuthorizationLevel authorization,
            uint user,
            uint target,
            Location targetLocation)
        {
            try
            {
                Log.Write(LogGroup.ChatCommand, BuildEntry(commandName, args, authorization, user, target, targetLocation));
            }
            catch (Exception ex)
            {
                Log.Write(LogGroup.Error, $"Could not write the chat command audit entry for /{commandName}: {ex}");
            }
        }
    }
}
