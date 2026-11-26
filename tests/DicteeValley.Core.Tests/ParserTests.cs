using System;
using System.Linq;
using System.Text;
using DicteeValley.Core.Model;
using DicteeValley.Core.Parsing;
using DicteeValley.Core.Text;
using Xunit;

namespace DicteeValley.Core.Tests
{
    /// <summary>Tests for <see cref="WordListParser"/> using the two seed weeks plus malformed input.</summary>
    public class ParserTests
    {
        /// <summary>The Nov 23 seed file parses to exactly the teacher's list.</summary>
        [Fact]
        public void SeedWeekNov23_ParsesCompletely()
        {
            WeekList week = WordListParser.Parse(Seed.Read("2026-11-23.txt"));

            Assert.Empty(week.Warnings);
            Assert.Equal(new DateOnly(2026, 11, 27), week.DicteeDate);
            Assert.Equal(15, week.Words.Count);
            Assert.Equal(3, week.PairCount);
            Assert.Equal("locaux", week.Words.Single(w => w.Text == "local").Plural);
            Assert.Equal("des genoux", week.Words.Single(w => w.Text == "un genou").Plural);
            Assert.Equal("des milieux", week.Words.Single(w => w.Text == "un milieu").Plural);
            Assert.Contains(week.Words, w => w.Text == "dangereuse"); // trailing period stripped
            Assert.Contains(week.Words, w => w.Text == "des cailloux"); // sentence capital lowered
            Assert.Contains(week.Words, w => w.Text == "se succéder");
            Assert.All(week.Words, w => Assert.Equal(2, w.Tier));

            VerbSet verbs = Assert.Single(week.Verbs);
            Assert.Equal(Tenses.Imparfait, verbs.Tense);
            Assert.Equal(new[] { "aller", "avoir", "devoir", "être", "faire", "finir", "mettre", "pouvoir", "prendre", "venir" }, verbs.Infinitives);
            Assert.Empty(week.Homophones);
        }

        /// <summary>The Nov 9 seed file: tiers, curly apostrophes, "et" before the last verb, homophones.</summary>
        [Fact]
        public void SeedWeekNov9_ParsesTiersVerbsAndHomophones()
        {
            WeekList week = WordListParser.Parse(Seed.Read("2026-11-09.txt"));

            Assert.Empty(week.Warnings);
            Assert.Equal(18, week.Words.Count);
            Assert.Equal(14, week.Words.Count(w => w.Tier == 2));
            Assert.Equal(new[] { "un spectateur", "une inscription", "collectif", "partout" }, week.Words.Where(w => w.Tier == 3).Select(w => w.Text));
            Assert.Contains(week.Words, w => w.Text == "aujourd'hui"); // ’ converted to ' and capital lowered
            Assert.Contains(week.Words, w => w.Text == "s'affronter");
            Assert.Equal(11, Assert.Single(week.Verbs).Infinitives.Count);
            Assert.Equal("acheter", week.Verbs[0].Infinitives.Last());
            Assert.Equal(3, week.Homophones.Count);
            Assert.Equal(new[] { "a", "à" }, week.Homophones[1]);
            Assert.Null(week.DicteeDate);
        }

        /// <summary>A file with no headers at all is one list of words.</summary>
        [Fact]
        public void NoHeaders_IsOneWordList()
        {
            WeekList week = WordListParser.Parse("un chat, un chien\nune souris.");
            Assert.Equal(new[] { "un chat", "un chien", "une souris" }, week.Words.Select(w => w.Text));
            Assert.Empty(week.Warnings);
        }

        /// <summary>Headers are case- and accent-insensitive, and content may follow the colon.</summary>
        [Fact]
        public void Headers_AreForgiving()
        {
            WeekList week = WordListParser.Parse("MOTS DE DICTÉE : un chat\nVerbes à l'Imparfait: aller\nDICTEE: 27 novembre 2026\nHomophones : on / ont");
            Assert.Equal("un chat", Assert.Single(week.Words).Text);
            Assert.Equal(Tenses.Imparfait, Assert.Single(week.Verbs).Tense);
            Assert.Equal(new DateOnly(2026, 11, 27), week.DicteeDate);
            Assert.Equal(new[] { "on", "ont" }, Assert.Single(week.Homophones));
            Assert.Empty(week.Warnings);
        }

        /// <summary>The teacher's own wording ("Voici les mots") works as a header.</summary>
        [Fact]
        public void TeacherWording_IsAWordHeader()
        {
            WeekList week = WordListParser.Parse("Voici les mots: un détail, des choix.");
            Assert.Equal(2, week.Words.Count);
        }

        /// <summary>"verbes" without a tense uses the configured default.</summary>
        [Fact]
        public void VerbsWithoutTense_UseDefault()
        {
            WeekList week = WordListParser.Parse("verbes:\nfinir et venir", new ParseOptions { DefaultTense = "futur simple" });
            Assert.Equal(Tenses.FuturSimple, Assert.Single(week.Verbs).Tense);
            Assert.Equal(new[] { "finir", "venir" }, week.Verbs[0].Infinitives);
        }

        /// <summary>"et" only separates items in the verbs section, never in words.</summary>
        [Fact]
        public void Et_IsOnlyASeparatorForVerbs()
        {
            WeekList week = WordListParser.Parse("mots:\nun pain et beurre");
            Assert.Equal("un pain et beurre", Assert.Single(week.Words).Text);
        }

        /// <summary>Lines which cannot be understood are skipped with a warning naming the line and text.</summary>
        [Fact]
        public void MalformedLines_AreSkippedWithWarnings()
        {
            string text = "mots:\nun chat, 12345, a/b/c, /seul\ndevoirs: lire le chapitre 3\npage 12\nverbes imparfait:\naller, bonjour le monde, chanter\ndictée: bientôt\nhomophones:\nsolo";
            WeekList week = WordListParser.Parse(text);

            Assert.Equal("un chat", Assert.Single(week.Words).Text);
            Assert.Equal(new[] { "aller", "chanter" }, Assert.Single(week.Verbs).Infinitives);
            Assert.Null(week.DicteeDate);
            Assert.Empty(week.Homophones);
            Assert.Equal(new[] { 2, 2, 2, 3, 4, 6, 7, 9 }, week.Warnings.Select(w => w.Line));
            Assert.Contains(week.Warnings, w => w.Line == 3 && w.Message.Contains("unknown section"));
            Assert.Contains(week.Warnings, w => w.Line == 4 && w.Text == "page 12");
            Assert.Contains(week.Warnings, w => w.Text == "bonjour le monde");
        }

        /// <summary>Empty, null, comment-only and garbage input never throw.</summary>
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   \n\n  ")]
        [InlineData("# rien\n# du tout")]
        [InlineData(":::\n///\n,,,;;;...")]
        [InlineData("\0\0\u0001��")]
        public void EmptyOrGarbage_GivesEmptyList(string? text)
        {
            WeekList week = WordListParser.Parse(text);
            Assert.True(week.IsEmpty);
        }

        /// <summary>Duplicates are dropped with a warning.</summary>
        [Fact]
        public void Duplicates_AreIgnored()
        {
            WeekList week = WordListParser.Parse("un chat, Un Chat, un chien\nverbes: aller, aller");
            Assert.Equal(2, week.Words.Count);
            Assert.Single(week.Verbs[0].Infinitives);
            Assert.Equal(2, week.Warnings.Count);
        }

        /// <summary>Tier filtering keeps verbs and drops words of other tiers.</summary>
        [Fact]
        public void FilterTiers_KeepsOnlyRequestedWords()
        {
            WeekList week = WordListParser.Parse(Seed.Read("2026-11-09.txt"));
            Assert.Equal(14, week.FilterTiers(new[] { 2 }).Words.Count);
            Assert.Equal(4, week.FilterTiers(new[] { 3 }).Words.Count);
            Assert.Equal(18, week.FilterTiers(Array.Empty<int>()).Words.Count);
            Assert.Single(week.FilterTiers(new[] { 3 }).Verbs);
        }

        /// <summary>UTF-8 with BOM, plain UTF-8, Windows-1252 and UTF-16 all decode to the same text.</summary>
        [Fact]
        public void Decoder_HandlesBomAndWindows1252()
        {
            const string text = "un détail, se succéder, cœur, aujourd’hui";
            byte[] utf8 = Encoding.UTF8.GetBytes(text);
            byte[] bom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(utf8).ToArray();
            byte[] utf16 = new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes(text)).ToArray();
            // Windows-1252: é=E9, œ=9C, ’=92
            byte[] cp1252 = text.Select(c => c switch { 'é' => (byte)0xE9, 'œ' => (byte)0x9C, '’' => (byte)0x92, _ => (byte)c }).ToArray();

            Assert.Equal(text, TextDecoder.Decode(utf8, out string e1));
            Assert.Equal("UTF-8", e1);
            Assert.Equal(text, TextDecoder.Decode(bom, out _));
            Assert.Equal(text, TextDecoder.Decode(utf16, out _));
            Assert.Equal(text, TextDecoder.Decode(cp1252, out string e4));
            Assert.Contains("1252", e4);
            Assert.Equal("", TextDecoder.Decode(null, out _));

            WeekList week = WordListParser.Parse(TextDecoder.Decode(cp1252, out _));
            Assert.Equal(new[] { "un détail", "se succéder", "cœur", "aujourd'hui" }, week.Words.Select(w => w.Text));
        }

        /// <summary>Decomposed accents (NFD, as pasted from macOS) are normalised to NFC.</summary>
        [Fact]
        public void Nfd_IsNormalisedToNfc()
        {
            WeekList week = WordListParser.Parse("un détail");
            Assert.Equal("un détail", Assert.Single(week.Words).Text);
        }

        /// <summary>Dictée dates in several styles.</summary>
        [Theory]
        [InlineData("2026-11-27", 2026, 11, 27)]
        [InlineData("27/11/2026", 2026, 11, 27)]
        [InlineData("vendredi 27 novembre", 2026, 11, 27)]
        [InlineData("le 1er décembre 2027", 2027, 12, 1)]
        public void Dates_AreParsed(string text, int y, int m, int d)
        {
            Assert.Equal(new DateOnly(y, m, d), WordListParser.ParseDate(text, 2026));
        }

        /// <summary>Unreadable dates give null rather than throwing.</summary>
        [Theory]
        [InlineData("bientôt")]
        [InlineData("31 février 2026")]
        [InlineData("")]
        public void BadDates_GiveNull(string text)
        {
            Assert.Null(WordListParser.ParseDate(text, 2026));
        }
    }
}
