using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SWLOR.Toolset.Domain.Distribution;
using SWLOR.Toolset.Settings;
using SWLOR.Toolset.Domain.Workspace;
using SWLOR.Toolset.Services.TestModule;

namespace SWLOR.Toolset.Distribution;

/// <summary>First-run setup keeps editable workspaces outside the installed application's update directory.</summary>
public sealed class WorkspaceSetupWindow : Window
{
    private readonly ToolsetSettings _settings;
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _download = new() { Content = "Create SWLOR workspace" };
    private readonly Button _open = new() { Content = "Open existing workspace" };
    private readonly Button _game = new() { Content = "Locate Neverwinter Nights" };
    private CancellationTokenSource _cancellation = new();
    private bool _busy;

    internal static string? RepositoryModule()
    {
        var module = ToolsetSettings.AutoDetectModuleRoot();
        return module != null && LocalServerConfig.IsCheckout(module) ? module : null;
    }

    internal static bool NeedsChoice(string saved, string? repository) =>
        string.IsNullOrWhiteSpace(saved) || !ModuleWorkspace.LooksLikeModuleRoot(saved) ||
        (repository != null && !LocalServerConfig.IsSameFolder(saved, repository));

    public WorkspaceSetupWindow(ToolsetSettings settings) : this(settings, RepositoryModule()) { }

    internal WorkspaceSetupWindow(ToolsetSettings settings, string? repository)
    {
        _settings = settings;
        Title = "SWLOR Toolset — Workspaces";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var cancel = new Button { Content = "Cancel", HorizontalAlignment = HorizontalAlignment.Right };
        var panel = new StackPanel
        {
            Margin = new Thickness(20), Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Start building", FontSize = 22, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = "For a Git contribution, open the repository's Module folder. Create downloads a separate copy for ZIP contributions. Switching folders never moves previous edits.", TextWrapping = TextWrapping.Wrap },
                _open, _download, _game,
                new TextBlock { Text = "Neverwinter Nights supplies base-game models and tiles. SWLOR assets are downloaded separately and shared between workspaces.", TextWrapping = TextWrapping.Wrap },
                _status, cancel
            }
        };
        Content = new ScrollViewer { Content = panel, MaxHeight = 600 };
        var index = 1;
        if (repository != null)
        {
            var checkout = new Button { Content = "Open repository module" };
            checkout.Click += (_, _) => SelectModule(repository);
            panel.Children.Insert(index++, checkout);
            panel.Children.Insert(index++, new TextBlock { Text = repository, TextWrapping = TextWrapping.Wrap });
        }
        var saved = settings.ModuleRoot;
        if (!string.IsNullOrWhiteSpace(saved) && ModuleWorkspace.LooksLikeModuleRoot(saved) &&
            (repository == null || !LocalServerConfig.IsSameFolder(saved, repository)))
        {
            var previous = new Button { Content = "Open last workspace" };
            previous.Click += (_, _) => SelectModule(saved);
            panel.Children.Insert(index++, previous);
            panel.Children.Insert(index, new TextBlock { Text = saved, TextWrapping = TextWrapping.Wrap });
        }
        _choices = panel.Children.OfType<Button>().ToArray();
        _download.Click += async (_, _) => await DownloadAsync();
        _open.Click += async (_, _) => await OpenAsync();
        _game.Click += async (_, _) =>
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Select the Neverwinter Nights installation folder", AllowMultiple = false });
            var path = folders.FirstOrDefault()?.TryGetLocalPath();
            if (path != null)
            {
                _settings.NwnInstallOverride = path;
                _status.Text = _settings.LastSaveError == null ? "Game installation selected."
                    : $"Could not save the game installation. {_settings.LastSaveError}";
            }
        };
        cancel.Click += (_, _) => { if (_busy) _cancellation.Cancel(); else Close(false); };
        Closing += (_, args) => { if (_busy) { args.Cancel = true; _cancellation.Cancel(); } };
        Closed += (_, _) => _cancellation.Dispose();
    }

    private readonly Button[] _choices;

    private void SelectModule(string module)
    {
        if (!_settings.SelectModule(module))
        {
            _status.Text = $"Could not save the workspace to {ToolsetSettings.SettingsFilePath}. {_settings.LastSaveError}";
            return;
        }
        Close(true);
    }

    private async Task OpenAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Select a workspace or Module folder", AllowMultiple = false });
        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return;
        var module = Directory.Exists(Path.Combine(path, "Module")) ? Path.Combine(path, "Module") : path;
        if (!ModuleWorkspace.LooksLikeModuleRoot(module))
        {
            _status.Text = "Select the checkout's Module folder (contains are and utc), not SWLOR.Toolset or debugserver/modules.";
            return;
        }
        SelectModule(module);
    }

    private async Task DownloadAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose where to create a new SWLOR workspace", AllowMultiple = false });
        var parent = folders.FirstOrDefault()?.TryGetLocalPath();
        if (parent == null) return;
        var destination = Path.Combine(parent, "SWLOR Workspace " + DateTime.Now.ToString("yyyy-MM-dd HHmmss"));
        _cancellation.Dispose();
        _cancellation = new CancellationTokenSource();
        _busy = true;
        foreach (var button in _choices) button.IsEnabled = false;
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(60) };
            var download = new WorkspaceDownload(client, ToolsetFeed.ReadInstalledVersion(AppContext.BaseDirectory));
            _status.Text = "Checking available content...";
            var feed = await download.ReadFeedAsync(_cancellation.Token);
            await download.CreateAsync(feed, destination, WorkspaceDownload.AssetCacheDirectory,
                new Progress<string>(message => _status.Text = message), _cancellation.Token);
            _busy = false;
            SelectModule(Path.Combine(destination, "Module"));
        }
        catch (OperationCanceledException) { _status.Text = "Download cancelled. You can retry or open an existing workspace."; }
        catch (Exception exception) { _status.Text = "Workspace download failed: " + exception.Message; }
        finally { _busy = false; foreach (var button in _choices) button.IsEnabled = true; }
    }

    public static Task<bool> ShowAsync(Window owner, ToolsetSettings settings) =>
        new WorkspaceSetupWindow(settings).ShowDialog<bool>(owner);
}
