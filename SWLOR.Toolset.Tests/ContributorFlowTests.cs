using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Toolset.Distribution;
using SWLOR.Toolset.Domain.GameData.Resources;
using SWLOR.Toolset.Domain.Script;
using SWLOR.Toolset.Services;
using SWLOR.Toolset.Services.TestModule;
using SWLOR.Toolset.Settings;

namespace SWLOR.Toolset.Tests;

public class ContributorFlowTests
{
    private string _root = null!;
    private string Module => Path.Combine(_root, "Module");

    [SetUp]
    public void CreateCheckout()
    {
        _root = Directory.CreateTempSubdirectory("swlor checkout ").FullName;
        foreach (var path in new[] { "Module/are", "Module/utc", "Module/nss", "Module/ncs", "SWLOR.CLI" })
            Directory.CreateDirectory(Path.Combine(_root, path));
        File.WriteAllText(Path.Combine(_root, "SWLOR.CLI", "SWLOR.CLI.csproj"), "");
    }

    [TearDown]
    public void RemoveCheckout()
    {
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_root, true);
    }

    [AvaloniaTest]
    public void ASharedSettingOffersBothFoldersWithoutMovingEdits()
    {
        var saved = Path.Combine(_root, "download", "Module");
        Directory.CreateDirectory(Path.Combine(saved, "are"));
        Directory.CreateDirectory(Path.Combine(saved, "utc"));
        var area = Path.Combine(saved, "are", "change.are.json");
        File.WriteAllText(area, "retained");
        var file = Path.Combine(_root, "settings.json");
        var settings = ToolsetSettings.Load(file);
        settings.ModuleRoot = saved;
        WorkspaceSetupWindow.NeedsChoice(saved, Module).Should().BeTrue();
        WorkspaceSetupWindow.NeedsChoice(saved, null).Should().BeFalse();
        WorkspaceSetupWindow.NeedsChoice(Module, Module).Should().BeFalse();
        WorkspaceSetupWindow.NeedsChoice(_root, null).Should().BeTrue();
        var window = new WorkspaceSetupWindow(settings, Module);
        try
        {
            window.Show();
            var scroll = window.Content.Should().BeOfType<ScrollViewer>().Subject;
            var panel = scroll.Content.Should().BeOfType<StackPanel>().Subject;
            var buttons = panel.Children.OfType<Button>().ToArray();
            buttons.Select(b => b.Content).Should().Contain(["Open repository module", "Open last workspace"]);
            buttons.Single(b => Equals(b.Content, "Open repository module"))
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            ToolsetSettings.Load(file).ModuleRoot.Should().Be(Module);
            File.ReadAllText(area).Should().Be("retained");
            Directory.GetFiles(Path.Combine(Module, "are")).Should().BeEmpty();
        }
        finally { window.Close(); }
    }

    [Test]
    public void FailedWorkspaceSelectionReportsTheFailureAndKeepsTheOldTarget()
    {
        var settings = ToolsetSettings.Load(_root);
        var old = settings.ModuleRoot;
        var notified = false;
        settings.SaveStatusChanged += () => notified = true;
        settings.SelectModule(Module).Should().BeFalse();
        notified.Should().BeTrue();
        settings.LastSaveError.Should().NotBeNullOrEmpty();
        settings.ModuleRoot.Should().Be(old);
    }

    [Test]
    public void ClientAndServerChecksIdentifyMissingAssignmentsAndGiveCopyableAliases()
    {
        var assets = new TestModuleAssets(["sw_first", "sw_last"], "sw_tlk");
        var server = Path.Combine(_root, "debugserver");
        var hak = Directory.CreateDirectory(Path.Combine(server, "hak")).FullName;
        var tlk = Directory.CreateDirectory(Path.Combine(server, "tlk")).FullName;
        File.WriteAllText(Path.Combine(hak, "SW_FIRST.HAK"), "first");
        assets.ServerError(server).Should().Contain("sw_last.hak").And.Contain("sw_tlk.tlk");
        File.WriteAllText(Path.Combine(hak, "sw_last.hak"), "second");
        File.WriteAllText(Path.Combine(tlk, "sw_tlk.tlk"), "tlk");
        assets.ServerError(server).Should().BeNull();
        var ini = Path.Combine(_root, "nwn.ini");
        assets.ClientError(server, NwnIniProfile.Load(ini)).Should().Contain(ini)
            .And.Contain("HAK=" + hak).And.Contain("TLK=" + tlk);
        File.WriteAllText(ini, $"[Alias]\nHAK={hak}\nTLK={tlk}\n");
        assets.ClientError(server, NwnIniProfile.Load(ini)).Should().BeNull();
        assets.ClientError(server, NwnIniProfile.Load(Path.Combine(server, "nwn.ini"))).Should().BeNull();
    }

    [Test]
    public async Task OnlyUnchangedCheckoutScriptsCanIgnoreCheckoutOrder()
    {
        var runner = new SystemProcessRunner();
        async Task Git(params string[] args)
        {
            var result = await runner.RunAsync("git", args, _root, TimeSpan.FromSeconds(15));
            result.ExitCode.Should().Be(0, result.Output);
        }

        var nss = Path.Combine(Module, "nss");
        var ncs = Path.Combine(Module, "ncs");
        var source = Path.Combine(nss, "area.nss");
        var binary = Path.Combine(ncs, "area.ncs");
        File.WriteAllText(binary, "bytecode");
        File.SetLastWriteTimeUtc(binary, DateTime.UtcNow.AddHours(-1));
        File.WriteAllText(source, "void main() {}");
        var scanner = new ScriptStalenessScanner(nss, ncs);
        (await RepositoryScripts.MatchesAsync(Module)).Should().BeFalse();
        await Git("init", "-q");
        await Git("add", "Module");
        await Git("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgSign=false",
            "commit", "--no-verify", "-qm", "initial");
        await Git("update-ref", "refs/remotes/origin/master", "HEAD");
        scanner.Scan().Should().ContainSingle();
        (await RepositoryScripts.MatchesAsync(Module)).Should().BeTrue();
        scanner.Scan(matchesRepositoryScripts: true).Should().BeEmpty();
        var include = Path.Combine(nss, "extra.nss");
        File.WriteAllText(include, "void helper() {}");
        (await RepositoryScripts.MatchesAsync(Module)).Should().BeFalse();
        File.Delete(include);
        File.AppendAllText(source, "// edited");
        (await RepositoryScripts.MatchesAsync(Module)).Should().BeFalse();
        scanner.Scan().Should().ContainSingle().Which.Reason.Should().Be(StaleReason.SourceNewer);
        await Git("add", "Module/nss");
        (await RepositoryScripts.MatchesAsync(Module)).Should().BeFalse();
        File.Delete(binary);
        scanner.Scan(matchesRepositoryScripts: true).Should().ContainSingle().Which.Reason.Should().Be(StaleReason.NeverCompiled);
    }
}
