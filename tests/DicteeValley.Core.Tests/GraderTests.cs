using System.Collections.Generic;
using System.Linq;
using DicteeValley.Core.Grading;
using DicteeValley.Core.Parsing;
using DicteeValley.Core.Questions;
using Xunit;

namespace DicteeValley.Core.Tests
{
    /// <summary>Tests for <see cref="LanguageGrader"/>: accents, apostrophes, elision, articles.</summary>
    public class GraderTests
    {
        private readonly LanguageGrader grader = new LanguageGrader();

        /// <summary>Build a look-cover-write style question for a word.</summary>
        private static Question Word(string text) => new Question { Id = "lcw:" + text, Answer = text, Prompt = text, AnalyseLeadWord = true };

        /// <summary>Find the conjugation question for a verb/tense/person from the seed data.</summary>
        private static Question Conj(string verb, string tense, int person)
        {
            var generator = new ConjugationQuestionGenerator(Seed.Conjugations());
            IReadOnlyList<Question> all = generator.Generate(WordListParser.Parse($"verbes {tense}: {verb}"));
            return all[person];
        }

        /// <summary>Whitespace, case, NFD and apostrophe style do not matter.</summary>
        [Theory]
        [InlineData("un détail", "un détail")]
        [InlineData("un détail", "  Un   DÉTAIL ")]
        [InlineData("un détail", "un détail")]
        [InlineData("aujourd'hui", "aujourd’hui")]
        [InlineData("aujourd’hui", "aujourd'hui")]
        [InlineData("s'affronter", "s' affronter")]
        public void Normalisation_AcceptsEquivalentSpellings(string expected, string given)
        {
            Assert.Equal(Verdict.Correct, this.grader.Grade(Word(expected), given).Verdict);
        }

        /// <summary>Accents count, and an accent-only miss gets the specific "Presque" feedback.</summary>
        [Theory]
        [InlineData("un détail", "un detail")]
        [InlineData("se succéder", "se succeder")]
        [InlineData("une journée", "une journèe")]
        [InlineData("empêcher", "empecher")]
        [InlineData("un garçon", "un garcon")]
        public void AccentOnlyMiss_SaysSo(string expected, string given)
        {
            GradeResult result = this.grader.Grade(Word(expected), given);
            Assert.Equal(Verdict.AccentsOnly, result.Verdict);
            Assert.Equal("Presque ! Vérifie les accents.", result.Feedback);
            Assert.False(result.IsCorrect);
        }

        /// <summary>Homophone-style accent differences are misses too: "a" is not "à".</summary>
        [Fact]
        public void AccentsCount_EvenOnOneLetter()
        {
            Assert.Equal(Verdict.AccentsOnly, this.grader.Grade(new Question { Answer = "à" }, "a").Verdict);
        }

        /// <summary>A miss is reported as being in the article or in the word.</summary>
        [Theory]
        [InlineData("un genou", "une genou", Verdict.LeadWordWrong)]
        [InlineData("un genou", "genou", Verdict.LeadWordMissing)]
        [InlineData("un genou", "un genoux", Verdict.WordWrong)]
        [InlineData("des cailloux", "des caillous", Verdict.WordWrong)]
        [InlineData("se succéder", "ce succéder", Verdict.Wrong)]
        [InlineData("se succéder", "succéder", Verdict.LeadWordMissing)]
        [InlineData("s'affronter", "s'afronter", Verdict.WordWrong)]
        [InlineData("un genou", "le chat", Verdict.Wrong)]
        [InlineData("partout", "partou", Verdict.Wrong)]
        public void ArticleVersusWord(string expected, string given, Verdict verdict)
        {
            Assert.Equal(verdict, this.grader.Grade(Word(expected), given).Verdict);
        }

        /// <summary>Feedback mentions the determiner for nouns and the pronoun for reflexive verbs.</summary>
        [Fact]
        public void LeadWordFeedback_UsesTheRightTerm()
        {
            Assert.Contains("déterminant", this.grader.Grade(Word("un genou"), "une genou").Feedback);
            Assert.Contains("pronom", this.grader.Grade(Word("se succéder"), "succéder").Feedback);
        }

        /// <summary>Conjugation answers are accepted with or without the pronoun.</summary>
        [Theory]
        [InlineData("faire", 3, "faisions")]
        [InlineData("faire", 3, "nous faisions")]
        [InlineData("faire", 3, "Nous  Faisions")]
        [InlineData("faire", 2, "faisait")]
        [InlineData("faire", 2, "il faisait")]
        [InlineData("faire", 2, "elle faisait")]
        [InlineData("faire", 2, "on faisait")]
        [InlineData("venir", 5, "elles venaient")]
        [InlineData("finir", 0, "je finissais")]
        public void Conjugation_AcceptsWithOrWithoutPronoun(string verb, int person, string given)
        {
            Assert.Equal(Verdict.Correct, this.grader.Grade(Conj(verb, "imparfait", person), given).Verdict);
        }

        /// <summary>Elision: j'avais, j'étais, j'allais are the model answers; "je avais" gets elision feedback.</summary>
        [Theory]
        [InlineData("avoir", "j'avais", "avais", "je avais")]
        [InlineData("être", "j'étais", "étais", "je étais")]
        [InlineData("aller", "j'allais", "allais", "je allais")]
        [InlineData("acheter", "j'achetais", "achetais", "je achetais")]
        public void Elision_IsHandled(string verb, string model, string bare, string trap)
        {
            Question question = Conj(verb, "imparfait", 0);
            Assert.Equal(model, question.Answer);
            Assert.Equal(Verdict.Correct, this.grader.Grade(question, model).Verdict);
            Assert.Equal(Verdict.Correct, this.grader.Grade(question, model.Replace('\'', '’')).Verdict);
            Assert.Equal(Verdict.Correct, this.grader.Grade(question, bare).Verdict);

            GradeResult trapped = this.grader.Grade(question, trap);
            Assert.Equal(Verdict.ElisionWrong, trapped.Verdict);
            Assert.Contains("j'", trapped.Feedback);
        }

        /// <summary>No elision before a consonant: "je faisais", and "j'faisais" is wrong.</summary>
        [Fact]
        public void NoElision_BeforeConsonant()
        {
            Question question = Conj("faire", "imparfait", 0);
            Assert.Equal("je faisais", question.Answer);
            Assert.Empty(question.ElisionTraps);
            Assert.NotEqual(Verdict.Correct, this.grader.Grade(question, "j'faisais").Verdict);
        }

        /// <summary>Accent-only misses are recognised on conjugations too ("etais", "j'etais").</summary>
        [Theory]
        [InlineData("etais")]
        [InlineData("j'etais")]
        public void Conjugation_AccentOnly(string given)
        {
            Assert.Equal(Verdict.AccentsOnly, this.grader.Grade(Conj("être", "imparfait", 0), given).Verdict);
        }

        /// <summary>The wrong person is simply wrong.</summary>
        [Fact]
        public void Conjugation_WrongPersonIsWrong()
        {
            Assert.Equal(Verdict.Wrong, this.grader.Grade(Conj("faire", "imparfait", 3), "faisiez").Verdict);
        }

        /// <summary>An empty answer is "Empty", not a miss; null is handled.</summary>
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void EmptyAnswer_IsNotAMiss(string? given)
        {
            Assert.Equal(Verdict.Empty, this.grader.Grade(Word("un genou"), given).Verdict);
        }

        /// <summary>Plural questions accept the bare plural or the full phrase.</summary>
        [Fact]
        public void PluralQuestions_FromSeedWeek()
        {
            var questions = new PluralQuestionGenerator().Generate(WordListParser.Parse(Seed.Read("2026-11-23.txt")));
            Assert.Equal(3, questions.Count);

            Question genou = questions.Single(q => q.Id == "plur:un genou");
            Assert.Equal("un genou → des …", genou.Prompt);
            Assert.Equal(Verdict.Correct, this.grader.Grade(genou, "genoux").Verdict);
            Assert.Equal(Verdict.Correct, this.grader.Grade(genou, "des genoux").Verdict);
            Assert.NotEqual(Verdict.Correct, this.grader.Grade(genou, "genous").Verdict);
            Assert.Equal(Verdict.WordWrong, this.grader.Grade(genou, "des genous").Verdict);

            Question local = questions.Single(q => q.Id == "plur:local");
            Assert.Equal("local → au pluriel : …", local.Prompt);
            Assert.Equal(Verdict.Correct, this.grader.Grade(local, "locaux").Verdict);
            Assert.Equal(Verdict.Wrong, this.grader.Grade(local, "locals").Verdict);
        }
    }
}
