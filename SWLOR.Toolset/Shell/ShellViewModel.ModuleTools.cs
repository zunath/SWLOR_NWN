using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using Nwn.Toolset.Avalonia.Explorer;
using SWLOR.Toolset.Domain.Workspace;
using SWLOR.Toolset.Services;
using SWLOR.Toolset.Services.TestModule;

namespace SWLOR.Toolset.Shell
{
    // File > Duplicate Area... and Build > Test Module.
    public partial class ShellViewModel
    {
        /// <summary>Test seam: the Docker server control Test Module uses. Null means the real Docker.</summary>
        internal ILocalServerControl? TestModuleServer { get; set; }

        /// <summary>Test seam: the game client launcher Test Module uses. Null means the real process launcher.</summary>
        internal IGameClientLauncher? TestModuleLauncher { get; set; }

        /// <summary>
        /// Duplicates the area selected in Module Contents. The shared explorer's context menu has no
        /// host items, so the command lives in the File menu.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanMutateModule))]
        private async Task DuplicateArea()
        {
            var row = _explorer.SelectedRow;
            if (row is not { Kind: ExplorerNodeKind.Resource, Item: { } item } ||
                row.Type != ResourceType.Area)
            {
                StatusText = "Select an area in Module Contents first.";
                return;
            }

            // The copy is made from the files, so edits still open in the area editor are saved first.
            using (ModuleMutationLock.AllowModuleWrites())
            {
                if (!await _editorService.Value.SaveAllAsync().ConfigureAwait(true))
                {
                    StatusText = "Duplicate area cancelled: an open editor could not be saved.";
                    return;
                }
            }

            var service = new AreaDuplicationService(
                _workspaceContext,
                _prompts,
                _log,
                resRef =>
                {
                    _explorer.Refresh();
                    _editorService.Value.TryOpenEditor(ResourceType.Area, resRef);
                });
            var created = await service.RunAsync(item.ResRef, item.Name ?? string.Empty).ConfigureAwait(true);
            StatusText = created == null
                ? "Duplicate area cancelled or failed - see Output."
                : $"Duplicated '{item.ResRef}' as '{created}'.";
        }

        /// <summary>Saves, packs, makes sure the local server runs the new module, and launches the game client.</summary>
        [RelayCommand(CanExecute = nameof(CanMutateModule))]
        private async Task TestModule()
        {
            _factory.Focus(_output);
            var runner = new TestModuleRunner(
                saveAll: SaveAllForTestAsync,
                pack: PackModuleCoreAsync,
                moduleRoot: () => _workspaceContext.Workspace?.ModuleRoot,
                resolveServerFolder: ResolveLocalServerFolderAsync,
                resolveClient: ResolveGameClientAsync,
                server: TestModuleServer ?? new DockerServerControl(new SystemProcessRunner()),
                launcher: TestModuleLauncher ?? new ProcessGameClientLauncher(),
                log: _log.AppendLine);

            StatusText = "Testing module...";
            var launched = await runner.RunAsync().ConfigureAwait(true);
            StatusText = launched ? "Game client launched." : "Test Module stopped - see Output.";
        }

        private async Task<bool> SaveAllForTestAsync()
        {
            using (ModuleMutationLock.AllowModuleWrites())
                return await _editorService.Value.SaveAllAsync().ConfigureAwait(true);
        }

        /// <summary>
        /// The saved debugserver folder or the one beside the module, else a folder picker whose answer
        /// is saved. A downloaded workspace has no server beside it, so its builder points at one.
        /// </summary>
        private async Task<string?> ResolveLocalServerFolderAsync(string moduleRoot)
        {
            var folder = LocalServerConfig.ResolveFolder(moduleRoot, _settings.LocalServerPath);
            if (LocalServerConfig.IsServerFolder(folder))
                return folder;

            var owner = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            if (owner == null)
                return folder;

            _log.AppendLine($"[test] No local server is deployed in {folder}; asking for its debugserver folder...");
            var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Locate the local SWLOR server's debugserver folder (the one with docker-compose.yml)",
                AllowMultiple = false,
            }).ConfigureAwait(true);

            var chosen = folders.FirstOrDefault()?.TryGetLocalPath();
            if (chosen == null)
                return null;
            if (!LocalServerConfig.IsServerFolder(chosen))
                return chosen;

            _settings.LocalServerPath = chosen;
            return chosen;
        }

        /// <summary>The saved or auto-detected client, else a first-run file picker whose answer is saved.</summary>
        private async Task<string?> ResolveGameClientAsync()
        {
            var path = GameClientLocator.Resolve(_settings.GameClientPath, _settings.NwnInstallOverride);
            if (path != null)
                return path;

            var owner = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            if (owner == null)
                return null;

            _log.AppendLine("[test] No NWN:EE game client was detected; asking for its location...");
            var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Locate the Neverwinter Nights: Enhanced Edition game client (nwmain.exe)",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("NWN:EE game client") { Patterns = new[] { "nwmain.exe", "nwmain-linux", "nwmain" } }
                }
            }).ConfigureAwait(true);

            var chosen = files.FirstOrDefault()?.TryGetLocalPath();
            if (chosen == null || !File.Exists(chosen))
                return null;

            _settings.GameClientPath = chosen;
            return chosen;
        }
    }
}
