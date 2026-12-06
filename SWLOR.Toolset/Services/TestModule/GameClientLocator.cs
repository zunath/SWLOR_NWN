using SWLOR.Toolset.Domain.GameData.Resources;

namespace SWLOR.Toolset.Services.TestModule
{
    /// <summary>Finds the NWN:EE game client executable.</summary>
    public static class GameClientLocator
    {
        /// <summary>Client executables under an install root, in preference order.</summary>
        private static readonly string[] RelativeCandidates =
        {
            Path.Combine("bin", "win32", "nwmain.exe"),
            Path.Combine("bin", "linux-x86", "nwmain-linux"),
            Path.Combine("bin", "macos", "nwmain.app", "Contents", "MacOS", "nwmain")
        };

        /// <summary>The client inside an install root, or null when the root has none.</summary>
        public static string? FindInInstall(string? installRoot)
        {
            if (string.IsNullOrWhiteSpace(installRoot))
                return null;

            foreach (var candidate in RelativeCandidates)
            {
                var path = Path.Combine(installRoot, candidate);
                if (File.Exists(path))
                    return path;
            }

            return null;
        }

        /// <summary>
        /// The saved client path when it exists, else the client in the game installation the toolset
        /// already detects (Steam, GOG, Beamdog default locations, or the install override); null when
        /// neither yields one.
        /// </summary>
        public static string? Resolve(string? savedClientPath, string? installOverride)
        {
            if (!string.IsNullOrWhiteSpace(savedClientPath) && File.Exists(savedClientPath))
                return savedClientPath;

            string? install;
            try { install = NwnInstallLocator.Locate(installOverride); }
            catch (Exception) { install = null; }

            return FindInInstall(install);
        }
    }
}
