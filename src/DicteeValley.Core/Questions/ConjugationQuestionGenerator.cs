using System;
using System.Collections.Generic;
using DicteeValley.Core.Conjugation;
using DicteeValley.Core.Language;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Model;
using DicteeValley.Core.Text;

namespace DicteeValley.Core.Questions
{
    /// <summary>Asks "nous — faire — imparfait" and expects "faisions" (with or without the pronoun).</summary>
    public sealed class ConjugationQuestionGenerator : IQuestionGenerator
    {
        /// <summary>The conjugation data.</summary>
        private readonly ConjugationTable table;

        /// <summary>Where to log.</summary>
        private readonly IDicteeLogger logger;

        /// <summary>The language being practised (pronouns, elision, tense names).</summary>
        private readonly LanguagePack language;

        /// <summary>Construct an instance.</summary>
        /// <param name="table">The hand-checked conjugation data.</param>
        /// <param name="logger">Where to log.</param>
        /// <param name="language">The language being practised; null for French.</param>
        public ConjugationQuestionGenerator(ConjugationTable table, IDicteeLogger? logger = null, LanguagePack? language = null)
        {
            this.table = table;
            this.logger = logger ?? NullDicteeLogger.Instance;
            this.language = language ?? LanguagePack.Default;
        }

        /// <inheritdoc />
        public QuestionType Type => QuestionType.Conjugation;

        /// <inheritdoc />
        public IReadOnlyList<Question> Generate(WeekList week)
        {
            var questions = new List<Question>();
            try
            {
                foreach (VerbSet set in week.Verbs)
                {
                    foreach (string verb in set.Infinitives)
                    {
                        if (!this.table.TryGet(verb, set.Tense, out string[] forms))
                        {
                            this.logger.Warn($"No conjugation data for {verb} ({this.language.TenseDisplay(set.Tense)}); its questions are skipped.");
                            continue;
                        }
                        for (int person = 0; person < 6; person++)
                        {
                            if (this.language.Persons[person].Enabled)
                                questions.Add(this.BuildQuestion(verb, set.Tense, person, forms[person]));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                this.logger.Error($"Conjugation question generation failed: {ex}");
            }
            this.logger.Trace($"Conjugation generator: {questions.Count} question(s) from {week.SourceName}.");
            return questions;
        }

        /// <summary>Build the question for one verb, tense and person.</summary>
        /// <param name="verb">The infinitive.</param>
        /// <param name="tense">The canonical tense key.</param>
        /// <param name="person">The person index, 0 (je) to 5 (ils).</param>
        /// <param name="form">The conjugated form without pronoun.</param>
        /// <returns>The question.</returns>
        private Question BuildQuestion(string verb, string tense, int person, string form)
        {
            PersonSpec spec = this.language.Persons[person];
            var alternates = new List<string> { form }; // the bare verb form is always accepted
            var traps = new List<string>();
            string answer;

            if (person == 0 && this.language.ElidedFirstPerson.Length > 0 && FrenchText.StartsWithVowel(form))
            {
                // Elision: "je" + vowel becomes "j'" (j'avais, j'étais, j'allais). "je avais" is a specific, teachable miss.
                answer = this.language.ElidedFirstPerson + form;
                traps.Add(spec.Pronouns[0] + " " + form);
            }
            else
            {
                answer = spec.Pronouns[0] + " " + form;
                for (int i = 1; i < spec.Pronouns.Count; i++)
                    alternates.Add(spec.Pronouns[i] + " " + form);
            }

            return new Question
            {
                Id = $"conj:{verb}:{tense}:{person}",
                Type = QuestionType.Conjugation,
                Instruction = this.language.T("q.conjugate"),
                Prompt = $"{spec.Prompt} — {verb} — {this.language.TenseDisplay(tense)}",
                Answer = answer,
                Alternates = alternates,
                ElisionTraps = traps
            };
        }
    }
}
