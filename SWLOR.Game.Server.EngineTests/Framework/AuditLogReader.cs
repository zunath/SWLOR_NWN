using System.Collections.Generic;
using System.IO;

namespace SWLOR.Game.Server.EngineTests.Framework
{
    /// <summary>
    /// Reads audit log files the server is still writing, so tests can check what a log group recorded.
    /// </summary>
    public static class AuditLogReader
    {
        /// <summary>
        /// Returns every line in a log group's files that contains the marker.
        /// </summary>
        /// <param name="loggerName">The log group's folder and file name, such as "Loot".</param>
        /// <param name="marker">Text that only the entries under test contain.</param>
        public static List<string> FindLines(string loggerName, string marker)
        {
            // The same path the log service writes to.
            var directory = ApplicationSettings.Get().LogDirectory + loggerName + "/";
            var lines = new List<string>();
            if (!Directory.Exists(directory))
                return lines;

            foreach (var file in Directory.GetFiles(directory, loggerName + "_*.log"))
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                for (var line = reader.ReadLine(); line != null; line = reader.ReadLine())
                {
                    if (line.Contains(marker))
                        lines.Add(line);
                }
            }

            return lines;
        }
    }
}
