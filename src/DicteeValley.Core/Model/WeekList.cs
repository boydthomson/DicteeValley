using System;
using System.Collections.Generic;
using System.Linq;

namespace DicteeValley.Core.Model
{
    /// <summary>One dictée word, optionally with its plural form.</summary>
    public sealed class WordEntry
    {
        /// <summary>The word as the child must spell it, article included (e.g. "un genou").</summary>
        public string Text { get; set; } = "";

        /// <summary>The plural form when the teacher gave a singular/plural pair (e.g. "des genoux"), else null.</summary>
        public string? Plural { get; set; }

        /// <summary>The lowest "palier" which must learn this word (2 = everyone, 3 = palier 3 only).</summary>
        public int Tier { get; set; } = 2;

        /// <summary>The 1-based line of the source file the word came from (0 if unknown).</summary>
        public int Line { get; set; }
    }

    /// <summary>A list of verbs to conjugate in one tense.</summary>
    public sealed class VerbSet
    {
        /// <summary>The canonical tense key (see <see cref="Text.Tenses"/>).</summary>
        public string Tense { get; set; } = "";

        /// <summary>The infinitives, lower-case.</summary>
        public List<string> Infinitives { get; set; } = new List<string>();
    }

    /// <summary>A line (or item) of a word file which could not be understood and was skipped.</summary>
    public sealed class ParseWarning
    {
        /// <summary>Construct an instance.</summary>
        /// <param name="line">The 1-based line number.</param>
        /// <param name="text">The offending text.</param>
        /// <param name="message">Why it was skipped.</param>
        public ParseWarning(int line, string text, string message)
        {
            this.Line = line;
            this.Text = text;
            this.Message = message;
        }

        /// <summary>The 1-based line number in the file.</summary>
        public int Line { get; }

        /// <summary>The text which was skipped.</summary>
        public string Text { get; }

        /// <summary>Why it was skipped.</summary>
        public string Message { get; }

        /// <inheritdoc />
        public override string ToString()
        {
            return $"line {this.Line}: {this.Message} — \"{this.Text}\"";
        }
    }

    /// <summary>Everything the teacher assigned for one week.</summary>
    public sealed class WeekList
    {
        /// <summary>The Monday (or other date) identifying the week; set by the word list source.</summary>
        public DateOnly WeekOf { get; set; }

        /// <summary>The date of the real dictée, if the file gives one.</summary>
        public DateOnly? DicteeDate { get; set; }

        /// <summary>Where the list came from (file name), for logs.</summary>
        public string SourceName { get; set; } = "";

        /// <summary>The dictée words.</summary>
        public List<WordEntry> Words { get; } = new List<WordEntry>();

        /// <summary>The verbs to conjugate, grouped by tense.</summary>
        public List<VerbSet> Verbs { get; } = new List<VerbSet>();

        /// <summary>The homophone sets (e.g. on/ont).</summary>
        public List<List<string>> Homophones { get; } = new List<List<string>>();

        /// <summary>Lines and items which were skipped while parsing.</summary>
        public List<ParseWarning> Warnings { get; } = new List<ParseWarning>();

        /// <summary>The number of singular/plural pairs.</summary>
        public int PairCount => this.Words.Count(w => w.Plural != null);

        /// <summary>The total number of verbs across all tenses.</summary>
        public int VerbCount => this.Verbs.Sum(v => v.Infinitives.Count);

        /// <summary>Whether the list contains nothing that could be quizzed.</summary>
        public bool IsEmpty => this.Words.Count == 0 && this.VerbCount == 0 && this.Homophones.Count == 0;

        /// <summary>Create a copy which only keeps the words for the given tiers. Verbs and homophones are kept as-is.</summary>
        /// <param name="tiers">The tiers to keep; null or empty keeps everything.</param>
        /// <returns>A new list; this instance is not modified.</returns>
        public WeekList FilterTiers(ICollection<int>? tiers)
        {
            var copy = new WeekList { WeekOf = this.WeekOf, DicteeDate = this.DicteeDate, SourceName = this.SourceName };
            bool keepAll = tiers == null || tiers.Count == 0;
            copy.Words.AddRange(this.Words.Where(w => keepAll || tiers!.Contains(w.Tier)));
            copy.Verbs.AddRange(this.Verbs);
            copy.Homophones.AddRange(this.Homophones);
            copy.Warnings.AddRange(this.Warnings);
            return copy;
        }
    }
}
