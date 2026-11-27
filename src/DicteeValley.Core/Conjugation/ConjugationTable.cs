using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using DicteeValley.Core.Language;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Model;
using DicteeValley.Core.Text;

namespace DicteeValley.Core.Conjugation
{
    /// <summary>Hand-checked conjugations loaded from <c>conjugations.json</c> (verb → tense → six persons).</summary>
    /// <remarks>Deliberately NOT a general conjugator: a verb or tense which is not in the file is simply unavailable.</remarks>
    public sealed class ConjugationTable
    {
        /// <summary>The forms, keyed by "verb|tense".</summary>
        private readonly Dictionary<string, string[]> forms = new Dictionary<string, string[]>();

        /// <summary>The language of the table (decides how tense names are matched).</summary>
        private LanguagePack language = LanguagePack.Default;

        /// <summary>The number of verb/tense entries loaded.</summary>
        public int Count => this.forms.Count;

        /// <summary>Parse the JSON text of <c>conjugations.json</c>. Never throws: bad entries are logged and skipped.</summary>
        /// <param name="json">The JSON text.</param>
        /// <param name="logger">Where to report problems.</param>
        /// <param name="language">The language of the file; null for French.</param>
        /// <returns>The table (empty if the JSON is unusable).</returns>
        public static ConjugationTable Parse(string? json, IDicteeLogger? logger = null, LanguagePack? language = null)
        {
            logger ??= NullDicteeLogger.Instance;
            var table = new ConjugationTable { language = language ?? LanguagePack.Default };
            if (string.IsNullOrWhiteSpace(json))
            {
                logger.Error("conjugations.json is empty: no conjugation questions will be asked.");
                return table;
            }

            try
            {
                var options = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
                using JsonDocument doc = JsonDocument.Parse(json, options);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    logger.Error("conjugations.json must be an object keyed by verb: no conjugation questions will be asked.");
                    return table;
                }

                foreach (JsonProperty verb in doc.RootElement.EnumerateObject())
                {
                    if (verb.Value.ValueKind != JsonValueKind.Object)
                    {
                        logger.Warn($"conjugations.json: entry \"{verb.Name}\" is not an object of tenses; skipped.");
                        continue;
                    }
                    foreach (JsonProperty tense in verb.Value.EnumerateObject())
                    {
                        string[]? six = ReadSixForms(tense.Value);
                        if (six == null)
                        {
                            logger.Warn($"conjugations.json: {verb.Name} / {tense.Name} must be a list of exactly six non-empty forms; skipped.");
                            continue;
                        }
                        table.forms[table.MakeKey(verb.Name, tense.Name)] = six;
                    }
                }
                logger.Debug($"conjugations.json loaded: {table.Count} verb/tense entries.");
            }
            catch (JsonException ex)
            {
                logger.Error($"conjugations.json is not valid JSON ({ex.Message}): no conjugation questions will be asked.");
            }
            return table;
        }

        /// <summary>Look up the six forms (je, tu, il, nous, vous, ils) of a verb in a tense.</summary>
        /// <param name="infinitive">The infinitive, e.g. "faire".</param>
        /// <param name="tense">The tense (any spelling accepted by <see cref="Tenses.Canonical"/>).</param>
        /// <param name="sixForms">The six forms when found.</param>
        /// <returns>True if the verb and tense are in the table.</returns>
        public bool TryGet(string infinitive, string tense, out string[] sixForms)
        {
            if (this.forms.TryGetValue(this.MakeKey(infinitive, tense), out string[]? found))
            {
                sixForms = found;
                return true;
            }
            sixForms = Array.Empty<string>();
            return false;
        }

        /// <summary>List the verb/tense combinations of a week which are not in the table.</summary>
        /// <param name="week">The week to check.</param>
        /// <returns>Human-readable descriptions such as "acheter (futur simple)"; empty if nothing is missing.</returns>
        public List<string> FindMissing(WeekList week)
        {
            var missing = new List<string>();
            foreach (VerbSet set in week.Verbs)
            {
                missing.AddRange(set.Infinitives.Where(verb => !this.TryGet(verb, set.Tense, out _)).Select(verb => $"{verb} ({this.language.TenseDisplay(set.Tense)})"));
            }
            return missing;
        }

        /// <summary>Build the dictionary key for a verb and tense.</summary>
        /// <param name="infinitive">The infinitive.</param>
        /// <param name="tense">The tense in any accepted spelling.</param>
        /// <returns>The key.</returns>
        private string MakeKey(string infinitive, string tense)
        {
            return FrenchText.Key(infinitive) + "|" + this.language.CanonicalTense(tense);
        }

        /// <summary>Read a JSON array of exactly six non-empty strings.</summary>
        /// <param name="element">The JSON element.</param>
        /// <returns>The forms, or null if the element is not valid.</returns>
        private static string[]? ReadSixForms(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != 6)
                return null;
            var six = new string[6];
            int i = 0;
            foreach (JsonElement item in element.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                    return null;
                string form = FrenchText.Clean(item.GetString());
                if (form.Length == 0)
                    return null;
                six[i++] = form;
            }
            return six;
        }
    }
}
