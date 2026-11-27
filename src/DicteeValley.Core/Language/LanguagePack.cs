using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Text;

namespace DicteeValley.Core.Language
{
    /// <summary>One grammatical person for conjugation questions.</summary>
    public sealed class PersonSpec
    {
        /// <summary>What is shown in the prompt, e.g. "il / elle / on".</summary>
        public string Prompt { get; set; } = "";

        /// <summary>The pronouns accepted in front of the verb; the first is used in the model answer.</summary>
        public List<string> Pronouns { get; set; } = new List<string>();

        /// <summary>Whether this person is quizzed (e.g. switch off "vosotros" for Latin American Spanish).</summary>
        public bool Enabled { get; set; } = true;
    }

    /// <summary>One verb tense: its key in the conjugation file, its display name and other spellings.</summary>
    public sealed class TenseSpec
    {
        /// <summary>The canonical key, without accents (e.g. "imparfait", "futur simple").</summary>
        public string Key { get; set; } = "";

        /// <summary>The name shown on screen (e.g. "présent").</summary>
        public string Display { get; set; } = "";

        /// <summary>Other ways teachers write it (accents and case do not matter).</summary>
        public List<string> Aliases { get; set; } = new List<string>();
    }

    /// <summary>Everything that depends on the language being practised: file keywords, grammar and on-screen text.</summary>
    /// <remarks>
    /// French is built in (<see cref="Default"/>). Other languages are JSON files in the mod's <c>languages</c>
    /// folder; anything a file leaves out falls back to the French value, with a warning for missing text.
    /// </remarks>
    public sealed class LanguagePack
    {
        /// <summary>The built-in French pack.</summary>
        public static readonly LanguagePack Default = French();

        /// <summary>The "and" separator regex, built on first use.</summary>
        private Regex? andSeparator;

        /// <summary>The infinitive regex, built on first use.</summary>
        private Regex? infinitive;

        /// <summary>The language code, e.g. "fr" or "es".</summary>
        public string Code { get; set; } = "";

        /// <summary>The language's own name, for logs.</summary>
        public string Name { get; set; } = "";

        /// <summary>Words which, anywhere in a section header, start a word list ("mots", "palabras").</summary>
        public List<string> HeaderWords { get; set; } = new List<string>();

        /// <summary>Header prefixes for a difficulty tier ("palier", "nivel").</summary>
        public List<string> HeaderTier { get; set; } = new List<string>();

        /// <summary>Header prefixes for a verb list ("verbe", "verbo").</summary>
        public List<string> HeaderVerbs { get; set; } = new List<string>();

        /// <summary>Header prefixes for homophones.</summary>
        public List<string> HeaderHomophones { get; set; } = new List<string>();

        /// <summary>Header prefixes for the dictation date ("dictee", "dictado").</summary>
        public List<string> HeaderDate { get; set; } = new List<string>();

        /// <summary>The word(s) for "and" between the last two verbs of a list ("et", "y").</summary>
        public List<string> VerbListAnd { get; set; } = new List<string>();

        /// <summary>Words which may precede a tense name in a header ("à l'", "au", "en").</summary>
        public List<string> TenseLeadIns { get; set; } = new List<string>();

        /// <summary>The tenses this language's conjugation file can contain.</summary>
        public List<TenseSpec> Tenses { get; set; } = new List<TenseSpec>();

        /// <summary>A regular expression (lower-case text) which an infinitive must match.</summary>
        public string InfinitivePattern { get; set; } = "";

        /// <summary>The twelve month names, in order.</summary>
        public List<string> Months { get; set; } = new List<string>();

        /// <summary>The six grammatical persons, in conjugation-table order.</summary>
        public List<PersonSpec> Persons { get; set; } = new List<PersonSpec>();

        /// <summary>The first-person pronoun to use before a vowel (French "j'"); empty if the language has no elision.</summary>
        public string ElidedFirstPerson { get; set; } = "";

        /// <summary>Articles and determiners written as a separate word ("un", "la", "los").</summary>
        public List<string> Determiners { get; set; } = new List<string>();

        /// <summary>Lead words joined with an apostrophe ("l'", "d'", "s'").</summary>
        public List<string> ElidedLeads { get; set; } = new List<string>();

        /// <summary>Lead words which are a reflexive pronoun rather than a determiner ("se", "s'").</summary>
        public List<string> ReflexiveLeads { get; set; } = new List<string>();

        /// <summary>The on-screen accent buttons, separated by spaces.</summary>
        public string AccentButtons { get; set; } = "";

        /// <summary>The game font asset for small text (must contain the language's letters).</summary>
        public string SmallFontAsset { get; set; } = "";

        /// <summary>The game font asset for large text.</summary>
        public string BigFontAsset { get; set; } = "";

        /// <summary>The conjugation data file in the mod's <c>assets</c> folder.</summary>
        public string ConjugationsFile { get; set; } = "";

        /// <summary>The ways Pierre asks for help with a mission.</summary>
        public List<string> MissionPitches { get; set; } = new List<string>();

        /// <summary>All on-screen text, by key. <c>{0}</c>, <c>{1}</c> are placeholders.</summary>
        public Dictionary<string, string> Strings { get; set; } = new Dictionary<string, string>();

        /// <summary>The regex matching "and" between two verbs.</summary>
        public Regex AndSeparator => this.andSeparator ??= new Regex(
            this.VerbListAnd.Count == 0 ? @"(?!)" : @"\s+(?:" + string.Join("|", this.VerbListAnd.Select(Regex.Escape)) + @")\s+",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>The regex an infinitive must match (falls back to "any single word" if the pattern is invalid).</summary>
        public Regex Infinitive
        {
            get
            {
                if (this.infinitive == null)
                {
                    try
                    {
                        this.infinitive = new Regex(this.InfinitivePattern, RegexOptions.CultureInvariant);
                    }
                    catch (ArgumentException)
                    {
                        this.infinitive = new Regex(@"^\p{L}+$", RegexOptions.CultureInvariant);
                    }
                }
                return this.infinitive;
            }
        }

        /// <summary>The key of the tense used when a verb list names none.</summary>
        public string DefaultTenseKey => this.Tenses.Count > 0 ? this.Tenses[0].Key : "";

        /// <summary>Get on-screen text by key, filling in placeholders.</summary>
        /// <param name="key">The text key.</param>
        /// <param name="args">Values for <c>{0}</c>, <c>{1}</c>...</param>
        /// <returns>The text; the French text if this pack lacks the key; the key itself as a last resort.</returns>
        public string T(string key, params object[] args)
        {
            if (!this.Strings.TryGetValue(key, out string? template) && !Default.Strings.TryGetValue(key, out template))
                return key;
            try
            {
                return args.Length == 0 ? template : string.Format(template, args);
            }
            catch (FormatException)
            {
                return template; // a translation with bad placeholders must not crash the menu
            }
        }

        /// <summary>Convert a tense as written by a teacher to its canonical key.</summary>
        /// <param name="raw">The tense text (any case, with or without accents or lead-in words).</param>
        /// <returns>The key of a known tense, or the cleaned text if it is not known; empty if nothing was given.</returns>
        public string CanonicalTense(string? raw)
        {
            string folded = FrenchText.Fold(raw);
            bool stripped = true;
            while (stripped)
            {
                stripped = false;
                foreach (string leadIn in this.TenseLeadIns)
                {
                    string lead = FrenchText.StripAccents(leadIn.ToLowerInvariant());
                    if (lead.Length > 0 && folded.StartsWith(lead, StringComparison.Ordinal))
                    {
                        folded = folded.Substring(lead.Length).Trim();
                        stripped = true;
                    }
                }
            }
            foreach (TenseSpec tense in this.Tenses)
            {
                if (FrenchText.Fold(tense.Key) == folded || FrenchText.Fold(tense.Display) == folded || tense.Aliases.Any(a => FrenchText.Fold(a) == folded))
                    return tense.Key;
            }
            return folded;
        }

        /// <summary>Get the on-screen name of a tense.</summary>
        /// <param name="key">The canonical key.</param>
        /// <returns>The display name, or the key itself if the tense is not known.</returns>
        public string TenseDisplay(string key)
        {
            TenseSpec? tense = this.Tenses.FirstOrDefault(t => t.Key == key);
            return tense == null || tense.Display.Length == 0 ? key : tense.Display;
        }

        /// <summary>Load a pack from JSON. Never throws.</summary>
        /// <param name="json">The JSON text of a language file.</param>
        /// <param name="logger">Where to report problems.</param>
        /// <returns>The pack, completed from the French defaults; null if the JSON is unusable.</returns>
        public static LanguagePack? Load(string? json, IDicteeLogger? logger = null)
        {
            logger ??= NullDicteeLogger.Instance;
            if (string.IsNullOrWhiteSpace(json))
            {
                logger.Error("The language file is empty.");
                return null;
            }

            LanguagePack? pack;
            try
            {
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip };
                pack = JsonSerializer.Deserialize<LanguagePack>(json, options);
            }
            catch (JsonException ex)
            {
                logger.Error($"The language file is not valid JSON: {ex.Message}");
                return null;
            }
            if (pack == null)
            {
                logger.Error("The language file contains no data.");
                return null;
            }

            pack.CompleteFrom(Default, logger);
            return pack;
        }

        /// <summary>Fill in anything this pack leaves out, so a partial language file still works.</summary>
        /// <param name="fallback">The pack to copy missing values from.</param>
        /// <param name="logger">Where to report what was filled in.</param>
        private void CompleteFrom(LanguagePack fallback, IDicteeLogger logger)
        {
            string name = string.IsNullOrEmpty(this.Code) ? "(no code)" : this.Code;

            // Grammar the quiz cannot work without: fall back and say so, because the fallback is French grammar.
            if (this.Persons == null || this.Persons.Count != 6 || this.Persons.Any(p => p == null || p.Pronouns == null || p.Pronouns.Count == 0))
            {
                logger.Warn($"Language {name}: \"Persons\" must list exactly six persons, each with at least one pronoun; using the French ones.");
                this.Persons = fallback.Persons;
            }
            if (this.Tenses == null || this.Tenses.Count == 0 || this.Tenses.Any(t => t == null || string.IsNullOrWhiteSpace(t.Key)))
            {
                logger.Warn($"Language {name}: \"Tenses\" is missing or has an entry without a Key; using the French tenses.");
                this.Tenses = fallback.Tenses;
            }
            foreach (TenseSpec tense in this.Tenses)
                tense.Aliases ??= new List<string>();

            // Lists where "empty" is a legitimate choice (no elision, no reflexive lead words) are only null-guarded.
            this.ElidedLeads ??= new List<string>();
            this.ReflexiveLeads ??= new List<string>();
            this.Determiners ??= new List<string>();
            this.VerbListAnd ??= new List<string>();
            this.TenseLeadIns ??= new List<string>();
            this.ElidedFirstPerson ??= "";
            this.AccentButtons ??= "";

            // Keywords and assets: an empty value would make the feature unusable, so fall back quietly.
            if (this.HeaderWords == null || this.HeaderWords.Count == 0) this.HeaderWords = fallback.HeaderWords;
            if (this.HeaderTier == null || this.HeaderTier.Count == 0) this.HeaderTier = fallback.HeaderTier;
            if (this.HeaderVerbs == null || this.HeaderVerbs.Count == 0) this.HeaderVerbs = fallback.HeaderVerbs;
            if (this.HeaderHomophones == null || this.HeaderHomophones.Count == 0) this.HeaderHomophones = fallback.HeaderHomophones;
            if (this.HeaderDate == null || this.HeaderDate.Count == 0) this.HeaderDate = fallback.HeaderDate;
            if (this.Months == null || this.Months.Count != 12) this.Months = fallback.Months;
            if (string.IsNullOrWhiteSpace(this.InfinitivePattern)) this.InfinitivePattern = @"^\p{L}+$";
            if (string.IsNullOrWhiteSpace(this.SmallFontAsset)) this.SmallFontAsset = fallback.SmallFontAsset;
            if (string.IsNullOrWhiteSpace(this.BigFontAsset)) this.BigFontAsset = fallback.BigFontAsset;
            if (string.IsNullOrWhiteSpace(this.ConjugationsFile)) this.ConjugationsFile = $"conjugations.{this.Code}.json";
            if (this.MissionPitches == null || this.MissionPitches.Count == 0) this.MissionPitches = fallback.MissionPitches;

            this.Strings ??= new Dictionary<string, string>();
            List<string> missing = fallback.Strings.Keys.Where(key => !this.Strings.ContainsKey(key)).ToList();
            if (missing.Count > 0)
                logger.Warn($"Language {name}: {missing.Count} text(s) are not translated and will appear in French: {string.Join(", ", missing)}");
        }

        /// <summary>Build the French pack.</summary>
        /// <returns>A new pack.</returns>
        private static LanguagePack French()
        {
            return new LanguagePack
            {
                Code = "fr",
                Name = "Français",
                HeaderWords = { "mots", "mot" },
                HeaderTier = { "palier" },
                HeaderVerbs = { "verbe" },
                HeaderHomophones = { "homophone" },
                HeaderDate = { "dictee" },
                VerbListAnd = { "et" },
                TenseLeadIns = { "a l'", "de l'", "au ", "du ", "en ", "a ", "de ", "- ", ": " },
                Tenses =
                {
                    new TenseSpec { Key = "present", Display = "présent", Aliases = { "présent de l'indicatif", "indicatif présent" } },
                    new TenseSpec { Key = "imparfait", Display = "imparfait", Aliases = { "imparfait de l'indicatif" } },
                    new TenseSpec { Key = "futur simple", Display = "futur simple", Aliases = { "futur" } }
                },
                InfinitivePattern = @"^(se |s')?\p{L}+(er|ir|re)$",
                Months = { "janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre" },
                Persons =
                {
                    new PersonSpec { Prompt = "je", Pronouns = { "je" } },
                    new PersonSpec { Prompt = "tu", Pronouns = { "tu" } },
                    new PersonSpec { Prompt = "il / elle / on", Pronouns = { "il", "elle", "on" } },
                    new PersonSpec { Prompt = "nous", Pronouns = { "nous" } },
                    new PersonSpec { Prompt = "vous", Pronouns = { "vous" } },
                    new PersonSpec { Prompt = "ils / elles", Pronouns = { "ils", "elles" } }
                },
                ElidedFirstPerson = "j'",
                Determiners = { "un", "une", "des", "le", "la", "les", "du", "de", "au", "aux" },
                ElidedLeads = { "l'", "d'", "s'" },
                ReflexiveLeads = { "se", "s'" },
                AccentButtons = "é è ê ë à â ç î ï ô ù û œ '",
                SmallFontAsset = "Fonts/SmallFont.fr-FR",
                BigFontAsset = "Fonts/SpriteFont1.fr-FR",
                ConjugationsFile = "conjugations.json",
                MissionPitches =
                {
                    "Pierre : « J'ai perdu toutes mes étiquettes ! Peux-tu m'aider à les réécrire sans fautes ? »",
                    "Pierre : « Un client exigeant veut une commande écrite parfaitement. Tu veux bien t'en occuper ? »",
                    "Pierre : « Mon catalogue est plein d'erreurs... J'ai besoin de quelqu'un qui écrit bien ! »",
                    "Pierre : « Mission spéciale du magasin ! Quelques mots à écrire, et une belle récompense. »"
                },
                Strings =
                {
                    ["grade.correct"] = "Bravo !",
                    ["grade.empty"] = "Écris ta réponse, puis appuie sur Entrée.",
                    ["grade.elision"] = "Presque ! Devant une voyelle, « je » devient « j' ».",
                    ["grade.accents"] = "Presque ! Vérifie les accents.",
                    ["grade.leadMissing.det"] = "Le mot est bien écrit, mais il manque le déterminant.",
                    ["grade.leadMissing.refl"] = "Le verbe est bien écrit, mais il manque le pronom « se ».",
                    ["grade.leadWrong.det"] = "Le mot est bien écrit, mais vérifie le déterminant.",
                    ["grade.leadWrong.refl"] = "Le verbe est bien écrit, mais vérifie le pronom « se ».",
                    ["grade.wordWrong.det"] = "Le déterminant est bon, mais vérifie l'orthographe du mot.",
                    ["grade.wordWrong.refl"] = "Le pronom est bon, mais vérifie l'orthographe du verbe.",
                    ["grade.wrong"] = "Pas tout à fait.",
                    ["q.conjugate"] = "Conjugue le verbe.",
                    ["q.plural"] = "Écris le pluriel.",
                    ["q.pluralPrompt"] = "{0} → au pluriel : …",
                    ["q.lcw"] = "Regarde bien, puis écris de mémoire.",
                    ["menu.title"] = "Dictée",
                    ["menu.missionTitle"] = "Mission de Pierre",
                    ["menu.streak"] = "Série : {0}",
                    ["menu.correctAnswer"] = "La bonne réponse :",
                    ["menu.copyIt"] = "Recopie-la pour continuer.",
                    ["menu.memorized"] = "J'ai mémorisé (Entrée)",
                    ["menu.hidden"] = "Le mot est caché.",
                    ["menu.fromMemory"] = "Écris-le de mémoire.",
                    ["menu.validate"] = "Valider",
                    ["menu.enterHint"] = "Entrée : valider",
                    ["menu.retypeOk"] = "Bien recopié ! On y reviendra un peu plus tard.",
                    ["menu.retypeBad"] = "Recopie exactement la bonne réponse.",
                    ["menu.perfect"] = "Sans faute ! Bravo !",
                    ["menu.bravo"] = "Bravo !",
                    ["menu.continue"] = "Continuer (Entrée)",
                    ["menu.done"] = "Séance terminée.",
                    ["sum.score"] = "Bonnes réponses : {0}. Erreurs : {1}.",
                    ["sum.reward"] = "Récompense : {0} pièces d'or.",
                    ["sum.rewardPerfect"] = "Récompense : {0} pièces d'or + {1} de bonus sans faute !",
                    ["sum.rewardAlready"] = "Récompense déjà reçue aujourd'hui.",
                    ["sum.streak"] = "Jours de suite : {0}.",
                    ["sum.pierreWaiting"] = "Passe voir Pierre : il a une mission pour toi !",
                    ["sum.review"] = "À revoir : {0}.",
                    ["mission.done"] = "Mission accomplie ! Pierre est ravi.",
                    ["mission.gift"] = "Cadeau : {0}.",
                    ["mission.bonus"] = "Bonus sans faute : {0} !",
                    ["mission.friend"] = "Pierre t'apprécie encore plus.",
                    ["mission.offer"] = "Mission : {0} bonnes réponses. Récompense : {1} pièces d'or et un cadeau !",
                    ["mission.yes"] = "Oui, j'accepte !",
                    ["mission.no"] = "Plus tard",
                    ["hud.mission"] = "Pierre a une mission pour toi !",
                    ["hud.bypass"] = "Dictée : séance passée (parent)."
                }
            };
        }
    }
}
