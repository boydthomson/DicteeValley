using System.Globalization;
using System.Text;

namespace DicteeValley.Core.Text
{
    /// <summary>Text helpers shared by the parser and the grader (normalisation, accent stripping...).</summary>
    public static class FrenchText
    {
        /// <summary>Characters which people type (or word processors insert) in place of a plain apostrophe.</summary>
        private const string ApostropheLookalikes = "’‘ʼ`´′";

        /// <summary>Normalise a whole document: Unicode NFC, plain apostrophes, no BOM, plain spaces.</summary>
        /// <param name="text">The raw text (may be null).</param>
        /// <returns>The normalised text, never null.</returns>
        public static string NormalizeDocument(string? text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            // NFC first so that "e" + combining accent becomes a single "é" character.
            string nfc = text.Normalize(NormalizationForm.FormC);
            var sb = new StringBuilder(nfc.Length);
            foreach (char c in nfc)
            {
                if (c == '﻿')
                    continue; // byte-order mark which survived decoding
                if (ApostropheLookalikes.IndexOf(c) >= 0)
                    sb.Append('\'');
                else if (c == ' ' || c == ' ' || c == ' ')
                    sb.Append(' '); // non-breaking / thin spaces pasted from emails
                else
                    sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Clean one item for display: normalise, trim, and collapse runs of whitespace to one space.</summary>
        /// <param name="text">The raw text (may be null).</param>
        /// <returns>The cleaned text, never null.</returns>
        public static string Clean(string? text)
        {
            string doc = NormalizeDocument(text);
            var sb = new StringBuilder(doc.Length);
            bool pendingSpace = false;
            foreach (char c in doc)
            {
                if (char.IsWhiteSpace(c))
                {
                    pendingSpace = sb.Length > 0; // drops leading whitespace
                    continue;
                }
                if (pendingSpace)
                    sb.Append(' ');
                pendingSpace = false;
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Build the comparison key for an answer: cleaned, lower-case, and with no space after an apostrophe.</summary>
        /// <remarks>Accents are kept: "à" and "a" produce different keys.</remarks>
        /// <param name="text">The raw text (may be null).</param>
        /// <returns>The comparison key, never null.</returns>
        public static string Key(string? text)
        {
            string cleaned = Clean(text).ToLowerInvariant();
            // "s' affronter" and "s'affronter" are the same answer.
            return cleaned.Replace("' ", "'").Replace(" '", "'");
        }

        /// <summary>Remove diacritics (é → e, ç → c) and expand ligatures (œ → oe). Case is preserved.</summary>
        /// <param name="text">The text to strip (may be null).</param>
        /// <returns>The text without accents, never null.</returns>
        public static string StripAccents(string? text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            string decomposed = text.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
            {
                switch (c)
                {
                    case 'œ': sb.Append("oe"); continue;
                    case 'Œ': sb.Append("OE"); continue;
                    case 'æ': sb.Append("ae"); continue;
                    case 'Æ': sb.Append("AE"); continue;
                }
                // Combining marks are the accents themselves once the text is decomposed.
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        /// <summary>Build an accent-insensitive, case-insensitive key (used for section headers and tense names).</summary>
        /// <param name="text">The raw text (may be null).</param>
        /// <returns>The folded key, never null.</returns>
        public static string Fold(string? text)
        {
            return StripAccents(Key(text));
        }

        /// <summary>Whether a word starts with a vowel sound for elision purposes (je → j').</summary>
        /// <param name="word">The word to check.</param>
        /// <returns>True if the first letter is a vowel (accented or not).</returns>
        public static bool StartsWithVowel(string? word)
        {
            string folded = Fold(word);
            return folded.Length > 0 && "aeiouy".IndexOf(folded[0]) >= 0;
        }

        /// <summary>Whether the text contains at least one letter.</summary>
        /// <param name="text">The text to check.</param>
        /// <returns>True if any character is a letter.</returns>
        public static bool HasLetter(string? text)
        {
            if (text == null)
                return false;
            foreach (char c in text)
            {
                if (char.IsLetter(c))
                    return true;
            }
            return false;
        }
    }
}
