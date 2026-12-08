using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.AppearanceDefinition.Species
{
    /// <summary>
    /// The appearance definition of each playable species, a table built once, when the type is first used, and never changed.
    /// </summary>
    public static class RacialAppearanceRegistry
    {
        // The species in the order they were added, which GetAppearanceTypes keeps.
        private static readonly ImmutableList<AppearanceType> AppearanceTypes;
        private static readonly FrozenDictionary<AppearanceType, IRacialAppearanceDefinition> Definitions;

        static RacialAppearanceRegistry()
        {
            var definitions = new Dictionary<AppearanceType, IRacialAppearanceDefinition>();
            definitions[AppearanceType.Human] = new HumanRacialAppearanceDefinition();
            definitions[AppearanceType.Bothan] = new BothanRacialAppearanceDefinition();
            definitions[AppearanceType.Chiss] = new ChissRacialAppearanceDefinition();
            definitions[AppearanceType.Zabrak] = new ZabrakRacialAppearanceDefinition();
            definitions[AppearanceType.Twilek] = new TwilekRacialAppearanceDefinition();
            definitions[AppearanceType.Mirialan] = new MirialanRacialAppearanceDefinition();
            definitions[AppearanceType.Echani] = new EchaniRacialAppearanceDefinition();
            definitions[AppearanceType.KelDor] = new KelDorRacialAppearanceDefinition();
            definitions[AppearanceType.Cyborg] = new CyborgRacialAppearanceDefinition();
            definitions[AppearanceType.Cathar] = new CatharRacialAppearanceDefinition();
            definitions[AppearanceType.Rodian] = new RodianRacialAppearanceDefinition();
            definitions[AppearanceType.Trandoshan] = new TrandoshanRacialAppearanceDefinition();
            definitions[AppearanceType.Togruta] = new TogrutaRacialAppearanceDefinition();
            definitions[AppearanceType.Wookiee] = new WookieeRacialAppearanceDefinition();
            definitions[AppearanceType.MonCalamari] = new MonCalamariRacialAppearanceDefinition();
            definitions[AppearanceType.Ugnaught] = new UgnaughtRacialAppearanceDefinition();
            definitions[AppearanceType.Droid] = new DroidRacialAppearanceDefinition();
            definitions[AppearanceType.Nautolan] = new NautolanRacialAppearanceDefinition();
            definitions[AppearanceType.Ewok] = new EwokRacialAppearanceDefinition();

            AppearanceTypes = definitions.Keys.ToImmutableList();
            Definitions = definitions.ToFrozenDictionary();
        }

        /// <summary>
        /// Builds the table if it is not built yet. The type builds it the first time any of its members is used, so a call at boot
        /// only makes that happen at boot.
        /// </summary>
        public static void EnsureLoaded()
        {
        }

        public static IReadOnlyCollection<AppearanceType> GetAppearanceTypes()
        {
            return AppearanceTypes;
        }

        public static bool TryGet(AppearanceType appearanceType, out IRacialAppearanceDefinition definition)
        {
            return Definitions.TryGetValue(appearanceType, out definition);
        }
    }
}
