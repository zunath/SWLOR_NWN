using System.Linq;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Quests;

namespace SWLOR.Game.Server.Feature.DialogDefinition
{
    public class QuestRewardSelectionDialog: ConversationMenuDefinition
    {
        private IQuestService Quest { get; }
        private IQuestRewardService QuestReward { get; }
        private IQuestLifecycleService QuestLifecycle { get; }

        public QuestRewardSelectionDialog(IQuestService quest, IQuestRewardService questReward, IQuestLifecycleService questLifecycle)
        {
            Quest = quest;
            QuestReward = questReward;
            QuestLifecycle = questLifecycle;
        }

        private class Model
        {
            public string QuestId { get; set; }
        }

        private const string MainPageId = "MAIN";

        public override ConversationMenuSpec Build()
        {
            var builder = new ConversationMenuBuilder()
                .WithDataModel(new Model())
                .AddInitializationAction(Initialize)
                .AddPage(MainPageId, MainPageInit);

            return builder.Build();
        }

        private void Initialize()
        {
            var player = Player;
            var questId = GetLocalString(player, "QST_REWARD_SELECTION_QUEST_ID");
            var model = Data<Model>();

            model.QuestId = questId;
            DeleteLocalString(player, "QST_REWARD_SELECTION_QUEST_ID");
        }

        private void MainPageInit(ConversationMenuPage page)
        {
            var model = Data<Model>();
            var quest = Quest.GetQuestById(model.QuestId);

            void HandleRewardSelection(IQuestReward reward)
            {
                QuestLifecycle.Complete(quest, Player, Player, reward);
                Close();
            }
            page.Header = "Please select a reward.";

            var rewardItems = quest.GetRewards().Where(x => x.IsSelectable);

            foreach (var reward in rewardItems)
            {
                page.AddResponse(QuestReward.GetMenuName(reward), () =>
                {
                    HandleRewardSelection(reward);
                });
            }
        }
    }
}
