using System.Collections.Generic;
using System.Linq;
using System.Text;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.CurrencyService;
using SWLOR.Game.Server.Service.LanguageService;
using SWLOR.Game.Server.Service.StatService;
using SWLOR.NWN.API.NWScript.Enum;
using SkillCategoryType = SWLOR.Game.Server.Service.SkillService.SkillCategoryType;
using SkillType = SWLOR.Game.Server.Service.SkillService.SkillType;

namespace SWLOR.Game.Server.Service
{
    public static class Language
    {
        private static Dictionary<SkillType, ITranslator> _translators = new Dictionary<SkillType, ITranslator>();
        private static readonly TranslatorGeneric _genericTranslator = new TranslatorGeneric();

        /// <summary>
        /// When the module loads, create translators for every language and store them into cache.
        /// </summary>
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void LoadTranslators()
        {
            _translators = new Dictionary<SkillType, ITranslator>
            {
                { SkillType.Arkanian, new TranslatorArkanian() },
                { SkillType.Bothese, new TranslatorBothese() },
                { SkillType.Catharese, new TranslatorCatharese() },
                { SkillType.Cheunh, new TranslatorCheunh() },
                { SkillType.Dosh, new TranslatorDosh() },
                { SkillType.Droidspeak, new TranslatorDroidspeak() },
                { SkillType.Huttese, new TranslatorHuttese() },
                { SkillType.Mandoa,  new TranslatorMandoa() },
                { SkillType.Shyriiwook, new TranslatorShyriiwook() },
                { SkillType.Twileki, new TranslatorTwileki() },
                { SkillType.Zabraki, new TranslatorZabraki() },
                { SkillType.Togruti, new TranslatorTogruti() },
                { SkillType.Rodese, new TranslatorRodese() },
                { SkillType.Mirialan, new TranslatorMirialan() },
                { SkillType.MonCalamarian, new TranslatorMonCalamarian() },
                { SkillType.Ugnaught, new TranslatorUgnaught() },
                { SkillType.KelDor, new TranslatorKelDor() },
                { SkillType.Nautila, new TranslatorNautila() },
                { SkillType.Ewokese, new TranslatorEwokese() },
                { SkillType.Echani, new TranslatorEchani() },
            };
        }

        public static string TranslateSnippetForListener(uint speaker, uint listener, SkillType language, string snippet)
        {
            var translator = _translators.ContainsKey(language) ? _translators[language] : _genericTranslator;
            var languageSkill = Skill.GetSkillDetails(language);

            if (GetIsPC(speaker))
            {
                var playerId = GetObjectUUID(speaker);
                var dbSpeaker = DB.Get<Player>(playerId);
                // Get the rank and max rank for the speaker, and garble their English text based on it.
                var speakerSkillRank = dbSpeaker == null ?
                    languageSkill.MaxRank :
                    dbSpeaker.Skills[language].Rank;

                if (speakerSkillRank != languageSkill.MaxRank)
                {
                    var garbledChance = 100 - (int)((speakerSkillRank / (float)languageSkill.MaxRank) * 100);

                    var split = snippet.Split(' ');
                    for (var i = 0; i < split.Length; ++i)
                    {
                        if (Random.Next(100) <= garbledChance)
                        {
                            split[i] = new string(split[i].ToCharArray().OrderBy(s => (Random.Next(2) % 2) == 0).ToArray());
                        }
                    }

                    snippet = split.Aggregate((a, b) => a + " " + b);
                }
            }

            if (!GetIsPC(listener) || GetIsDM(listener) || GetIsDMPossessed(listener))
            {
                // Short circuit for a DM, NPC, or DM-possessed creature - they will always understand the text.
                return snippet;
            }

            // Let's grab the max rank for the listener skill, and then we roll for a successful translate based on that.
            var listenerId = GetObjectUUID(listener);
            var dbListener = DB.Get<Player>(listenerId);
            var rank = dbListener == null ?
                languageSkill.MaxRank :
                dbListener.Skills[language].Rank;
            var maxRank = languageSkill.MaxRank;

            var grantSenseXP = false;
            var statusEffectBonus = Stat.GetStatAdjustment(listener, StatType.LanguageComprehension);

            if (statusEffectBonus > 0)
            {
                rank += statusEffectBonus;
                grantSenseXP = true;
            }

            // Ensure we don't go over the maximum.
            if (rank > maxRank)
                rank = maxRank;

            if (rank == maxRank || speaker == listener)
            {
                // Guaranteed success - return original.
                return snippet;
            }

            var textAsForeignLanguage = translator.Translate(snippet);

            if (rank != 0)
            {
                var englishChance = (int)((rank / (float)maxRank) * 100);

                var originalSplit = snippet.Split(' ');
                var foreignSplit = textAsForeignLanguage.Split(' ');

                var endResult = new StringBuilder();

                // WARNING: We're making the assumption that originalSplit.Length == foreignSplit.Length.
                // If this assumption changes, the below logic needs to change too.
                for (var i = 0; i < originalSplit.Length; ++i)
                {
                    if (Random.Next(100) <= englishChance)
                    {
                        endResult.Append(originalSplit[i]);
                    }
                    else
                    {
                        endResult.Append(foreignSplit[i]);
                    }

                    endResult.Append(" ");
                }

                textAsForeignLanguage = endResult.ToString();
            }

            var now = DateTime.Now.Ticks;
            var lastSkillUpLow = GetLocalInt(listener, "LAST_LANGUAGE_SKILL_INCREASE_LOW");
            var lastSkillUpHigh = GetLocalInt(listener, "LAST_LANGUAGE_SKILL_INCREASE_HIGH");
            long lastSkillUp = lastSkillUpHigh;
            lastSkillUp = (lastSkillUp << 32) | (uint)lastSkillUpLow;
            var differenceInSeconds = (now - lastSkillUp) / 10000000;

            if (differenceInSeconds / 60 >= 2)
            {
                // Reward exp towards the language - we scale this with character count, maxing at 50 exp for 150 characters.
                // A bonus is given if listener's Social modifier is greater than zero.
                var amount = Math.Max(10, Math.Min(150, snippet.Length) / 3);
                var socialModifier = GetAbilityModifier(AbilityType.Social, listener);
                if (socialModifier > 0)
                {
                    amount += socialModifier * 10;
                }

                Skill.GiveSkillXP(listener, language, amount, false, false);

                // Grant Force XP if player is concentrating Comprehend Speech.
                if (grantSenseXP)
                    Skill.GiveSkillXP(listener, SkillType.Force, amount * 10, false, false);

                SetLocalInt(listener, "LAST_LANGUAGE_SKILL_INCREASE_LOW", (int)(now & 0xFFFFFFFF));
                SetLocalInt(listener, "LAST_LANGUAGE_SKILL_INCREASE_HIGH", (int)((now >> 32) & 0xFFFFFFFF));
            }

            return textAsForeignLanguage;
        }

        public static (byte, byte, byte) GetColor(SkillType language)
        {
            byte r = 0;
            byte g = 0;
            byte b = 0;

            switch (language)
            {
                case SkillType.Basic: r = 255; g = 255; b = 255; break;
                case SkillType.Arkanian: r = 190; g = 210; b = 245; break;
                case SkillType.Bothese: r = 132; g = 56; b = 18; break;
                case SkillType.Catharese: r = 235; g = 235; b = 199; break;
                case SkillType.Cheunh: r = 82; g = 143; b = 174; break;
                case SkillType.Dosh: r = 166; g = 181; b = 73; break;
                case SkillType.Droidspeak: r = 192; g = 192; b = 192; break;
                case SkillType.Huttese: r = 162; g = 74; b = 10; break;
                case SkillType.KelDor: r = 162; g = 162; b = 0; break;
                case SkillType.Mandoa: r = 255; g = 215; b = 0; break;
                case SkillType.Rodese: r = 82; g = 255; b = 82; break;
                case SkillType.Shyriiwook: r = 149; g = 125; b = 86; break;
                case SkillType.Togruti: r = 82; g = 82; b = 255; break;
                case SkillType.Twileki: r = 65; g = 105; b = 225; break;
                case SkillType.Zabraki: r = 255; g = 102; b = 102; break;
                case SkillType.Mirialan: r = 77; g = 230; b = 215; break;
                case SkillType.MonCalamarian: r = 128; g = 128; b = 192; break;
                case SkillType.Ugnaught: r = 255; g = 193; b = 233; break;
                case SkillType.Nautila: r = 76; g = 230; b = 104; break;
                case SkillType.Ewokese: r = 112; g = 28; b = 28; break;
                case SkillType.Echani: r = 216; g = 191; b = 255; break;
            }

            return (r, g, b);
        }

        public static string GetName(SkillType language)
        {
            switch (language)
            {
                case SkillType.Arkanian: return "Arkanian";
                case SkillType.Bothese: return "Bothese";
                case SkillType.Catharese: return "Catharese";
                case SkillType.Cheunh: return "Cheunh";
                case SkillType.Dosh: return "Dosh";
                case SkillType.Droidspeak: return "Droidspeak";
                case SkillType.Huttese: return "Huttese";
                case SkillType.KelDor: return "KelDor";
                case SkillType.Mandoa: return "Mandoa";
                case SkillType.Rodese: return "Rodese";
                case SkillType.Shyriiwook: return "Shyriiwook";
                case SkillType.Togruti: return "Togruti";
                case SkillType.Twileki: return "Twi'leki";
                case SkillType.Zabraki: return "Zabraki";
                case SkillType.Mirialan: return "Mirialan";
                case SkillType.MonCalamarian: return "Mon Calamarian";
                case SkillType.Ugnaught: return "Ugnaught";
                case SkillType.Nautila: return "Nautila";
                case SkillType.Ewokese: return "Ewokese";
                case SkillType.Echani: return "Echani";
            }

            return "Basic";
        }

        /// <summary>
        /// The one language a species is able to speak, or Invalid when it may speak any language it knows.
        /// Wookiees and astromechs understand other languages but cannot voice them.
        /// </summary>
        public static SkillType GetOnlySpokenLanguage(RacialType race)
        {
            return race switch
            {
                RacialType.Wookiee => SkillType.Shyriiwook,
                RacialType.Astromech => SkillType.Droidspeak,
                _ => SkillType.Invalid
            };
        }

        public static string GetOnlySpokenLanguageMessage(RacialType race)
        {
            return race == RacialType.Astromech
                ? "Astromechs can only speak Droidspeak."
                : "Wookiees can only speak Shyriiwook.";
        }

        public static SkillType GetActiveLanguage(uint obj)
        {
            var ret = GetLocalInt(obj, "ACTIVE_LANGUAGE");

            if (ret == 0)
            {
                return SkillType.Basic;
            }

            return (SkillType)ret;
        }

        public static void SetActiveLanguage(uint obj, SkillType language)
        {
            if (language == SkillType.Basic)
            {
                DeleteLocalInt(obj, "ACTIVE_LANGUAGE");
            }
            else
            {
                SetLocalInt(obj, "ACTIVE_LANGUAGE", (int)language);
            }
        }

        private static IEnumerable<LanguageCommand> _languages;

        public static IEnumerable<LanguageCommand> Languages
        {
            get
            {
                if (_languages == null)
                {
                    var languages = new List<LanguageCommand>
                    {
                        new LanguageCommand("Basic", SkillType.Basic, new [] { "basic" }),
                        new LanguageCommand("Arkanian", SkillType.Arkanian, new [] { "arkanian" }),
                        new LanguageCommand("Bothese", SkillType.Bothese, new[] {"bothese"}),
                        new LanguageCommand("Catharese", SkillType.Catharese, new []{"catharese"}),
                        new LanguageCommand("Cheunh", SkillType.Cheunh, new []{"cheunh"}),
                        new LanguageCommand("Dosh", SkillType.Dosh, new []{"dosh"}),
                        new LanguageCommand("Droidspeak", SkillType.Droidspeak, new []{"droidspeak"}),
                        new LanguageCommand("Echani", SkillType.Echani, new []{"echani"}),
                        new LanguageCommand("Huttese", SkillType.Huttese, new []{"huttese"}),
                        new LanguageCommand("KelDor", SkillType.KelDor, new []{"keldor"}),
                        new LanguageCommand("Mando'a", SkillType.Mandoa, new []{"mandoa"}),
                        new LanguageCommand("Mirialan", SkillType.Mirialan, new []{"mirialan"}),
                        new LanguageCommand("Mon Calamarian", SkillType.MonCalamarian, new []{"moncalamarian", "moncal"}),
                        new LanguageCommand("Nautila", SkillType.Nautila, new []{ "nautila", "nautolan" }),
                        new LanguageCommand("Rodese", SkillType.Rodese, new []{"rodese", "rodian"}),
                        new LanguageCommand("Shyriiwook", SkillType.Shyriiwook, new []{"shyriiwook", "wookieespeak"}),
                        new LanguageCommand("Togruti", SkillType.Togruti, new []{"togruti"}),
                        new LanguageCommand("Twi'leki", SkillType.Twileki, new []{"twileki", "ryl"}),
                        new LanguageCommand("Ugnaught", SkillType.Ugnaught, new []{"ugnaught"}),
                        new LanguageCommand("Zabraki", SkillType.Zabraki, new []{"zabraki", "zabrak"}),
                        new LanguageCommand("Ewokese", SkillType.Ewokese, new []{"ewokese", "yubnub"}),
                    };

                    _languages = languages;
                }

                return _languages;
            }
        }

        /// <summary>
        /// Raises a language to its maximum rank.
        /// Languages don't level up like normal skills (no stat increases, SP, etc.),
        /// so it's safe to set the rank directly.
        /// </summary>
        /// <param name="dbPlayer">The player entity.</param>
        /// <param name="language">The language to master.</param>
        public static void Master(Player dbPlayer, SkillType language)
        {
            var maxRank = Skill.GetSkillDetails(language).MaxRank;
            if (!dbPlayer.Skills.TryGetValue(language, out var playerSkill))
            {
                playerSkill = new PlayerSkill();
                dbPlayer.Skills[language] = playerSkill;
            }

            playerSkill.Rank = maxRank;
            playerSkill.XP = Skill.GetRequiredXP(maxRank) - 1;
        }

        /// <summary>
        /// Raises a language to its maximum rank when it is below it.
        /// </summary>
        /// <param name="dbPlayer">The player entity.</param>
        /// <param name="language">The language to master.</param>
        /// <returns>True when the language was raised and the record needs saving.</returns>
        public static bool EnsureMastered(Player dbPlayer, SkillType language)
        {
            if (dbPlayer.Skills.TryGetValue(language, out var playerSkill) &&
                playerSkill.Rank >= Skill.GetSkillDetails(language).MaxRank)
                return false;

            Master(dbPlayer, language);
            return true;
        }

        /// <summary>
        /// Retrieves the languages a player has not yet mastered, in display order.
        /// </summary>
        /// <param name="dbPlayer">The player entity.</param>
        /// <returns>The languages below their maximum rank.</returns>
        public static List<SkillType> GetUnmasteredLanguages(Player dbPlayer)
        {
            return Skill.GetActiveSkillsByCategoryForDisplay(SkillCategoryType.Languages)
                .Where(language => !dbPlayer.Skills.TryGetValue(language.Key, out var playerSkill) ||
                                   playerSkill.Rank < language.Value.MaxRank)
                .Select(language => language.Key)
                .ToList();
        }

        /// <summary>
        /// Spends one language token to master a language the player has not mastered yet.
        /// The caller is responsible for saving the player entity.
        /// </summary>
        /// <param name="dbPlayer">The player entity.</param>
        /// <param name="language">The language to master.</param>
        /// <returns>true if a token was spent, false otherwise.</returns>
        public static bool TryMasterWithToken(Player dbPlayer, SkillType language)
        {
            if (!dbPlayer.Currencies.TryGetValue(CurrencyType.LanguageToken, out var tokens) || tokens <= 0)
                return false;

            if (!GetUnmasteredLanguages(dbPlayer).Contains(language))
                return false;

            dbPlayer.Currencies[CurrencyType.LanguageToken] = tokens - 1;
            Master(dbPlayer, language);
            return true;
        }
    }
}
