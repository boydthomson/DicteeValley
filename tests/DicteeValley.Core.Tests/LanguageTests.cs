using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DicteeValley.Core.Conjugation;
using DicteeValley.Core.Grading;
using DicteeValley.Core.Language;
using DicteeValley.Core.Model;
using DicteeValley.Core.Parsing;
using DicteeValley.Core.Questions;
using DicteeValley.Core.Sources;
using Xunit;

namespace DicteeValley.Core.Tests
{
    /// <summary>Tests for language packs, using the shipped Spanish files.</summary>
    public class LanguageTests
    {
        /// <summary>Load the shipped Spanish pack.</summary>
        private static LanguagePack Spanish(ListLogger? logger = null) => LanguagePack.Load(Seed.Read(Path.Combine("languages", "es.json")), logger)!;

        /// <summary>Load the shipped Spanish conjugations.</summary>
        private static ConjugationTable SpanishVerbs(ListLogger? logger = null) => ConjugationTable.Parse(Seed.Read("conjugations.es.json"), logger, Spanish());

        /// <summary>The shipped Spanish pack loads completely: nothing missing, nothing falling back to French.</summary>
        [Fact]
        public void SpanishPack_IsComplete()
        {
            var logger = new ListLogger();
            LanguagePack es = Spanish(logger);

            Assert.Equal(0, logger.Count("WARN") + logger.Count("ERROR"));
            Assert.Equal("es", es.Code);
            Assert.Equal(6, es.Persons.Count);
            Assert.Equal(LanguagePack.Default.Strings.Keys.OrderBy(k => k), es.Strings.Keys.OrderBy(k => k));
            Assert.Equal("¡Casi! Revisa las tildes.", es.T("grade.accents"));
            Assert.Equal("Recompensa: 250 monedas de oro.", es.T("sum.reward", 250));
            Assert.Equal(4, es.MissionPitches.Count);
        }

        /// <summary>Every placeholder used by the French text is also present in the Spanish text.</summary>
        [Fact]
        public void SpanishPack_KeepsPlaceholders()
        {
            LanguagePack es = Spanish();
            foreach (var pair in LanguagePack.Default.Strings)
            {
                foreach (string placeholder in new[] { "{0}", "{1}" })
                    Assert.True(pair.Value.Contains(placeholder) == es.Strings[pair.Key].Contains(placeholder), $"{pair.Key}: placeholder {placeholder} differs");
            }
        }

        /// <summary>The French pack still matches the original French behaviour.</summary>
        [Fact]
        public void FrenchPack_TensesAndText()
        {
            LanguagePack fr = LanguagePack.Default;
            Assert.Equal("imparfait", fr.CanonicalTense("à l'Imparfait"));
            Assert.Equal("futur simple", fr.CanonicalTense("futur"));
            Assert.Equal("présent", fr.TenseDisplay("present"));
            Assert.Equal("present", fr.DefaultTenseKey);
            Assert.Equal("Presque ! Vérifie les accents.", fr.T("grade.accents"));
            Assert.Equal("no.such.key", fr.T("no.such.key"));
        }

        /// <summary>Spanish tense names are matched whatever the spelling.</summary>
        [Theory]
        [InlineData("imperfecto", "imperfecto")]
        [InlineData("en Pretérito Imperfecto", "imperfecto")]
        [InlineData("preterito indefinido", "preterito")]
        [InlineData("pasado", "preterito")]
        [InlineData("futuro simple", "futuro")]
        [InlineData("presente", "presente")]
        public void Spanish_Tenses(string raw, string expected)
        {
            Assert.Equal(expected, Spanish().CanonicalTense(raw));
        }

        /// <summary>The shipped Spanish sample week parses with Spanish section names, "y" and a Spanish date.</summary>
        [Fact]
        public void Spanish_SampleWeekParses()
        {
            WeekList week = WordListParser.Parse(Seed.Read(Path.Combine("es", "2026-11-23.txt")), new ParseOptions { Language = Spanish() });

            Assert.Empty(week.Warnings);
            Assert.Equal(new DateOnly(2026, 11, 27), week.DicteeDate);
            Assert.Equal(10, week.Words.Count);
            Assert.Equal(3, week.PairCount);
            Assert.Equal("los lápices", week.Words.Single(w => w.Text == "el lápiz").Plural);
            Assert.Contains(week.Words, w => w.Text == "el pingüino");
            Assert.Contains(week.Words, w => w.Text == "la montaña");
            VerbSet verbs = Assert.Single(week.Verbs);
            Assert.Equal("imperfecto", verbs.Tense);
            Assert.Equal(new[] { "ser", "ir", "tener", "hablar", "comer", "vivir" }, verbs.Infinitives);
        }

        /// <summary>Spanish headers are forgiving, and a verb list without a tense uses the present.</summary>
        [Fact]
        public void Spanish_HeadersAndDefaultTense()
        {
            WeekList week = WordListParser.Parse("Palabras del dictado: el gato\nNivel 3: difícil\nVERBOS:\nhablar e ir\nverbos en pretérito: comer", new ParseOptions { Language = Spanish() });

            Assert.Empty(week.Warnings);
            Assert.Equal(new[] { 2, 3 }, week.Words.Select(w => w.Tier));
            Assert.Equal("presente", week.Verbs[0].Tense);
            Assert.Equal(new[] { "hablar", "ir" }, week.Verbs[0].Infinitives);
            Assert.Equal("preterito", week.Verbs[1].Tense);
        }

        /// <summary>French section names mean nothing in a Spanish file (and are reported), and vice versa.</summary>
        [Fact]
        public void HeadersBelongToTheirLanguage()
        {
            Assert.NotEmpty(WordListParser.Parse("verbes imparfait: aller", new ParseOptions { Language = Spanish() }).Warnings);
            Assert.NotEmpty(WordListParser.Parse("verbos imperfecto: hablar").Warnings);
        }

        /// <summary>The shipped Spanish conjugations: 15 verbs in 4 tenses, with the regular imperfect endings.</summary>
        [Fact]
        public void Spanish_ConjugationData()
        {
            var logger = new ListLogger();
            ConjugationTable table = SpanishVerbs(logger);

            Assert.Equal(60, table.Count);
            Assert.Equal(0, logger.Count("WARN") + logger.Count("ERROR"));
            Assert.True(table.TryGet("hablar", "pretérito imperfecto", out string[] hablar));
            Assert.Equal(new[] { "hablaba", "hablabas", "hablaba", "hablábamos", "hablabais", "hablaban" }, hablar);
            Assert.True(table.TryGet("vivir", "imperfecto", out string[] vivir));
            Assert.Equal(new[] { "vivía", "vivías", "vivía", "vivíamos", "vivíais", "vivían" }, vivir);
            Assert.True(table.TryGet("ser", "futuro", out string[] ser));
            Assert.Equal("seré", ser[0]);
            Assert.True(table.TryGet("hacer", "pasado", out string[] hacer));
            Assert.Equal("hizo", hacer[2]);
        }

        /// <summary>Spanish conjugation questions: Spanish pronouns, no elision, pronoun optional, accents count.</summary>
        [Fact]
        public void Spanish_ConjugationQuestions()
        {
            LanguagePack es = Spanish();
            WeekList week = WordListParser.Parse("verbos imperfecto: hablar", new ParseOptions { Language = es });
            IReadOnlyList<Question> questions = new ConjugationQuestionGenerator(SpanishVerbs(), null, es).Generate(week);
            var grader = new LanguageGrader(null, es);

            Assert.Equal(6, questions.Count);
            Question nosotros = questions[3];
            Assert.Equal("nosotros — hablar — pretérito imperfecto", nosotros.Prompt);
            Assert.Equal("nosotros hablábamos", nosotros.Answer);
            Assert.Equal("Conjuga el verbo.", nosotros.Instruction);
            Assert.Equal(Verdict.Correct, grader.Grade(nosotros, "hablábamos").Verdict);
            Assert.Equal(Verdict.Correct, grader.Grade(nosotros, "Nosotras hablábamos").Verdict);
            GradeResult noAccent = grader.Grade(nosotros, "hablabamos");
            Assert.Equal(Verdict.AccentsOnly, noAccent.Verdict);
            Assert.Equal("¡Casi! Revisa las tildes.", noAccent.Feedback);
            Assert.Equal(Verdict.Wrong, grader.Grade(nosotros, "hablaban").Verdict);

            Assert.Equal("yo hablaba", questions[0].Answer); // no elision in Spanish, even before a vowel sound
            Assert.Empty(questions[0].ElisionTraps);
            Assert.Equal(Verdict.Correct, grader.Grade(questions[2], "usted hablaba").Verdict);
        }

        /// <summary>A person switched off in the language file (e.g. vosotros) is not quizzed.</summary>
        [Fact]
        public void DisabledPerson_IsNotAsked()
        {
            LanguagePack es = Spanish();
            es.Persons[4].Enabled = false;
            WeekList week = WordListParser.Parse("verbos presente: comer", new ParseOptions { Language = es });

            IReadOnlyList<Question> questions = new ConjugationQuestionGenerator(SpanishVerbs(), null, es).Generate(week);

            Assert.Equal(5, questions.Count);
            Assert.DoesNotContain(questions, q => q.Prompt.StartsWith("vosotros"));
        }

        /// <summary>Spanish words: articles are analysed, and ñ, ü and accents all count.</summary>
        [Theory]
        [InlineData("el lápiz", "el lápiz", Verdict.Correct)]
        [InlineData("el lápiz", "el lapiz", Verdict.AccentsOnly)]
        [InlineData("el lápiz", "la lápiz", Verdict.LeadWordWrong)]
        [InlineData("el lápiz", "lápiz", Verdict.LeadWordMissing)]
        [InlineData("el lápiz", "el lápis", Verdict.WordWrong)]
        [InlineData("la montaña", "la montana", Verdict.AccentsOnly)]
        [InlineData("el pingüino", "el pinguino", Verdict.AccentsOnly)]
        [InlineData("también", "tambien", Verdict.AccentsOnly)]
        [InlineData("después", "luego", Verdict.Wrong)]
        public void Spanish_WordGrading(string expected, string given, Verdict verdict)
        {
            var question = new Question { Id = "lcw:" + expected, Answer = expected, AnalyseLeadWord = true };
            Assert.Equal(verdict, new LanguageGrader(null, Spanish()).Grade(question, given).Verdict);
        }

        /// <summary>Spanish plural questions give the plural article in the prompt.</summary>
        [Fact]
        public void Spanish_PluralQuestions()
        {
            LanguagePack es = Spanish();
            WeekList week = WordListParser.Parse("el lápiz/los lápices, fácil/fáciles", new ParseOptions { Language = es });
            IReadOnlyList<Question> questions = new PluralQuestionGenerator(null, es).Generate(week);

            Assert.Equal("el lápiz → los …", questions[0].Prompt);
            Assert.Equal(Verdict.Correct, new LanguageGrader(null, es).Grade(questions[0], "lápices").Verdict);
            Assert.Equal("fácil → en plural: …", questions[1].Prompt);
        }

        /// <summary>A partial or broken language file never throws: missing parts fall back to French, bad JSON gives null.</summary>
        [Fact]
        public void LanguageFile_PartialOrBroken()
        {
            var logger = new ListLogger();
            LanguagePack partial = LanguagePack.Load("{ \"Code\": \"xx\", \"Strings\": { \"grade.correct\": \"OK!\" }, \"InfinitivePattern\": \"([\" }", logger)!;

            Assert.Equal("OK!", partial.T("grade.correct"));
            Assert.Equal("Pas tout à fait.", partial.T("grade.wrong")); // untranslated text shows in French
            Assert.Equal(6, partial.Persons.Count);
            Assert.Equal("conjugations.xx.json", partial.ConjugationsFile);
            Assert.Matches(partial.Infinitive, "palabra"); // invalid pattern → any single word
            Assert.True(logger.Count("WARN") >= 3);

            Assert.Null(LanguagePack.Load("{ not json", logger));
            Assert.Null(LanguagePack.Load("", logger));
            Assert.Null(LanguagePack.Load("null", logger));
        }

        /// <summary>The word source reads a Spanish folder end to end and reports verbs without conjugation data.</summary>
        [Fact]
        public void Spanish_SourceLoadsFolder()
        {
            LanguagePack es = Spanish();
            using var dir = new TempDir();
            dir.Write("2026-11-23.txt", Seed.Read(Path.Combine("es", "2026-11-23.txt")) + "\nverbos futuro: cantar\n");
            var logger = new ListLogger();

            WordListLoadResult result = new TextFileWordListSource(dir.Path, null, SpanishVerbs(), logger, es).Load(new DateOnly(2026, 11, 26));

            Assert.Equal(10, result.Current!.Words.Count);
            Assert.Contains(result.Summary, l => l.Contains("Verbs (pretérito imperfecto): 6"));
            Assert.Contains(result.Summary, l => l.Contains("WITHOUT conjugation data") && l.Contains("cantar (futuro)"));
        }
    }
}
