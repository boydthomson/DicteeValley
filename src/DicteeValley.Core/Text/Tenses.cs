using DicteeValley.Core.Language;

namespace DicteeValley.Core.Text
{
    /// <summary>French tense keys and helpers. Language-aware code should use <see cref="LanguagePack"/> instead.</summary>
    public static class Tenses
    {
        /// <summary>The canonical key for the French présent.</summary>
        public const string Present = "present";

        /// <summary>The canonical key for the French imparfait.</summary>
        public const string Imparfait = "imparfait";

        /// <summary>The canonical key for the French futur simple.</summary>
        public const string FuturSimple = "futur simple";

        /// <summary>Convert free text to a canonical French tense key.</summary>
        /// <param name="raw">The tense as written (any case, with or without accents).</param>
        /// <returns>The canonical key, or the folded text if the tense is not a known one; empty if nothing was given.</returns>
        public static string Canonical(string? raw)
        {
            return LanguagePack.Default.CanonicalTense(raw);
        }

        /// <summary>Get the name to show on screen for a canonical French tense key.</summary>
        /// <param name="key">The canonical key.</param>
        /// <returns>The display name (falls back to the key itself).</returns>
        public static string Display(string key)
        {
            return LanguagePack.Default.TenseDisplay(key);
        }
    }
}
