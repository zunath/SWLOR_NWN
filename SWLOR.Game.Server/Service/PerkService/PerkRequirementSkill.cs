using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Service.SkillService;

namespace SWLOR.Game.Server.Service.PerkService
{
    /// <summary>
    /// Adds a minimum skill level as a requirement to purchase or activate a perk.
    /// </summary>
    public class PerkRequirementSkill : IPerkRequirement
    {
        public SkillType Type { get; }
        public int RequiredRank { get; }

        /// <summary>
        /// Whether the skill a body frame trains in place of this one also meets the requirement
        /// (an astromech's Chassis for Armor). Off for perks that need the humanoid body itself.
        /// </summary>
        public bool AcceptsFrameEquivalent { get; }

        public PerkRequirementSkill(SkillType type, int requiredRank, bool acceptsFrameEquivalent = true)
        {
            Type = type;
            RequiredRank = requiredRank;
            AcceptsFrameEquivalent = acceptsFrameEquivalent;
        }

        public PerkRequirementCategory Category => PerkRequirementCategory.Skill;

        public string CheckRequirements(uint player) => CheckRequirements(DB.Get<Player>(GetObjectUUID(player)), null);

        /// <summary>
        /// The skill whose rank meets this requirement for a body frame.
        /// </summary>
        public SkillType GetSkillFor(BodyFrame frame)
        {
            return AcceptsFrameEquivalent
                ? SkillBodyFrames.GetFrameEquivalent(Type, frame)
                : Type;
        }

        /// <summary>
        /// Whether a character with the given body frame can ever meet this requirement: false when the skill it
        /// reads is one that body cannot train.
        /// </summary>
        public bool CanBeMetBy(BodyFrame frame)
        {
            return SkillBodyFrames.IsOpenTo(GetSkillFor(frame), frame);
        }

        public string CheckRequirements(Player dbPlayer, Beast activeBeast)
        {
            var type = GetSkillFor(dbPlayer.BodyFrame);
            if (!CanBeMetBy(dbPlayer.BodyFrame))
                return SkillBodyFrames.GetRefusal(type);

            var rank = dbPlayer.Skills.TryGetValue(type, out var skill) ? skill.Rank : 0;

            if (rank >= RequiredRank)
                return string.Empty;

            return $"Your skill rank is too low. (Your rank is {rank} versus required rank {RequiredRank})";
        }

        public string RequirementText => GetRequirementText(BodyFrame.Humanoid);

        /// <summary>
        /// Names the skill whose rank meets this requirement for the body frame, so an astromech reads
        /// "Chassis rank 5" where a humanoid reads "Armor rank 5".
        /// </summary>
        public string GetRequirementText(BodyFrame frame)
        {
            var skillDetails = Skill.GetSkillDetails(GetSkillFor(frame));
            return $"{skillDetails.Name} rank {RequiredRank}";
        }
    }

}
