using System.Runtime.InteropServices;
using SWLOR.Toolset.Domain.GameData.Resources;

namespace SWLOR.Toolset.Services.TestModule
{
    /// <summary>Finds the NWN:EE game client executable.</summary>
    public static class GameClientLocator
    {
        /// <summary>Client executables under an install root, with the system each one runs on.</summary>
        private static readonly (OSPlatform Platform, string Path)[] RelativeCandidates =
        {
            (OSPlatform.Windows, Path.Combine("bin", "win32", "nwmain.exe")),
            (OSPlatform.Linux, Path.Combine("bin", "linux-x86", "nwmain-linux")),
            (OSPlatform.OSX, Path.Combine("bin", "macos", "nwmain.app", "Contents", "MacOS", "nwmain"))
        };

        /// <summary>The client for this system inside an install root, or null when the root has none.</summary>
        public static string? FindInInstall(string? installRoot) => FindInInstall(installRoot, CurrentPlatform());

        /// <summary>
        /// The client for <paramref name="platform"/> inside an install root. An install can carry
        /// every system's binaries, so another system's client is never offered.
        /// </summary>
        public static string? FindInInstall(string? installRoot, OSPlatform platform)
        {
            if (string.IsNullOrWhiteSpace(installRoot))
                return null;

            foreach (var candidate in RelativeCandidates.Where(candidate => candidate.Platform == platform))
            {
                var path = Path.Combine(installRoot, candidate.Path);
                if (File.Exists(path))
                    return path;
            }

            return null;
        }

        private static OSPlatform CurrentPlatform() =>
            OperatingSystem.IsWindows() ? OSPlatform.Windows
            : OperatingSystem.IsMacOS() ? OSPlatform.OSX
            : OSPlatform.Linux;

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
