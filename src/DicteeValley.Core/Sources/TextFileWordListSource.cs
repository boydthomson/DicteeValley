using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DicteeValley.Core.Conjugation;
using DicteeValley.Core.Language;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Model;
using DicteeValley.Core.Parsing;
using DicteeValley.Core.Text;

namespace DicteeValley.Core.Sources
{
    /// <summary>Reads the weekly plain-text files from a folder (one <c>yyyy-MM-dd.txt</c> per week).</summary>
    /// <remarks>The folder is re-read on every <see cref="Load"/>, so a new file is picked up without a restart.</remarks>
    public sealed class TextFileWordListSource : IWordListSource
    {
        /// <summary>The most older weeks kept for review.</summary>
        private const int MaxReviewWeeks = 6;

        /// <summary>The folder containing the weekly files.</summary>
        private readonly string directory;

        /// <summary>Gets the tense for a <c>verbes:</c> section without one (read each load so config changes apply).</summary>
        private readonly Func<string?> defaultTense;

        /// <summary>The language of the word files.</summary>
        private readonly LanguagePack language;

        /// <summary>The conjugation data, used to report verbs which cannot be quizzed; may be null.</summary>
        private readonly ConjugationTable? conjugations;

        /// <summary>Where to log.</summary>
        private readonly IDicteeLogger logger;

        /// <summary>The last list which loaded successfully, reused if every file later becomes unusable.</summary>
        private WeekList? lastGood;

        /// <summary>Construct an instance.</summary>
        /// <param name="directory">The folder containing the weekly files.</param>
        /// <param name="defaultTense">Gets the default tense for verbs.</param>
        /// <param name="conjugations">The conjugation data for validation, or null to skip validation.</param>
        /// <param name="logger">Where to log.</param>
        /// <param name="language">The language of the word files; null for French.</param>
        public TextFileWordListSource(string directory, Func<string?>? defaultTense, ConjugationTable? conjugations, IDicteeLogger? logger, LanguagePack? language = null)
        {
            this.directory = directory;
            this.language = language ?? LanguagePack.Default;
            this.defaultTense = defaultTense ?? (() => null);
            this.conjugations = conjugations;
            this.logger = logger ?? NullDicteeLogger.Instance;
        }

        /// <inheritdoc />
        public WordListLoadResult Load(DateOnly today)
        {
            var result = new WordListLoadResult();
            try
            {
                this.LoadCore(today, result);
            }
            catch (Exception ex)
            {
                // Last line of defence: whatever went wrong, the game must keep running.
                this.logger.Error($"Unexpected error while loading word lists from \"{this.directory}\": {ex}");
                result.Summary.Add("ERROR: unexpected failure while loading word lists: " + ex.Message);
            }

            if (result.Current == null && this.lastGood != null)
            {
                this.logger.Warn($"No usable word file right now; falling back to the last good list ({this.lastGood.SourceName}).");
                result.Current = this.lastGood;
                result.FellBack = true;
                result.Summary.Add($"FALLBACK: using the last good list, {this.lastGood.SourceName}.");
            }
            else if (result.Current != null)
            {
                this.lastGood = result.Current;
            }

            if (result.Current == null)
                result.Summary.Add("No usable word list: there is nothing to practise.");

            foreach (string line in result.Summary)
                this.logger.Info("[words] " + line);
            return result;
        }

        /// <summary>The body of <see cref="Load"/>, without the catch-all.</summary>
        /// <param name="today">Today's local date.</param>
        /// <param name="result">The result to fill in.</param>
        private void LoadCore(DateOnly today, WordListLoadResult result)
        {
            result.Summary.Add($"Folder: {this.directory}");
            if (!Directory.Exists(this.directory))
            {
                this.logger.Error($"Words folder not found: \"{this.directory}\".");
                result.Summary.Add("ERROR: the words folder does not exist.");
                return;
            }

            var files = new List<WeekFileInfo>();
            foreach (string path in Directory.GetFiles(this.directory, "*.txt"))
            {
                try
                {
                    files.Add(new WeekFileInfo(Path.GetFileName(path), File.GetLastWriteTime(path)));
                }
                catch (Exception ex)
                {
                    this.logger.Warn($"Could not read the details of \"{path}\": {ex.Message}");
                }
            }

            WeekFileSelection selection = WeekFileSelector.Select(files, today);
            this.logger.Debug($"Found {files.Count} .txt file(s): {selection.Usable.Count} usable, {selection.Future.Count} dated in the future.");
            foreach (WeekFileCandidate future in selection.Future)
                result.Summary.Add($"Ignored (dated in the future, {future.WeekOf:yyyy-MM-dd}): {future.Name}");
            if (selection.Usable.Count == 0)
            {
                this.logger.Error($"No word file dated {today:yyyy-MM-dd} or earlier in \"{this.directory}\".");
                result.Summary.Add("ERROR: no word file dated today or earlier.");
                return;
            }

            bool newestFailed = false;
            foreach (WeekFileCandidate candidate in selection.Usable)
            {
                if (result.Current != null && result.Review.Count >= MaxReviewWeeks)
                    break;

                WeekList? week = this.ReadFile(candidate);
                if (week == null || week.IsEmpty)
                {
                    if (result.Current == null)
                    {
                        // The file which should be "this week" is unusable: say so loudly and try the previous one.
                        newestFailed = true;
                        this.logger.Error($"Word file \"{candidate.Name}\" is empty or unreadable; falling back to the previous week's list.");
                        result.Summary.Add($"ERROR: {candidate.Name} is empty or unreadable — falling back to the previous week.");
                    }
                    else
                    {
                        this.logger.Warn($"Review file \"{candidate.Name}\" is empty or unreadable; skipped.");
                    }
                    continue;
                }

                if (result.Current == null)
                {
                    result.Current = week;
                    result.FellBack = newestFailed;
                    this.Summarize(week, candidate, result);
                }
                else
                {
                    result.Review.Add(week);
                }
            }

            if (result.Review.Count > 0)
                result.Summary.Add("Review weeks: " + string.Join(", ", result.Review.Select(w => w.SourceName)));
        }

        /// <summary>Read and parse one file. Never throws.</summary>
        /// <param name="candidate">The file to read.</param>
        /// <returns>The parsed list, or null if the file could not be read.</returns>
        private WeekList? ReadFile(WeekFileCandidate candidate)
        {
            string path = Path.Combine(this.directory, candidate.Name);
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                string text = TextDecoder.Decode(bytes, out string encoding);
                this.logger.Trace($"Read \"{candidate.Name}\": {bytes.Length} bytes, decoded as {encoding}.");

                var options = new ParseOptions { DefaultTense = this.defaultTense(), DefaultYear = candidate.WeekOf.Year, Language = this.language };
                WeekList week = WordListParser.Parse(text, options);
                week.WeekOf = candidate.WeekOf;
                week.SourceName = candidate.Name;

                foreach (ParseWarning warning in week.Warnings)
                    this.logger.Warn($"{candidate.Name}, line {warning.Line}: {warning.Message} — \"{warning.Text}\"");
                if (this.conjugations != null)
                {
                    foreach (string missing in this.conjugations.FindMissing(week))
                        this.logger.Warn($"{candidate.Name}: no conjugation data for {missing}; those questions are skipped. Add it to conjugations.json.");
                }
                return week;
            }
            catch (Exception ex)
            {
                this.logger.Error($"Could not read word file \"{path}\": {ex.Message}");
                return null;
            }
        }

        /// <summary>Add the summary lines for the list chosen as "this week".</summary>
        /// <param name="week">The chosen list.</param>
        /// <param name="candidate">The file it came from.</param>
        /// <param name="result">The result to add to.</param>
        private void Summarize(WeekList week, WeekFileCandidate candidate, WordListLoadResult result)
        {
            string weekSource = candidate.DateFromName ? "from the file name" : "from the file's modified time (name is not a date)";
            result.Summary.Add($"File used: {week.SourceName} (week of {week.WeekOf:yyyy-MM-dd}, {weekSource})");
            result.Summary.Add($"Dictée date: {(week.DicteeDate == null ? "not given" : week.DicteeDate.Value.ToString("yyyy-MM-dd"))}");
            result.Summary.Add($"Words: {week.Words.Count} ({week.PairCount} singular/plural pair(s); palier 3 only: {week.Words.Count(w => w.Tier >= 3)})");
            if (week.Verbs.Count == 0)
                result.Summary.Add("Verbs: none");
            foreach (VerbSet set in week.Verbs)
                result.Summary.Add($"Verbs ({this.language.TenseDisplay(set.Tense)}): {set.Infinitives.Count} — {string.Join(", ", set.Infinitives)}");
            if (this.conjugations != null)
            {
                List<string> missing = this.conjugations.FindMissing(week);
                if (missing.Count > 0)
                    result.Summary.Add("Verbs WITHOUT conjugation data (skipped): " + string.Join(", ", missing));
            }
            result.Summary.Add(week.Homophones.Count == 0
                ? "Homophones: none"
                : $"Homophones: {week.Homophones.Count} — {string.Join(", ", week.Homophones.Select(set => string.Join("/", set)))}");
            result.Summary.Add($"Skipped lines/items: {week.Warnings.Count}");
            foreach (ParseWarning warning in week.Warnings)
                result.Summary.Add("  " + warning);
        }
    }
}
