using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using DicteeValley.Core.Model;
using DicteeValley.Core.Text;

namespace DicteeValley.Core.Parsing
{
    /// <summary>Options for <see cref="WordListParser"/>.</summary>
    public sealed class ParseOptions
    {
        /// <summary>The tense used for a <c>verbes:</c> section which does not name one.</summary>
        public string DefaultTense { get; set; } = Tenses.Present;

        /// <summary>The year assumed for a dictée date written without one (e.g. "27 novembre"); null = unknown.</summary>
        public int? DefaultYear { get; set; }
    }

    /// <summary>Parses the forgiving weekly text format into a <see cref="WeekList"/>. Pure: no I/O, never throws.</summary>
    /// <remarks>
    /// Format summary: optional section headers ending with a colon (<c>mots</c>, <c>palier 2</c>, <c>palier 3</c>,
    /// <c>palier 2 et 3</c>, <c>verbes &lt;temps&gt;</c>, <c>homophones</c>, <c>dictée</c>), items separated by commas
    /// or newlines, <c>x/y</c> for singular/plural (or a homophone set), and <c>#</c> comment lines.
    /// </remarks>
    public static class WordListParser
    {
        /// <summary>The longest item accepted; anything longer is almost certainly a pasted sentence.</summary>
        private const int MaxItemLength = 60;

        /// <summary>Item separators: comma, semicolon, or a period which ends a sentence.</summary>
        private static readonly Regex Separator = new Regex(@"[,;]|\.(?=\s|$)", RegexOptions.Compiled);

        /// <summary>"et" between two verbs ("prendre et venir").</summary>
        private static readonly Regex EtSeparator = new Regex(@"\s+et\s+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>An infinitive, optionally reflexive ("se succéder", "s'affronter").</summary>
        private static readonly Regex Infinitive = new Regex(@"^(se |s')?\p{L}+(er|ir|re)$", RegexOptions.Compiled);

        /// <summary>French month names, folded (no accents), in calendar order.</summary>
        private static readonly string[] Months =
        {
            "janvier", "fevrier", "mars", "avril", "mai", "juin", "juillet", "aout", "septembre", "octobre", "novembre", "decembre"
        };

        /// <summary>The kinds of section a file can contain.</summary>
        private enum SectionKind
        {
            /// <summary>Dictée words.</summary>
            Words,

            /// <summary>Verbs to conjugate.</summary>
            Verbs,

            /// <summary>Homophone sets.</summary>
            Homophones,

            /// <summary>The date of the dictée.</summary>
            DicteeDate,

            /// <summary>A header we do not recognise; its lines are skipped with warnings.</summary>
            Unknown
        }

        /// <summary>The section currently being read.</summary>
        private sealed class Section
        {
            /// <summary>The kind of content.</summary>
            public SectionKind Kind = SectionKind.Words;

            /// <summary>The tier for words in this section.</summary>
            public int Tier = 2;

            /// <summary>The canonical tense for verbs in this section.</summary>
            public string Tense = "";
        }

        /// <summary>Parse the text of a weekly word file.</summary>
        /// <param name="text">The file content (already decoded). Null or empty gives an empty list.</param>
        /// <param name="options">Parsing options, or null for the defaults.</param>
        /// <returns>The parsed list. Problems are reported in <see cref="WeekList.Warnings"/>, never thrown.</returns>
        public static WeekList Parse(string? text, ParseOptions? options = null)
        {
            options ??= new ParseOptions();
            var list = new WeekList();
            string normalized = FrenchText.NormalizeDocument(text);
            string[] lines = normalized.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            // With no header at all, the whole file is one "mots" list, so that is the starting section.
            var section = new Section();

            for (int i = 0; i < lines.Length; i++)
            {
                int lineNo = i + 1;
                string line = lines[i].Trim();
                try
                {
                    if (line.Length == 0 || line[0] == '#')
                        continue;

                    int colon = line.IndexOf(':');
                    if (colon >= 0)
                    {
                        // Everything before the first colon is a section header; content may follow on the same line.
                        string header = line.Substring(0, colon);
                        string rest = line.Substring(colon + 1).Trim();
                        section = ReadHeader(header, options, list, lineNo);
                        if (section.Kind == SectionKind.Unknown)
                        {
                            list.Warnings.Add(new ParseWarning(lineNo, line, "unknown section header; this line and the lines under it are skipped"));
                            continue;
                        }
                        if (rest.Length > 0)
                            ReadContent(section, rest, lineNo, list, options);
                        continue;
                    }

                    ReadContent(section, line, lineNo, list, options);
                }
                catch (Exception ex)
                {
                    // Defensive: a parser bug on one line must not lose the rest of the file.
                    list.Warnings.Add(new ParseWarning(lineNo, line, "unexpected error while reading this line: " + ex.Message));
                }
            }

            return list;
        }

        /// <summary>Work out which section a header starts.</summary>
        /// <param name="header">The text before the colon.</param>
        /// <param name="options">The parsing options (for the default tense).</param>
        /// <param name="list">The list being built (receives warnings).</param>
        /// <param name="lineNo">The 1-based line number.</param>
        /// <returns>The new current section.</returns>
        private static Section ReadHeader(string header, ParseOptions options, WeekList list, int lineNo)
        {
            string key = FrenchText.Fold(header);

            if (key.StartsWith("palier", StringComparison.Ordinal))
            {
                // "palier 2 et 3" is for everyone (tier 2); "palier 3" is for palier 3 only.
                int[] digits = key.Where(char.IsDigit).Select(c => c - '0').ToArray();
                if (digits.Length == 0)
                {
                    list.Warnings.Add(new ParseWarning(lineNo, header, "palier header without a number; treated as palier 2"));
                    return new Section { Kind = SectionKind.Words, Tier = 2 };
                }
                return new Section { Kind = SectionKind.Words, Tier = digits.Min() };
            }

            if (key.StartsWith("verbe", StringComparison.Ordinal))
            {
                // "verbes imparfait", "verbes à l'imparfait", or just "verbes" (config default tense).
                string tenseText = key.StartsWith("verbes", StringComparison.Ordinal) ? key.Substring(6) : key.Substring(5);
                string tense = Tenses.Canonical(tenseText);
                if (tense.Length == 0)
                    tense = Tenses.Canonical(options.DefaultTense);
                return new Section { Kind = SectionKind.Verbs, Tense = tense };
            }

            if (key.StartsWith("homophone", StringComparison.Ordinal))
                return new Section { Kind = SectionKind.Homophones };

            // "mots", "mots de dictée", "voici les mots" (the teacher's own wording) all start a word list.
            if (Regex.IsMatch(key, @"\bmots?\b"))
                return new Section { Kind = SectionKind.Words, Tier = 2 };

            if (key.StartsWith("dictee", StringComparison.Ordinal))
                return new Section { Kind = SectionKind.DicteeDate };

            return new Section { Kind = SectionKind.Unknown };
        }

        /// <summary>Read one line of content for the current section.</summary>
        /// <param name="section">The current section.</param>
        /// <param name="content">The text to read (no header).</param>
        /// <param name="lineNo">The 1-based line number.</param>
        /// <param name="list">The list being built.</param>
        /// <param name="options">The parsing options.</param>
        private static void ReadContent(Section section, string content, int lineNo, WeekList list, ParseOptions options)
        {
            switch (section.Kind)
            {
                case SectionKind.Unknown:
                    list.Warnings.Add(new ParseWarning(lineNo, content, "line is under an unknown section header; skipped"));
                    break;

                case SectionKind.DicteeDate:
                    DateOnly? date = ParseDate(content, options.DefaultYear);
                    if (date == null)
                        list.Warnings.Add(new ParseWarning(lineNo, content, "could not read the dictée date (use e.g. 2026-11-27 or \"27 novembre 2026\")"));
                    else
                        list.DicteeDate = date;
                    break;

                case SectionKind.Words:
                    foreach (string item in SplitItems(content, splitOnEt: false))
                        AddWord(item, section.Tier, lineNo, list);
                    break;

                case SectionKind.Verbs:
                    foreach (string item in SplitItems(content, splitOnEt: true))
                        AddVerb(item, section.Tense, lineNo, list);
                    break;

                case SectionKind.Homophones:
                    foreach (string item in SplitItems(content, splitOnEt: false))
                        AddHomophones(item, lineNo, list);
                    break;
            }
        }

        /// <summary>Split a line into items on commas, semicolons and sentence-ending periods.</summary>
        /// <remarks>
        /// An item which starts the line or follows a period has its capital letter lowered ("Des cailloux" → "des
        /// cailloux"), because teachers write the list as sentences. Capitals elsewhere are kept.
        /// </remarks>
        /// <param name="content">The line content.</param>
        /// <param name="splitOnEt">Whether " et " also separates items (verbs section only).</param>
        /// <returns>The cleaned, non-empty items.</returns>
        private static IEnumerable<string> SplitItems(string content, bool splitOnEt)
        {
            var items = new List<string>();
            int start = 0;
            bool sentenceStart = true; // the first item of a line counts as a sentence start

            void Take(int end, bool nextIsSentenceStart)
            {
                string raw = content.Substring(start, end - start);
                string[] parts = splitOnEt ? EtSeparator.Split(raw) : new[] { raw };
                bool first = true;
                foreach (string part in parts)
                {
                    string item = FrenchText.Clean(part).TrimEnd('.').Trim();
                    if (item.Length == 0)
                        continue;
                    if (first && sentenceStart)
                        item = LowerFirstLetter(item);
                    first = false;
                    items.Add(item);
                }
                sentenceStart = nextIsSentenceStart;
            }

            foreach (Match match in Separator.Matches(content))
            {
                Take(match.Index, nextIsSentenceStart: match.Value == ".");
                start = match.Index + match.Length;
            }
            Take(content.Length, nextIsSentenceStart: false);
            return items;
        }

        /// <summary>Lower the first letter of an ordinary capitalised word; leaves "ABC" and "l'Halloween" alone.</summary>
        /// <param name="item">The item text.</param>
        /// <returns>The item with its first letter lowered when appropriate.</returns>
        private static string LowerFirstLetter(string item)
        {
            if (item.Length >= 2 && char.IsUpper(item[0]) && !char.IsUpper(item[1]))
                return char.ToLowerInvariant(item[0]) + item.Substring(1);
            return item;
        }

        /// <summary>Check that a word or phrase looks like something a child could be asked to spell.</summary>
        /// <param name="text">The candidate text.</param>
        /// <param name="problem">Why it was rejected, when the result is false.</param>
        /// <returns>True if the text is acceptable.</returns>
        private static bool LooksLikeWord(string text, out string problem)
        {
            problem = "";
            if (text.Any(c => char.IsControl(c) || c == '\uFFFD'))
                problem = "contains control or undecodable characters (is this really a text file?)";
            else if (!FrenchText.HasLetter(text))
                problem = "no letters found";
            else if (text.Length > MaxItemLength)
                problem = $"longer than {MaxItemLength} characters (looks like a sentence, not a word)";
            else if (text.Any(char.IsDigit))
                problem = "contains digits";
            return problem.Length == 0;
        }

        /// <summary>Add a word (or a singular/plural pair) to the list.</summary>
        /// <param name="item">The item text, e.g. "un genou/des genoux".</param>
        /// <param name="tier">The tier of the current section.</param>
        /// <param name="lineNo">The 1-based line number.</param>
        /// <param name="list">The list being built.</param>
        private static void AddWord(string item, int tier, int lineNo, WeekList list)
        {
            string[] parts = item.Split('/').Select(p => FrenchText.Clean(p)).ToArray();
            if (parts.Length > 2 || parts.Any(p => p.Length == 0))
            {
                list.Warnings.Add(new ParseWarning(lineNo, item, "expected \"singulier/pluriel\" with exactly one slash"));
                return;
            }
            foreach (string part in parts)
            {
                if (!LooksLikeWord(part, out string problem))
                {
                    list.Warnings.Add(new ParseWarning(lineNo, item, "not a word: " + problem));
                    return;
                }
            }

            string key = FrenchText.Key(parts[0]);
            if (list.Words.Any(w => FrenchText.Key(w.Text) == key))
            {
                list.Warnings.Add(new ParseWarning(lineNo, item, "duplicate word ignored"));
                return;
            }

            list.Words.Add(new WordEntry { Text = parts[0], Plural = parts.Length == 2 ? parts[1] : null, Tier = tier, Line = lineNo });
        }

        /// <summary>Add a verb to the set for the given tense.</summary>
        /// <param name="item">The infinitive as written.</param>
        /// <param name="tense">The canonical tense key.</param>
        /// <param name="lineNo">The 1-based line number.</param>
        /// <param name="list">The list being built.</param>
        private static void AddVerb(string item, string tense, int lineNo, WeekList list)
        {
            string verb = FrenchText.Key(item);
            if (!Infinitive.IsMatch(verb))
            {
                list.Warnings.Add(new ParseWarning(lineNo, item, "not a verb infinitive (expected one word ending in -er, -ir or -re)"));
                return;
            }

            VerbSet? set = list.Verbs.FirstOrDefault(v => v.Tense == tense);
            if (set == null)
            {
                set = new VerbSet { Tense = tense };
                list.Verbs.Add(set);
            }
            if (set.Infinitives.Contains(verb))
            {
                list.Warnings.Add(new ParseWarning(lineNo, item, "duplicate verb ignored"));
                return;
            }
            set.Infinitives.Add(verb);
        }

        /// <summary>Add a homophone set such as "on/ont".</summary>
        /// <param name="item">The item text.</param>
        /// <param name="lineNo">The 1-based line number.</param>
        /// <param name="list">The list being built.</param>
        private static void AddHomophones(string item, int lineNo, WeekList list)
        {
            List<string> parts = item.Split('/').Select(p => FrenchText.Key(p)).Where(p => p.Length > 0).ToList();
            if (parts.Count < 2 || parts.Any(p => !FrenchText.HasLetter(p)))
            {
                list.Warnings.Add(new ParseWarning(lineNo, item, "expected a homophone set such as \"on/ont\""));
                return;
            }
            list.Homophones.Add(parts);
        }

        /// <summary>Read a date written as 2026-11-27, 27/11/2026, "27 novembre 2026" or "27 novembre".</summary>
        /// <param name="text">The date text.</param>
        /// <param name="defaultYear">The year to assume when none is written.</param>
        /// <returns>The date, or null if it could not be read.</returns>
        public static DateOnly? ParseDate(string? text, int? defaultYear)
        {
            string cleaned = FrenchText.Fold(text).TrimEnd('.');
            if (cleaned.Length == 0)
                return null;

            string[] formats = { "yyyy-MM-dd", "yyyy/MM/dd", "d/M/yyyy", "dd/MM/yyyy" };
            if (DateOnly.TryParseExact(cleaned, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly exact))
                return exact;

            // "vendredi 27 novembre 2026", "le 27 novembre", "1er décembre"
            Match match = Regex.Match(cleaned, @"(\d{1,2})(?:er)?\s+([a-z]+)(?:\s+(\d{4}))?");
            if (match.Success)
            {
                int month = Array.IndexOf(Months, match.Groups[2].Value) + 1;
                int day = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                int? year = match.Groups[3].Success ? int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) : defaultYear;
                if (month >= 1 && year != null && day >= 1 && day <= DateTime.DaysInMonth(year.Value, month))
                    return new DateOnly(year.Value, month, day);
            }
            return null;
        }
    }
}
