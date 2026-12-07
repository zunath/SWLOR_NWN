namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// Whether a player meets a quest prerequisite (a part of the quest service): the bodies that were the members of the prerequisite
    /// types, moved here with the prerequisite as the first parameter. The types keep only their values
    /// (<see cref="IQuestPrerequisite"/>). Static callers reach the container's instance through <c>GameServices.QuestPrerequisite</c>.
    /// </summary>
    public interface IQuestPrerequisiteService
    {
        /// <summary>
        /// True when the player meets the prerequisite. Throws <see cref="System.ArgumentOutOfRangeException"/> for a prerequisite type no
        /// case handles.
        /// </summary>
        bool MeetsPrerequisite(IQuestPrerequisite prerequisite, uint player);
    }
}
