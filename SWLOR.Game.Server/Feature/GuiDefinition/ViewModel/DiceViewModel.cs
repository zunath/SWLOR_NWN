using System.Linq;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.Game.Server.Service.SkillService;

namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel
{
    public class DiceViewModel : GuiViewModelBase<DiceViewModel, GuiPayloadBase>
    {
        private const int MinDiceCount = 1;
        private const int MaxDiceCount = 10;

        public int DiceCount
        {
            get => Get<int>();
            set
            {
                if (value < MinDiceCount)
                    value = MinDiceCount;
                else if (value > MaxDiceCount)
                    value = MaxDiceCount;

                Set(value);
                DiceCountText = $"Number of Dice: {value}";
            }
        }

        public string DiceCountText
        {
            get => Get<string>();
            set => Set(value);
        }

        public GuiBindingList<GuiComboEntry> Skills
        {
            get => Get<GuiBindingList<GuiComboEntry>>();
            set => Set(value);
        }

        public bool IsSkillSelectionVisible
        {
            get => Get<bool>();
            set => Set(value);
        }

        public int SelectedSkillId
        {
            get => Get<int>();
            set => Set(value);
        }

        protected override void Initialize(GuiPayloadBase initialPayload)
        {
            if (DMPresence.IsControlledByDM(Player))
                Geometry = DMToolbarViewModel.PlaceBelowToolbar(Player, Geometry);

            IsSkillSelectionVisible = !GetIsDM(Player) && !GetIsDMPossessed(Player);
            LoadSkills();
            DiceCount = MinDiceCount;
            SelectedSkillId = (int)SkillType.Invalid;
            WatchOnClient(model => model.SelectedSkillId);
        }

        private void LoadSkills()
        {
            var skills = new GuiBindingList<GuiComboEntry>
            {
                new("None", (int)SkillType.Invalid)
            };

            if (IsSkillSelectionVisible)
            {
                foreach (var (skill, detail) in Skill.GetAllActiveSkills().OrderBy(x => x.Value.Name))
                {
                    skills.Add(new GuiComboEntry(detail.Name, (int)skill));
                }
            }

            Skills = skills;
        }

        public Action OnClickAddDie() => () => DiceCount++;
        public Action OnClickRemoveDie() => () => DiceCount--;

        public Action OnClickRollD2() => () => DoDiceRoll(2, DiceCount);
        public Action OnClickRollD4() => () => DoDiceRoll(4, DiceCount);
        public Action OnClickRollD6() => () => DoDiceRoll(6, DiceCount);
        public Action OnClickRollD8() => () => DoDiceRoll(8, DiceCount);
        public Action OnClickRollD10() => () => DoDiceRoll(10, DiceCount);
        public Action OnClickRollD20() => () => DoDiceRoll(20, DiceCount);
        public Action OnClickRollD100() => () => DoDiceRoll(100, DiceCount);

        private void DoDiceRoll(int sides, int number)
        {
            if (number < MinDiceCount)
                number = MinDiceCount;
            else if (number > MaxDiceCount)
                number = MaxDiceCount;

            // Roll each die on its own so the message can show what every die landed on.
            var rolls = new int[number];
            for (var x = 0; x < number; x++)
            {
                rolls[x] = SWLOR.Game.Server.Service.Random.Next(1, sides + 1);
            }

            var message = ColorToken.SkillCheck("Dice Roll: ") + DiceRollText.Format(sides, rolls);

            if (!GetIsDM(Player) && !GetIsDMPossessed(Player))
            {
                var skillType = (SkillType)SelectedSkillId;
                if (skillType != SkillType.Invalid)
                {
                    var playerId = GetObjectUUID(Player);
                    var dbPlayer = DB.Get<Player>(playerId);
                    if (!dbPlayer.Skills.ContainsKey(skillType))
                    {
                        AssignCommand(Player, () => SpeakString(message));
                        return;
                    }
                    var skillDetail = Skill.GetSkillDetails(skillType);
                    var totalSkill = dbPlayer.Skills[skillType].Rank;
                    var modifier = totalSkill / 2;

                    message = ColorToken.SkillCheck($"Dice Roll [{skillDetail.Name}]: ") +
                              DiceRollText.Format(sides, rolls, modifier);
                }
            }

            AssignCommand(Player, () => SpeakString(message));
        }
    }
}
