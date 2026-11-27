using System;
using System.Collections.Generic;
using DicteeValley.Core.Grading;
using DicteeValley.Core.Language;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Model;
using DicteeValley.Core.Text;

namespace DicteeValley.Core.Questions
{
    /// <summary>Asks for the plural of each singular/plural pair: "un genou → des …" expects "genoux".</summary>
    public sealed class PluralQuestionGenerator : IQuestionGenerator
    {
        /// <summary>Where to log.</summary>
        private readonly IDicteeLogger logger;

        /// <summary>The language being practised.</summary>
        private readonly LanguagePack language;

        /// <summary>Construct an instance.</summary>
        /// <param name="logger">Where to log.</param>
        /// <param name="language">The language being practised; null for French.</param>
        public PluralQuestionGenerator(IDicteeLogger? logger = null, LanguagePack? language = null)
        {
            this.logger = logger ?? NullDicteeLogger.Instance;
            this.language = language ?? LanguagePack.Default;
        }

        /// <inheritdoc />
        public QuestionType Type => QuestionType.Plural;

        /// <inheritdoc />
        public IReadOnlyList<Question> Generate(WeekList week)
        {
            var questions = new List<Question>();
            try
            {
                foreach (WordEntry word in week.Words)
                {
                    if (word.Plural == null)
                        continue;

                    // "des genoux" → the article is given in the prompt, so "genoux" alone is a complete answer.
                    LeadWord.Split(FrenchText.Key(word.Plural), out string lead, out string rest, this.language);
                    bool hasArticle = lead.Length > 0 && rest.Length > 0;
                    string shownArticle = lead.Trim();

                    questions.Add(new Question
                    {
                        Id = "plur:" + FrenchText.Key(word.Text),
                        Type = QuestionType.Plural,
                        Instruction = this.language.T("q.plural"),
                        Prompt = hasArticle ? $"{word.Text} → {shownArticle} …" : this.language.T("q.pluralPrompt", word.Text),
                        Answer = word.Plural,
                        Alternates = hasArticle ? new[] { rest } : Array.Empty<string>(),
                        AnalyseLeadWord = hasArticle
                    });
                }
            }
            catch (Exception ex)
            {
                this.logger.Error($"Plural question generation failed: {ex}");
            }
            this.logger.Trace($"Plural generator: {questions.Count} question(s) from {week.SourceName}.");
            return questions;
        }
    }

    /// <summary>Shows each word for a few seconds, hides it, and expects it written from memory.</summary>
    public sealed class LookCoverWriteQuestionGenerator : IQuestionGenerator
    {
        /// <summary>Where to log.</summary>
        private readonly IDicteeLogger logger;

        /// <summary>The language being practised.</summary>
        private readonly LanguagePack language;

        /// <summary>Construct an instance.</summary>
        /// <param name="logger">Where to log.</param>
        /// <param name="language">The language being practised; null for French.</param>
        public LookCoverWriteQuestionGenerator(IDicteeLogger? logger = null, LanguagePack? language = null)
        {
            this.logger = logger ?? NullDicteeLogger.Instance;
            this.language = language ?? LanguagePack.Default;
        }

        /// <inheritdoc />
        public QuestionType Type => QuestionType.LookCoverWrite;

        /// <inheritdoc />
        public IReadOnlyList<Question> Generate(WeekList week)
        {
            var questions = new List<Question>();
            var seen = new HashSet<string>();
            try
            {
                foreach (WordEntry word in week.Words)
                {
                    // Both forms of a pair can come up in the dictée, so each is its own item.
                    foreach (string? text in new[] { word.Text, word.Plural })
                    {
                        if (text == null || !seen.Add(FrenchText.Key(text)))
                            continue;
                        questions.Add(new Question
                        {
                            Id = "lcw:" + FrenchText.Key(text),
                            Type = QuestionType.LookCoverWrite,
                            Instruction = this.language.T("q.lcw"),
                            Prompt = text,
                            Answer = text,
                            AnalyseLeadWord = true,
                            HidePromptBeforeAnswer = true
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                this.logger.Error($"Look-cover-write question generation failed: {ex}");
            }
            this.logger.Trace($"Look-cover-write generator: {questions.Count} question(s) from {week.SourceName}.");
            return questions;
        }
    }
}
