using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DicteeValley.Core.Sources
{
    /// <summary>A file found in the words folder.</summary>
    public sealed class WeekFileInfo
    {
        /// <summary>Construct an instance.</summary>
        /// <param name="name">The file name (with extension, no folder).</param>
        /// <param name="modified">The file's last-modified time (local).</param>
        public WeekFileInfo(string name, DateTime modified)
        {
            this.Name = name;
            this.Modified = modified;
        }

        /// <summary>The file name, e.g. "2026-11-23.txt".</summary>
        public string Name { get; }

        /// <summary>The last-modified time, used as the week when the name is not a date.</summary>
        public DateTime Modified { get; }
    }

    /// <summary>A word file with the week it stands for.</summary>
    public sealed class WeekFileCandidate
    {
        /// <summary>Construct an instance.</summary>
        /// <param name="name">The file name.</param>
        /// <param name="weekOf">The week the file is for.</param>
        /// <param name="dateFromName">Whether the week came from the file name (true) or the modified time (false).</param>
        public WeekFileCandidate(string name, DateOnly weekOf, bool dateFromName)
        {
            this.Name = name;
            this.WeekOf = weekOf;
            this.DateFromName = dateFromName;
        }

        /// <summary>The file name.</summary>
        public string Name { get; }

        /// <summary>The week the file is for.</summary>
        public DateOnly WeekOf { get; }

        /// <summary>Whether the week came from the file name rather than the modified time.</summary>
        public bool DateFromName { get; }
    }

    /// <summary>The outcome of <see cref="WeekFileSelector.Select"/>.</summary>
    public sealed class WeekFileSelection
    {
        /// <summary>Files dated today or earlier, newest first. The first is "this week"; the rest feed review.</summary>
        public List<WeekFileCandidate> Usable { get; } = new List<WeekFileCandidate>();

        /// <summary>Files dated in the future (ignored until their date arrives).</summary>
        public List<WeekFileCandidate> Future { get; } = new List<WeekFileCandidate>();
    }

    /// <summary>Decides which word file is "this week" and which are review. Pure: works on names and dates only.</summary>
    public static class WeekFileSelector
    {
        /// <summary>A file name which starts with an ISO date, e.g. "2026-11-23.txt" or "2026-11-23 semaine 12.txt".</summary>
        private static readonly Regex LeadingDate = new Regex(@"^(\d{4}-\d{2}-\d{2})", RegexOptions.Compiled);

        /// <summary>Order the .txt files by week and split them into usable and future ones.</summary>
        /// <param name="files">The files in the words folder.</param>
        /// <param name="today">Today's local date.</param>
        /// <returns>The selection.</returns>
        public static WeekFileSelection Select(IEnumerable<WeekFileInfo>? files, DateOnly today)
        {
            var selection = new WeekFileSelection();
            if (files == null)
                return selection;

            var candidates = new List<WeekFileCandidate>();
            foreach (WeekFileInfo file in files)
            {
                if (file == null || !string.Equals(Path.GetExtension(file.Name), ".txt", StringComparison.OrdinalIgnoreCase))
                    continue;

                Match match = LeadingDate.Match(Path.GetFileNameWithoutExtension(file.Name));
                if (match.Success && DateOnly.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly fromName))
                    candidates.Add(new WeekFileCandidate(file.Name, fromName, dateFromName: true));
                else
                    candidates.Add(new WeekFileCandidate(file.Name, DateOnly.FromDateTime(file.Modified), dateFromName: false)); // not a date: use the modified time
            }

            // Newest first; the name breaks ties so the order is stable between runs.
            foreach (WeekFileCandidate candidate in candidates.OrderByDescending(c => c.WeekOf).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (candidate.WeekOf > today)
                    selection.Future.Add(candidate);
                else
                    selection.Usable.Add(candidate);
            }
            return selection;
        }
    }
}
