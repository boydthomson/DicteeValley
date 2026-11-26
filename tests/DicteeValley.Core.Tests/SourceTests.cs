using System;
using System.IO;
using System.Linq;
using DicteeValley.Core.Sources;
using Xunit;

namespace DicteeValley.Core.Tests
{
    /// <summary>Tests for file selection and <see cref="TextFileWordListSource"/> robustness.</summary>
    public class SourceTests
    {
        private static readonly DateOnly Today = new DateOnly(2026, 11, 26);

        /// <summary>The newest file not dated in the future is "this week"; older ones are review; future ones are ignored.</summary>
        [Fact]
        public void Selector_PicksNewestNotInFuture()
        {
            var files = new[]
            {
                new WeekFileInfo("2026-11-09.txt", DateTime.Now),
                new WeekFileInfo("2026-11-30.txt", DateTime.Now),
                new WeekFileInfo("2026-11-23.txt", DateTime.Now),
                new WeekFileInfo("2026-11-16.TXT", DateTime.Now),
                new WeekFileInfo("notes.md", DateTime.Now),
                new WeekFileInfo("progress.json", DateTime.Now)
            };

            WeekFileSelection selection = WeekFileSelector.Select(files, Today);

            Assert.Equal(new[] { "2026-11-23.txt", "2026-11-16.TXT", "2026-11-09.txt" }, selection.Usable.Select(c => c.Name));
            Assert.Equal("2026-11-30.txt", Assert.Single(selection.Future).Name);
        }

        /// <summary>A file dated today is usable; the day before its date it is not.</summary>
        [Fact]
        public void Selector_DateBoundary()
        {
            var files = new[] { new WeekFileInfo("2026-11-23.txt", DateTime.Now) };
            Assert.Single(WeekFileSelector.Select(files, new DateOnly(2026, 11, 23)).Usable);
            Assert.Empty(WeekFileSelector.Select(files, new DateOnly(2026, 11, 22)).Usable);
        }

        /// <summary>A file whose name is not a date uses its modified time as the week.</summary>
        [Fact]
        public void Selector_NonDateNameUsesModifiedTime()
        {
            var files = new[]
            {
                new WeekFileInfo("mots de madame.txt", new DateTime(2026, 11, 25, 20, 0, 0)),
                new WeekFileInfo("2026-11-23.txt", new DateTime(2026, 1, 1)),
                new WeekFileInfo("2026-13-45.txt", new DateTime(2026, 11, 1)) // impossible date → modified time
            };

            WeekFileSelection selection = WeekFileSelector.Select(files, Today);

            Assert.Equal("mots de madame.txt", selection.Usable[0].Name);
            Assert.False(selection.Usable[0].DateFromName);
            Assert.Equal(new DateOnly(2026, 11, 25), selection.Usable[0].WeekOf);
            Assert.Equal(new DateOnly(2026, 11, 1), selection.Usable.Single(c => c.Name == "2026-13-45.txt").WeekOf);
        }

        /// <summary>Null and empty inputs are fine.</summary>
        [Fact]
        public void Selector_EmptyInput()
        {
            Assert.Empty(WeekFileSelector.Select(null, Today).Usable);
            Assert.Empty(WeekFileSelector.Select(Array.Empty<WeekFileInfo>(), Today).Usable);
        }

        /// <summary>The seed folder loads: Nov 23 is current, Nov 9 is review, and nothing is logged as a problem.</summary>
        [Fact]
        public void Source_LoadsSeedFolder()
        {
            var logger = new ListLogger();
            var source = new TextFileWordListSource(Seed.Dir, null, Seed.Conjugations(), logger);

            WordListLoadResult result = source.Load(Today);

            Assert.Equal("2026-11-23.txt", result.Current!.SourceName);
            Assert.Equal(new DateOnly(2026, 11, 23), result.Current.WeekOf);
            Assert.Equal("2026-11-09.txt", Assert.Single(result.Review).SourceName);
            Assert.False(result.FellBack);
            Assert.Equal(0, logger.Count("WARN"));
            Assert.Equal(0, logger.Count("ERROR"));
            Assert.Contains(result.Summary, l => l.Contains("Words: 15 (3 singular/plural pair(s)"));
            Assert.Contains(result.Summary, l => l.Contains("Verbs (imparfait): 10"));
        }

        /// <summary>Before Nov 23, the Nov 9 file is "this week".</summary>
        [Fact]
        public void Source_IgnoresFutureFile()
        {
            var source = new TextFileWordListSource(Seed.Dir, null, null, null);
            WordListLoadResult result = source.Load(new DateOnly(2026, 11, 20));
            Assert.Equal("2026-11-09.txt", result.Current!.SourceName);
            Assert.Empty(result.Review);
            Assert.Contains(result.Summary, l => l.Contains("dated in the future") && l.Contains("2026-11-23.txt"));
        }

        /// <summary>An empty newest file logs an error and falls back to the previous week.</summary>
        [Fact]
        public void Source_EmptyNewestFile_FallsBackToPreviousWeek()
        {
            using var dir = new TempDir();
            dir.Write("2026-11-09.txt", "un chat, un chien");
            dir.Write("2026-11-23.txt", "# rien cette semaine\n\n");
            var logger = new ListLogger();

            WordListLoadResult result = new TextFileWordListSource(dir.Path, null, null, logger).Load(Today);

            Assert.Equal("2026-11-09.txt", result.Current!.SourceName);
            Assert.True(result.FellBack);
            Assert.Contains(logger.Lines, l => l.StartsWith("ERROR") && l.Contains("2026-11-23.txt"));
        }

        /// <summary>Binary garbage in the newest file does not throw; the previous week is used.</summary>
        [Fact]
        public void Source_GarbageFile_FallsBack()
        {
            using var dir = new TempDir();
            dir.Write("2026-11-09.txt", "un chat");
            dir.Write("2026-11-23.txt", new byte[] { 0, 1, 2, 0xFF, 0xFE, 0x00, 0xD8, 0x00 });

            WordListLoadResult result = new TextFileWordListSource(dir.Path, null, null, null).Load(Today);

            Assert.Equal("2026-11-09.txt", result.Current!.SourceName);
        }

        /// <summary>If every file later becomes unusable, the last good list is reused.</summary>
        [Fact]
        public void Source_ReusesLastGoodList()
        {
            using var dir = new TempDir();
            dir.Write("2026-11-23.txt", "un chat");
            var logger = new ListLogger();
            var source = new TextFileWordListSource(dir.Path, null, null, logger);
            Assert.Equal("un chat", source.Load(Today).Current!.Words[0].Text);

            dir.Write("2026-11-23.txt", "");
            WordListLoadResult second = source.Load(Today);

            Assert.True(second.FellBack);
            Assert.Equal("un chat", second.Current!.Words[0].Text);
            Assert.True(logger.Count("ERROR") >= 1);
        }

        /// <summary>A missing folder or an empty folder gives no list, an error, and no exception.</summary>
        [Fact]
        public void Source_MissingOrEmptyFolder()
        {
            var logger = new ListLogger();
            Assert.Null(new TextFileWordListSource(Path.Combine(Path.GetTempPath(), "dictee-nope-" + Guid.NewGuid()), null, null, logger).Load(Today).Current);
            using var dir = new TempDir();
            Assert.Null(new TextFileWordListSource(dir.Path, null, null, logger).Load(Today).Current);
            Assert.Equal(2, logger.Count("ERROR"));
        }

        /// <summary>The folder is re-read on every load, so a new file takes effect without a restart.</summary>
        [Fact]
        public void Source_PicksUpNewFileOnNextLoad()
        {
            using var dir = new TempDir();
            dir.Write("2026-11-09.txt", "un chat");
            var source = new TextFileWordListSource(dir.Path, null, null, null);
            Assert.Equal("2026-11-09.txt", source.Load(Today).Current!.SourceName);

            dir.Write("2026-11-23.txt", "un chien");
            WordListLoadResult result = source.Load(Today);

            Assert.Equal("2026-11-23.txt", result.Current!.SourceName);
            Assert.Single(result.Review);
        }

        /// <summary>Verbs or tenses missing from conjugations.json are warned about and listed in the summary.</summary>
        [Fact]
        public void Source_WarnsAboutMissingConjugations()
        {
            using var dir = new TempDir();
            dir.Write("2026-11-23.txt", "verbes imparfait: aller, chanter\nverbes passé simple: aller");
            var logger = new ListLogger();

            WordListLoadResult result = new TextFileWordListSource(dir.Path, null, Seed.Conjugations(), logger).Load(Today);

            Assert.Equal(2, logger.Count("WARN"));
            Assert.Contains(result.Summary, l => l.Contains("WITHOUT conjugation data") && l.Contains("chanter (imparfait)") && l.Contains("aller (passe simple)"));
        }

        /// <summary>Skipped lines are reported with file, line number and text.</summary>
        [Fact]
        public void Source_ReportsSkippedLines()
        {
            using var dir = new TempDir();
            dir.Write("2026-11-23.txt", "un chat\ndevoirs: page 3\n");
            var logger = new ListLogger();

            WordListLoadResult result = new TextFileWordListSource(dir.Path, null, null, logger).Load(Today);

            Assert.Contains(logger.Lines, l => l.StartsWith("WARN") && l.Contains("2026-11-23.txt, line 2") && l.Contains("devoirs: page 3"));
            Assert.Contains(result.Summary, l => l.Contains("Skipped lines/items: 1"));
        }
    }
}
