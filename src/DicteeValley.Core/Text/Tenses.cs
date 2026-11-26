using System.Collections.Generic;

namespace DicteeValley.Core.Text
{
    /// <summary>Canonical names for verb tenses, so "Imparfait", "à l'imparfait" and "imparfait" all match.</summary>
    public static class Tenses
    {
        /// <summary>The canonical key for the présent.</summary>
        public const string Present = "present";

        /// <summary>The canonical key for the imparfait.</summary>
        public const string Imparfait = "imparfait";

        /// <summary>The canonical key for the futur simple.</summary>
        public const string FuturSimple = "futur simple";

        /// <summary>Alternative spellings, keyed by folded text.</summary>
        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>
        {
            ["present"] = Present,
            ["present de l'indicatif"] = Present,
            ["indicatif present"] = Present,
            ["imparfait"] = Imparfait,
            ["imparfait de l'indicatif"] = Imparfait,
            ["futur"] = FuturSimple,
            ["futur simple"] = FuturSimple
        };

        /// <summary>Display names (with accents) for the known tenses.</summary>
        private static readonly Dictionary<string, string> DisplayNames = new Dictionary<string, string>
        {
            [Present] = "présent",
            [Imparfait] = "imparfait",
            [FuturSimple] = "futur simple"
        };

        /// <summary>Leading words a teacher may put before the tense ("verbes à l'imparfait", "verbes au présent").</summary>
        private static readonly string[] LeadIns = { "a l'", "de l'", "au ", "du ", "en ", "a ", "de ", "- ", ": " };

        /// <summary>Convert free text to a canonical tense key.</summary>
        /// <param name="raw">The tense as written (any case, with or without accents).</param>
        /// <returns>The canonical key, or the folded text if the tense is not a known one; empty if nothing was given.</returns>
        public static string Canonical(string? raw)
        {
            string folded = FrenchText.Fold(raw);
            bool stripped = true;
            while (stripped)
            {
                stripped = false;
                foreach (string leadIn in LeadIns)
                {
                    if (folded.StartsWith(leadIn, System.StringComparison.Ordinal))
                    {
                        folded = folded.Substring(leadIn.Length).Trim();
                        stripped = true;
                    }
                }
            }
            return Aliases.TryGetValue(folded, out string? canonical) ? canonical : folded;
        }

        /// <summary>Get the name to show on screen for a canonical tense key.</summary>
        /// <param name="key">The canonical key.</param>
        /// <returns>The display name (falls back to the key itself).</returns>
        public static string Display(string key)
        {
            return DisplayNames.TryGetValue(key, out string? name) ? name : key;
        }
    }
}
