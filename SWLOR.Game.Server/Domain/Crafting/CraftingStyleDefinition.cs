using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Crafting;

/// <summary>One crafting style: the skill it belongs to, the perk that unlocks it and the status effect, named by key, that carries it.</summary>
public sealed record CraftingStyleDefinition(SkillType Skill, PerkType Perk, StatusEffectKey StatusEffect);
