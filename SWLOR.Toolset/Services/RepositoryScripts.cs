using System.ComponentModel;
using SWLOR.Toolset.Services.TestModule;

namespace SWLOR.Toolset.Services;

internal static class RepositoryScripts
{
    internal static async Task<bool> MatchesAsync(string moduleRoot)
    {
        if (!LocalServerConfig.IsCheckout(moduleRoot)) return false;
        var runner = new SystemProcessRunner();
        var timeout = TimeSpan.FromSeconds(10);
        try
        {
            // git diff covers staged, unstaged and branch edits, but skips untracked includes.
            var extra = await runner.RunAsync("git",
                ["ls-files", "--others", "--", ":(icase)nss/*.nss", ":(icase)ncs/*.ncs"], moduleRoot, timeout);
            if (!extra.Succeeded || extra.Stdout.Length != 0) return false;
            var diff = await runner.RunAsync("git",
                ["diff", "--no-ext-diff", "--quiet", "refs/remotes/origin/master", "--", "nss", "ncs"], moduleRoot, timeout);
            return diff.Succeeded;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or TimeoutException)
        {
            return false;
        }
    }
}
