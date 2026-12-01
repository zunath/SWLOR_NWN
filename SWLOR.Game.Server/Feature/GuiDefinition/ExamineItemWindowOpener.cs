using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;

namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    /// <summary>
    /// Answers the GUI service's examine port with the examine window's view model.
    /// </summary>
    public class ExamineItemWindowOpener : IExamineItemWindowOpener
    {
        public void ShowExamineWindow(uint viewer, uint item) => ExamineItemViewModel.ShowExamineWindow(viewer, item);
    }
}
