namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// The space NPC ship preset of one creature tag. Rows come from the generated RevampNpcShipCatalog.
    /// Defense excludes the pilot's VIT and Evasion excludes AGI x 3, which the shot math adds.
    /// </summary>
    public class ShipNpcEntry
    {
        public string CreatureTag { get; set; }

        /// <summary>The name the creature blueprint gives the ship, as players see it.</summary>
        public string Name { get; set; }

        public int Level { get; set; }
        public string Difficulty { get; set; }
        public string Role { get; set; }
        public ShipSize Size { get; set; }
        public int Hull { get; set; }
        public int Shield { get; set; }
        public double ShieldRegenPerSecond { get; set; }
        public int Attack { get; set; }
        public int Accuracy { get; set; }
        public int Defense { get; set; }
        public int Evasion { get; set; }
        public int ResistAll { get; set; }
        public int Agility { get; set; }
        public int Perception { get; set; }
        public int Vitality { get; set; }
        public int Willpower { get; set; }
        public int Might { get; set; }
        public ShipNpcWeapon[] Weapons { get; set; } = new ShipNpcWeapon[0];

        /// <summary>The Mid and Low support modules (Shield Hardener, repairers) fitted at the ship's rank step.</summary>
        public string[] Support { get; set; } = new string[0];

        /// <summary>A Minelayer's mine DMG: the Bomber torpedo of its level and difficulty. Zero for other roles.</summary>
        public int MineDmg { get; set; }
    }
}
