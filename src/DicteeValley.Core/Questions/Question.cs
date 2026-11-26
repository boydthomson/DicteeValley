using System;
using System.Collections.Generic;
using DicteeValley.Core.Model;

namespace DicteeValley.Core.Questions
{
    /// <summary>The kinds of question the mod can ask.</summary>
    public enum QuestionType
    {
        /// <summary>Conjugate a verb for a given person and tense.</summary>
        Conjugation,

        /// <summary>Give the plural of a word.</summary>
        Plural,

        /// <summary>Look at a word, then write it from memory once it is hidden.</summary>
        LookCoverWrite,

        /// <summary>Hear a word and write it (phase 4).</summary>
        HeardDictee,

        /// <summary>Choose the right homophone for a sentence (phase 4).</summary>
        Homophone
    }

    /// <summary>One question, with everything the grader needs to mark an answer.</summary>
    public sealed class Question
    {
        /// <summary>A stable identifier (e.g. "conj:faire:imparfait:3") used to track progress between sessions.</summary>
        public string Id { get; set; } = "";

        /// <summary>The kind of question.</summary>
        public QuestionType Type { get; set; }

        /// <summary>The instruction shown above the prompt, in French (e.g. "Écris le pluriel.").</summary>
        public string Instruction { get; set; } = "";

        /// <summary>What is shown to the child (e.g. "nous — faire — imparfait", or the word to memorise).</summary>
        public string Prompt { get; set; } = "";

        /// <summary>The full correct answer as it is shown after a miss (e.g. "nous faisions", "des genoux").</summary>
        public string Answer { get; set; } = "";

        /// <summary>Other answers which are also fully correct (e.g. "faisions" without the pronoun).</summary>
        public IReadOnlyList<string> Alternates { get; set; } = Array.Empty<string>();

        /// <summary>Answers which are wrong only because of a missing elision (e.g. "je avais"); they get specific feedback.</summary>
        public IReadOnlyList<string> ElisionTraps { get; set; } = Array.Empty<string>();

        /// <summary>Whether a miss should be analysed as "article/pronoun wrong" versus "word wrong".</summary>
        public bool AnalyseLeadWord { get; set; }

        /// <summary>Whether the prompt must be hidden before the child may type (look-cover-write).</summary>
        public bool HidePromptBeforeAnswer { get; set; }

        /// <inheritdoc />
        public override string ToString()
        {
            return $"{this.Id} [{this.Prompt} → {this.Answer}]";
        }
    }

    /// <summary>Produces the questions of one type from a week's list. Adding a question type means adding one implementation.</summary>
    public interface IQuestionGenerator
    {
        /// <summary>The type of question produced.</summary>
        QuestionType Type { get; }

        /// <summary>Generate every question this type can ask about a week. Must never throw.</summary>
        /// <param name="week">The week's list (already filtered by tier).</param>
        /// <returns>The questions; empty if the week has nothing suitable.</returns>
        IReadOnlyList<Question> Generate(WeekList week);
    }
}
