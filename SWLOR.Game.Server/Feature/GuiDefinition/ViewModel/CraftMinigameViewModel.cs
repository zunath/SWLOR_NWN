using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.CraftService.Minigame;
using SWLOR.Game.Server.Service.GuiService;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    /// <summary>
    /// The base of every crafting minigame window's view model: the help page, opened by itself on a character's first use of the
    /// minigame, and the settling of a craft that was left over or is still running when the window closes.
    /// </summary>
    public abstract class CraftMinigameViewModel<TDerived, TPayload> : GuiViewModelBase<TDerived, TPayload>
        where TDerived : CraftMinigameViewModel<TDerived, TPayload>
        where TPayload : GuiPayloadBase
    {
        private const string MainViewPartial = "%%WINDOW_MAIN%%";

        protected abstract CraftMinigameType Minigame { get; }

        /// <summary>
        /// Settles any craft left from a logout, death or restart, as every crafting window does when it opens, then opens the
        /// help page when this is the character's first time in the minigame. Call it at the end of <c>Initialize</c>, after the
        /// main view is set up.
        /// </summary>
        protected void StartMinigameSession()
        {
            CraftSessionService.SettleLeftover(Player);
            OpenHelpOnFirstUse();
        }

        /// <summary>
        /// Refuses a recipe, or a blueprint's recipe, that this build does not register (<see cref="UnavailableRecipeRules"/>): the player
        /// is told and the window closes before anything is taken. Each window calls it first in <c>Initialize</c> and returns when it
        /// refuses. The blueprint item is left as it is.
        /// </summary>
        protected bool RefuseUnavailableRecipe(RecipeType recipe, uint blueprintItem)
        {
            var problem = Craft.GetUnavailableRecipeProblem(recipe, blueprintItem);
            if (string.IsNullOrEmpty(problem))
                return false;

            FloatingTextStringOnCreature(problem, Player, false);
            var player = Player;
            var window = WindowType;
            DelayCommand(0.0f, () => Gui.CloseWindow(player, window, player));
            return true;
        }

        protected void OpenHelpOnFirstUse()
        {
            var dbPlayer = DB.Get<Player>(GetObjectUUID(Player));
            if (dbPlayer == null || !CraftMinigameHelp.TryRecordFirstUse(dbPlayer, Minigame, DateTime.UtcNow))
                return;

            DB.Set(dbPlayer);
            ChangeView(CraftMinigameHelp.PartialName);
        }

        /// <summary>
        /// A craft still in progress when the window closes, including when the player walks away from the station, fails under
        /// the loss rule. A window that overrides this calls the base method.
        /// </summary>
        public override Action OnWindowClosed() => () => CraftSessionService.Fail(Player, CraftSessionEndReason.WindowClosed, CraftActionsTaken);

        /// <summary>
        /// The actions the window's engine has resolved so far, which hold the XP of a craft that ends with the window to the modeled pace
        /// (<see cref="CraftMinigameXp.PaceShare"/>). A window that resolves a craft's actions at once overrides this to return its engine's
        /// <c>Turn</c>, or null while it has none; the others return null.
        /// </summary>
        protected virtual int? CraftActionsTaken => null;

        /// <summary>
        /// The window's default width, and the narrowest it can be made. Its sentences wrap to the window's width and each text box is
        /// tall enough for its lines at this width, so a narrower window would cut text off (see <see cref="MinigameWindowWidth"/>).
        /// Zero, the default, sets no minimum.
        /// </summary>
        protected virtual float MinimumWindowWidth => 0f;

        /// <summary>Widens a window the player made narrower than <see cref="MinimumWindowWidth"/>. Each window calls it when it opens.</summary>
        protected void KeepMinimumWidth()
        {
            var widened = MinigameWindowWidth.Widened(Geometry, WidthOnScreen(MinimumWindowWidth));
            if (widened == null)
                return;

            Geometry = widened;
            // A client resize can commit after its watch callback, so the width is published again on the next tick (as Settings does).
            DelayCommand(0.0f, () =>
            {
                if (Gui.IsWindowOpen(Player, WindowType))
                    OnPropertyChanged(nameof(Geometry));
            });
        }

        protected override void OnClientPropertyUpdated(string propertyName)
        {
            if (propertyName == nameof(Geometry))
                KeepMinimumWidth();
        }

        public Action OnHelp() => () => ChangeView(CraftMinigameHelp.PartialName);

        public Action OnCloseHelp() => () => ChangeView(MainViewPartial);

        private void ChangeView(string partialName)
        {
            // Capture a resize before the partial-view redraw workaround mutates the geometry bind.
            UpdatePropertyFromClient(nameof(Geometry));
            ChangePartialView("_window_", partialName);
        }
    }
}
