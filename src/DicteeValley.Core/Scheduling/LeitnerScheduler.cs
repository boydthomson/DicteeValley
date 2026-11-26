using System;
using System.Collections.Generic;
using System.Linq;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Progress;
using DicteeValley.Core.Questions;

namespace DicteeValley.Core.Scheduling
{
    /// <summary>Chooses the questions for a session and tracks how well each one is known.</summary>
    public interface IScheduler
    {
        /// <summary>Choose the questions for one session. Must never throw.</summary>
        /// <param name="current">This week's questions.</param>
        /// <param name="review">Questions from older weeks.</param>
        /// <param name="state">The saved progress (Leitner boxes).</param>
        /// <param name="count">How many questions to choose.</param>
        /// <returns>The questions in asking order; fewer than <paramref name="count"/> only if no question exists at all.</returns>
        IReadOnlyList<Question> PlanSession(IReadOnlyList<Question> current, IReadOnlyList<Question> review, ProgressState state, int count);

        /// <summary>Record the result of the first attempt at a question in a session.</summary>
        /// <param name="state">The progress to update.</param>
        /// <param name="question">The question answered.</param>
        /// <param name="correct">Whether the first attempt was correct.</param>
        void RecordFirstAttempt(ProgressState state, Question question, bool correct);
    }

    /// <summary>Simple Leitner boxes: a miss sends an item back to box 1, a correct first try moves it up one box (max 5).</summary>
    /// <remarks>Lower boxes are picked more often. Question types are rotated so a session is not ten conjugations in a row.</remarks>
    public sealed class LeitnerScheduler : IScheduler
    {
        /// <summary>The highest box.</summary>
        public const int MaxBox = 5;

        /// <summary>Selection weight per box (index = box); index 0 is for questions never seen.</summary>
        private static readonly double[] Weights = { 3, 6, 4, 3, 2, 1 };

        /// <summary>The random source.</summary>
        private readonly Random random;

        /// <summary>The fraction of a session taken from older weeks (0–1).</summary>
        private readonly double reviewShare;

        /// <summary>Where to log.</summary>
        private readonly IDicteeLogger logger;

        /// <summary>Construct an instance.</summary>
        /// <param name="random">The random source (inject a seeded one in tests).</param>
        /// <param name="reviewShare">The fraction of a session taken from older weeks (0–1).</param>
        /// <param name="logger">Where to log.</param>
        public LeitnerScheduler(Random? random = null, double reviewShare = 0.2, IDicteeLogger? logger = null)
        {
            this.random = random ?? new Random();
            this.reviewShare = Math.Min(1, Math.Max(0, reviewShare));
            this.logger = logger ?? NullDicteeLogger.Instance;
        }

        /// <inheritdoc />
        public IReadOnlyList<Question> PlanSession(IReadOnlyList<Question> current, IReadOnlyList<Question> review, ProgressState state, int count)
        {
            var plan = new List<Question>();
            try
            {
                current ??= Array.Empty<Question>();
                review ??= Array.Empty<Question>();
                if (count <= 0 || (current.Count == 0 && review.Count == 0))
                    return plan;

                // Review slots only exist when there is something to review; everything else is this week's work.
                int reviewSlots = current.Count == 0 ? count : (review.Count == 0 ? 0 : (int)Math.Round(count * this.reviewShare));
                plan.AddRange(this.Pick(current, state, count - reviewSlots));
                plan.AddRange(this.Pick(review, state, reviewSlots));
                this.Shuffle(plan);
                this.logger.Debug($"Session plan: {plan.Count} question(s) ({count - reviewSlots} from this week, {reviewSlots} review): {string.Join(", ", plan.Select(q => q.Id))}");
            }
            catch (Exception ex)
            {
                this.logger.Error($"Session planning failed: {ex}");
            }
            return plan;
        }

        /// <inheritdoc />
        public void RecordFirstAttempt(ProgressState state, Question question, bool correct)
        {
            try
            {
                state.Boxes.TryGetValue(question.Id, out int box); // 0 when never seen
                int newBox = correct ? Math.Min(MaxBox, Math.Max(1, box) + 1) : 1;
                state.Boxes[question.Id] = newBox;
                if (!correct)
                {
                    state.MissCounts.TryGetValue(question.Id, out int misses);
                    state.MissCounts[question.Id] = misses + 1;
                }
                this.logger.Trace($"Leitner: {question.Id} box {box} → {newBox} ({(correct ? "correct" : "missed")}).");
            }
            catch (Exception ex)
            {
                this.logger.Error($"Could not record the result for {question?.Id}: {ex.Message}");
            }
        }

        /// <summary>Pick questions from a pool: rotate through the types, and within a type prefer low Leitner boxes.</summary>
        /// <param name="pool">The questions to pick from.</param>
        /// <param name="state">The saved progress.</param>
        /// <param name="count">How many to pick.</param>
        /// <returns>The picked questions. Items repeat only when the pool is smaller than <paramref name="count"/>.</returns>
        private List<Question> Pick(IReadOnlyList<Question> pool, ProgressState state, int count)
        {
            var picked = new List<Question>();
            if (count <= 0 || pool.Count == 0)
                return picked;

            Dictionary<QuestionType, List<Question>> byType = this.GroupByType(pool);
            List<QuestionType> types = byType.Keys.ToList();
            this.Shuffle(types);

            int turn = 0;
            while (picked.Count < count)
            {
                if (byType.Values.All(list => list.Count == 0))
                    byType = this.GroupByType(pool); // pool exhausted: start another pass (repeats are unavoidable)

                QuestionType type = types[turn++ % types.Count];
                List<Question> candidates = byType[type];
                if (candidates.Count == 0)
                    continue;

                Question choice = this.WeightedChoice(candidates, state);
                candidates.Remove(choice);
                picked.Add(choice);
            }
            return picked;
        }

        /// <summary>Group a pool by question type.</summary>
        /// <param name="pool">The questions.</param>
        /// <returns>A mutable list per type.</returns>
        private Dictionary<QuestionType, List<Question>> GroupByType(IReadOnlyList<Question> pool)
        {
            return pool.GroupBy(q => q.Type).ToDictionary(g => g.Key, g => g.ToList());
        }

        /// <summary>Choose one question at random, weighted by its Leitner box.</summary>
        /// <param name="candidates">The questions to choose from (not empty).</param>
        /// <param name="state">The saved progress.</param>
        /// <returns>The chosen question.</returns>
        private Question WeightedChoice(List<Question> candidates, ProgressState state)
        {
            double total = 0;
            var weights = new double[candidates.Count];
            for (int i = 0; i < candidates.Count; i++)
            {
                state.Boxes.TryGetValue(candidates[i].Id, out int box);
                weights[i] = Weights[Math.Min(MaxBox, Math.Max(0, box))];
                total += weights[i];
            }

            double roll = this.random.NextDouble() * total;
            for (int i = 0; i < candidates.Count; i++)
            {
                roll -= weights[i];
                if (roll < 0)
                    return candidates[i];
            }
            return candidates[candidates.Count - 1]; // floating-point edge case
        }

        /// <summary>Shuffle a list in place (Fisher–Yates).</summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="list">The list to shuffle.</param>
        private void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = this.random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
