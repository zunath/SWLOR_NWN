using SWLOR.Toolset.Domain.Workspace;
using SWLOR.Toolset.Workspace;

namespace SWLOR.Toolset.Services
{
    /// <summary>
    /// The "Duplicate Area..." flow: asks for the new resref (re-asking until it is valid and unused)
    /// and a name, copies the area through <see cref="AreaDuplicator"/>, then tells the host so it can
    /// refresh the explorer and open the copy.
    /// </summary>
    public sealed class AreaDuplicationService
    {
        private readonly WorkspaceContext _workspaceContext;
        private readonly IEditorPromptService _prompts;
        private readonly OutputLogService _log;
        private readonly Action<string> _onDuplicated;

        public AreaDuplicationService(
            WorkspaceContext workspaceContext,
            IEditorPromptService prompts,
            OutputLogService log,
            Action<string> onDuplicated)
        {
            _workspaceContext = workspaceContext ?? throw new ArgumentNullException(nameof(workspaceContext));
            _prompts = prompts ?? throw new ArgumentNullException(nameof(prompts));
            _log = log ?? throw new ArgumentNullException(nameof(log));
            _onDuplicated = onDuplicated ?? throw new ArgumentNullException(nameof(onDuplicated));
        }

        /// <summary>Returns the new resref, or null when cancelled or the copy failed (the reason is logged).</summary>
        public async Task<string?> RunAsync(string sourceResRef, string sourceName)
        {
            var workspace = _workspaceContext.Workspace;
            if (workspace == null)
            {
                _log.AppendLine("No module open to duplicate an area in.");
                return null;
            }

            var resRef = await AskResRefAsync(workspace, sourceResRef).ConfigureAwait(true);
            if (resRef == null)
                return null;

            var suggestedName = string.IsNullOrWhiteSpace(sourceName) ? resRef : sourceName + " (Copy)";
            var name = await _prompts.PromptForTextAsync(
                "Duplicate area", "Display name for the new area.", suggestedName, "Duplicate").ConfigureAwait(true);
            if (name == null)
                return null;

            if (!AreaDuplicator.TryDuplicate(workspace, sourceResRef, resRef, name, out var error))
            {
                _log.AppendLine(error);
                return null;
            }

            _workspaceContext.RefreshCatalogEntry(ResourceType.Area, resRef);
            _workspaceContext.InvalidatePlacementIndex();
            _log.AppendLine($"Duplicated area '{sourceResRef}' as '{resRef}'.");
            _onDuplicated(resRef);
            return resRef;
        }

        private async Task<string?> AskResRefAsync(ModuleWorkspace workspace, string sourceResRef)
        {
            var initial = SuggestResRef(sourceResRef);
            var message = "ResRef for the new area (lowercase letters, digits and underscore, up to 16 characters).";
            while (true)
            {
                var answer = await _prompts.PromptForTextAsync(
                    "Duplicate area", message, initial, "Next").ConfigureAwait(true);
                if (answer == null)
                    return null;

                var resRef = answer.Trim();
                if (AreaDuplicator.TryValidateResRef(workspace, resRef, out var error))
                    return resRef;

                initial = resRef;
                message = error;
            }
        }

        private static string SuggestResRef(string sourceResRef)
        {
            const string suffix = "_copy";
            var stem = sourceResRef.Length + suffix.Length > Nwn.Formats.Resources.ResourceReferenceRules.MaxLength
                ? sourceResRef[..(Nwn.Formats.Resources.ResourceReferenceRules.MaxLength - suffix.Length)]
                : sourceResRef;
            return stem + suffix;
        }
    }
}
