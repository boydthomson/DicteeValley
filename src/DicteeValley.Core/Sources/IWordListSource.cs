using System;
using System.Collections.Generic;
using DicteeValley.Core.Model;

namespace DicteeValley.Core.Sources
{
    /// <summary>The result of loading the word lists.</summary>
    public sealed class WordListLoadResult
    {
        /// <summary>This week's list, or null if nothing usable exists.</summary>
        public WeekList? Current { get; set; }

        /// <summary>Older weeks, newest first, used for review questions.</summary>
        public List<WeekList> Review { get; } = new List<WeekList>();

        /// <summary>Whether <see cref="Current"/> is a fallback (the newest file was empty/unreadable, or the last good list was reused).</summary>
        public bool FellBack { get; set; }

        /// <summary>A human-readable summary (file used, counts, skipped lines), one entry per line.</summary>
        public List<string> Summary { get; } = new List<string>();
    }

    /// <summary>Provides the weekly word lists. Implementations must never throw.</summary>
    public interface IWordListSource
    {
        /// <summary>Load (or reload) the word lists.</summary>
        /// <param name="today">Today's local date: lists dated in the future are ignored.</param>
        /// <returns>The lists and a summary; <see cref="WordListLoadResult.Current"/> is null if nothing is available.</returns>
        WordListLoadResult Load(DateOnly today);
    }
}
