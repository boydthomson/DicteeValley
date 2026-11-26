using System;
using System.Linq;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Questions;
using DicteeValley.Core.Text;

namespace DicteeValley.Core.Grading
{
    /// <summary>The possible outcomes of grading an answer.</summary>
    public enum Verdict
    {
        /// <summary>Fully correct.</summary>
        Correct,

        /// <summary>Nothing was typed; not counted as a miss.</summary>
        Empty,

        /// <summary>Right letters, wrong or missing accents.</summary>
        AccentsOnly,

        /// <summary>The word is right but the article/pronoun in front is wrong.</summary>
        LeadWordWrong,

        /// <summary>The word is right but the article/pronoun in front is missing.</summary>
        LeadWordMissing,

        /// <summary>The article/pronoun is right but the word is misspelled.</summary>
        WordWrong,

        /// <summary>Right verb form but "je" was not elided to "j'".</summary>
        ElisionWrong,

        /// <summary>Wrong in some other way.</summary>
        Wrong
    }

    /// <summary>The result of grading one answer.</summary>
    public sealed class GradeResult
    {
        /// <summary>Construct an instance.</summary>
        /// <param name="verdict">The outcome.</param>
        /// <param name="feedback">The French feedback for the child.</param>
        /// <param name="reason">The explanation for the debug log (English).</param>
        public GradeResult(Verdict verdict, string feedback, string reason)
        {
            this.Verdict = verdict;
            this.Feedback = feedback;
            this.Reason = reason;
        }

        /// <summary>The outcome.</summary>
        public Verdict Verdict { get; }

        /// <summary>Whether the answer counts as correct.</summary>
        public bool IsCorrect => this.Verdict == Verdict.Correct;

        /// <summary>The feedback shown to the child, in French.</summary>
        public string Feedback { get; }

        /// <summary>Why this verdict was reached, for the debug log.</summary>
        public string Reason { get; }
    }

    /// <summary>Grades an answer to a question.</summary>
    public interface IGrader
    {
        /// <summary>Grade an answer. Must never throw.</summary>
        /// <param name="question">The question asked.</param>
        /// <param name="answer">What the child typed.</param>
        /// <returns>The verdict with feedback.</returns>
        GradeResult Grade(Question question, string? answer);
    }

    /// <summary>Splits a phrase into its leading article/pronoun and the rest ("un genou" → "un" + "genou").</summary>
    public static class LeadWord
    {
        /// <summary>Articles and determiners which are followed by a space.</summary>
        private static readonly string[] Determiners = { "un", "une", "des", "le", "la", "les", "du", "de", "au", "aux" };

        /// <summary>Split a comparison key into lead word and rest.</summary>
        /// <param name="key">The phrase, already passed through <see cref="FrenchText.Key"/>.</param>
        /// <param name="lead">The lead word including its trailing space or apostrophe ("un ", "l'", "se "), or empty.</param>
        /// <param name="rest">The remainder of the phrase.</param>
        public static void Split(string key, out string lead, out string rest)
        {
            lead = "";
            rest = key;

            // Elided forms: l'auditeur, d'abord, s'affronter.
            if (key.Length > 2 && key[1] == '\'' && "lds".IndexOf(key[0]) >= 0)
            {
                lead = key.Substring(0, 2);
                rest = key.Substring(2);
                return;
            }

            int space = key.IndexOf(' ');
            if (space <= 0 || space == key.Length - 1)
                return;
            string first = key.Substring(0, space);
            if (first == "se" || Determiners.Contains(first))
            {
                lead = key.Substring(0, space + 1);
                rest = key.Substring(space + 1);
            }
        }

        /// <summary>Whether a lead word is the reflexive pronoun (se / s') rather than a determiner.</summary>
        /// <param name="lead">The lead word from <see cref="Split"/>.</param>
        /// <returns>True for "se " and "s'".</returns>
        public static bool IsReflexive(string lead)
        {
            return lead == "se " || lead == "s'";
        }
    }

    /// <summary>The standard grader: accents count, case and apostrophe style do not, and misses get specific French feedback.</summary>
    public sealed class FrenchGrader : IGrader
    {
        /// <summary>Where to log.</summary>
        private readonly IDicteeLogger logger;

        /// <summary>Construct an instance.</summary>
        /// <param name="logger">Where to log.</param>
        public FrenchGrader(IDicteeLogger? logger = null)
        {
            this.logger = logger ?? NullDicteeLogger.Instance;
        }

        /// <inheritdoc />
        public GradeResult Grade(Question question, string? answer)
        {
            GradeResult result;
            try
            {
                result = GradeCore(question, answer);
            }
            catch (Exception ex)
            {
                // Never let a grading bug crash the menu; treat as wrong and say why in the log.
                this.logger.Error($"Grading failed for {question?.Id}: {ex}");
                result = new GradeResult(Verdict.Wrong, "Pas tout à fait.", "grader error: " + ex.Message);
            }
            this.logger.Debug($"Graded {question?.Id}: answer=\"{answer}\" expected=\"{question?.Answer}\" → {result.Verdict} ({result.Reason})");
            return result;
        }

        /// <summary>The grading rules, without the catch-all.</summary>
        /// <param name="question">The question asked.</param>
        /// <param name="answer">What the child typed.</param>
        /// <returns>The verdict with feedback.</returns>
        private static GradeResult GradeCore(Question question, string? answer)
        {
            // Normalise: trim, collapse spaces, NFC, ’ = ', case-insensitive. Accents are kept on purpose.
            string given = FrenchText.Key(answer);
            if (given.Length == 0)
                return new GradeResult(Verdict.Empty, "Écris ta réponse, puis appuie sur Entrée.", "nothing typed");

            string expected = FrenchText.Key(question.Answer);
            string[] accepted = new[] { expected }.Concat(question.Alternates.Select(a => FrenchText.Key(a))).Distinct().ToArray();

            if (accepted.Contains(given))
                return new GradeResult(Verdict.Correct, "Bravo !", given == expected ? "exact match after normalisation" : "matches an accepted alternate");

            if (question.ElisionTraps.Any(trap => FrenchText.Key(trap) == given))
                return new GradeResult(Verdict.ElisionWrong, "Presque ! Devant une voyelle, « je » devient « j' ».", "right form but no elision");

            // Right apart from accents (against any accepted answer).
            string givenBare = FrenchText.StripAccents(given);
            if (accepted.Any(a => FrenchText.StripAccents(a) == givenBare))
                return new GradeResult(Verdict.AccentsOnly, "Presque ! Vérifie les accents.", "matches once accents are ignored");

            if (question.AnalyseLeadWord)
            {
                LeadWord.Split(expected, out string expectedLead, out string expectedRest);
                if (expectedLead.Length > 0)
                {
                    LeadWord.Split(given, out string givenLead, out string givenRest);
                    bool reflexive = LeadWord.IsReflexive(expectedLead);
                    string leadName = reflexive ? "le pronom « se »" : "le déterminant";
                    string restName = reflexive ? "Le verbe" : "Le mot";

                    if (givenRest == expectedRest && givenLead.Length == 0)
                        return new GradeResult(Verdict.LeadWordMissing, $"{restName} est bien écrit, mais il manque {leadName}.", "word right, lead word missing");
                    if (givenRest == expectedRest)
                        return new GradeResult(Verdict.LeadWordWrong, $"{restName} est bien écrit, mais vérifie {leadName}.", $"word right, lead word \"{givenLead.Trim()}\" instead of \"{expectedLead.Trim()}\"");
                    if (givenLead == expectedLead && FrenchText.StripAccents(givenRest) == FrenchText.StripAccents(expectedRest))
                        return new GradeResult(Verdict.AccentsOnly, "Presque ! Vérifie les accents.", "lead word right, word right apart from accents");
                    if (givenLead == expectedLead)
                        return new GradeResult(Verdict.WordWrong, reflexive ? "Le pronom est bon, mais vérifie l'orthographe du verbe." : "Le déterminant est bon, mais vérifie l'orthographe du mot.", "lead word right, word misspelled");
                }
            }

            return new GradeResult(Verdict.Wrong, "Pas tout à fait.", "no accepted answer matches");
        }
    }
}
