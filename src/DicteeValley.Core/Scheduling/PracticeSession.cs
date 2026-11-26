using System;
using System.Collections.Generic;
using System.Linq;
using DicteeValley.Core.Grading;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Progress;
using DicteeValley.Core.Questions;

namespace DicteeValley.Core.Scheduling
{
    /// <summary>What the session is waiting for.</summary>
    public enum SessionPhase
    {
        /// <summary>Waiting for an answer to <see cref="PracticeSession.Current"/>.</summary>
        Answering,

        /// <summary>The last answer was wrong: the correct spelling is shown and must be retyped.</summary>
        Retyping,

        /// <summary>The required number of correct answers has been reached.</summary>
        Finished
    }

    /// <summary>The state machine of one practice session. Pure: no game or UI references.</summary>
    /// <remarks>
    /// On a miss the child sees the correct spelling, must retype it, and the question comes back a few questions
    /// later. The session ends after <see cref="Target"/> correct answers (retyped corrections do not count).
    /// </remarks>
    public sealed class PracticeSession
    {
        /// <summary>How many questions later a missed item is asked again.</summary>
        private const int RequeueDistance = 3;

        /// <summary>The questions still to ask, in order.</summary>
        private readonly List<Question> queue;

        /// <summary>The original plan, used to refill the queue if it ever runs dry.</summary>
        private readonly List<Question> plan;

        /// <summary>The grader.</summary>
        private readonly IGrader grader;

        /// <summary>The scheduler which records Leitner results.</summary>
        private readonly IScheduler scheduler;

        /// <summary>The progress state updated as answers come in.</summary>
        private readonly ProgressState state;

        /// <summary>Where to log.</summary>
        private readonly IDicteeLogger logger;

        /// <summary>The ids of questions already attempted this session (only the first attempt moves Leitner boxes up).</summary>
        private readonly HashSet<string> attempted = new HashSet<string>();

        /// <summary>Construct a session.</summary>
        /// <param name="plan">The questions to ask, in order (from <see cref="IScheduler.PlanSession"/>).</param>
        /// <param name="target">The number of correct answers required.</param>
        /// <param name="grader">The grader.</param>
        /// <param name="scheduler">The scheduler which records results.</param>
        /// <param name="state">The progress state to update.</param>
        /// <param name="logger">Where to log.</param>
        public PracticeSession(IReadOnlyList<Question> plan, int target, IGrader grader, IScheduler scheduler, ProgressState state, IDicteeLogger? logger = null)
        {
            this.plan = plan.ToList();
            this.queue = plan.ToList();
            this.Target = Math.Max(1, target);
            this.grader = grader;
            this.scheduler = scheduler;
            this.state = state;
            this.logger = logger ?? NullDicteeLogger.Instance;
            this.Phase = this.queue.Count == 0 ? SessionPhase.Finished : SessionPhase.Answering;
            this.LogCurrent();
        }

        /// <summary>The number of correct answers required.</summary>
        public int Target { get; }

        /// <summary>The number of correct answers so far.</summary>
        public int CorrectCount { get; private set; }

        /// <summary>The number of misses so far (retype steps are not counted).</summary>
        public int MissCount { get; private set; }

        /// <summary>What the session is waiting for.</summary>
        public SessionPhase Phase { get; private set; }

        /// <summary>The question being asked (or retyped), or null when finished.</summary>
        public Question? Current => this.Phase == SessionPhase.Finished || this.queue.Count == 0 ? null : this.queue[0];

        /// <summary>Whether the session finished without a single miss.</summary>
        public bool IsPerfect => this.Phase == SessionPhase.Finished && this.MissCount == 0 && this.CorrectCount >= this.Target;

        /// <summary>Every attempt so far, for the parent log.</summary>
        public List<AttemptRecord> Attempts { get; } = new List<AttemptRecord>();

        /// <summary>Submit an answer for the current question and advance the session.</summary>
        /// <param name="answer">What the child typed.</param>
        /// <returns>The grading result (an "empty" verdict changes nothing).</returns>
        public GradeResult Submit(string? answer)
        {
            Question? question = this.Current;
            if (question == null)
                return new GradeResult(Verdict.Empty, "", "session already finished");

            GradeResult result = this.grader.Grade(question, answer);
            if (result.Verdict == Verdict.Empty)
                return result; // pressing Enter on an empty box is not a miss

            bool retype = this.Phase == SessionPhase.Retyping;
            this.Attempts.Add(new AttemptRecord
            {
                QuestionId = question.Id,
                Type = question.Type.ToString(),
                Prompt = question.Prompt,
                Expected = question.Answer,
                Given = answer ?? "",
                Verdict = result.Verdict.ToString(),
                IsRetype = retype
            });

            if (retype)
            {
                if (result.IsCorrect)
                {
                    // Correction copied properly: ask it again a few questions later, then move on.
                    this.queue.RemoveAt(0);
                    int position = Math.Min(RequeueDistance, this.queue.Count);
                    this.queue.Insert(position, question);
                    this.Phase = SessionPhase.Answering;
                    this.logger.Debug($"Retype OK for {question.Id}; it will come back after {position} other question(s).");
                    this.LogCurrent();
                }
                else
                {
                    this.logger.Debug($"Retype of {question.Id} still wrong (\"{answer}\"); asking again.");
                }
                return result;
            }

            bool firstAttempt = this.attempted.Add(question.Id);
            if (result.IsCorrect)
            {
                this.CorrectCount++;
                if (firstAttempt)
                    this.scheduler.RecordFirstAttempt(this.state, question, correct: true);
                this.queue.RemoveAt(0);
                this.logger.Debug($"Correct ({this.CorrectCount}/{this.Target}).");
                this.Advance();
            }
            else
            {
                // Any miss sends the item back to box 1, whether or not it was the first attempt.
                this.MissCount++;
                this.scheduler.RecordFirstAttempt(this.state, question, correct: false);
                this.Phase = SessionPhase.Retyping;
                this.logger.Debug($"Miss on {question.Id} ({result.Verdict}); showing the correction \"{question.Answer}\" to retype.");
            }
            return result;
        }

        /// <summary>Move to the next question, or finish.</summary>
        private void Advance()
        {
            if (this.CorrectCount >= this.Target)
            {
                this.Phase = SessionPhase.Finished;
                this.logger.Debug($"Session finished: {this.CorrectCount} correct, {this.MissCount} miss(es).");
                return;
            }
            if (this.queue.Count == 0)
            {
                // Defensive: the plan was shorter than the target. Go round again rather than strand the player.
                this.logger.Debug("Question queue ran dry before the target; repeating the plan.");
                this.queue.AddRange(this.plan);
            }
            this.Phase = this.queue.Count == 0 ? SessionPhase.Finished : SessionPhase.Answering;
            this.LogCurrent();
        }

        /// <summary>Log the question now being asked.</summary>
        private void LogCurrent()
        {
            Question? question = this.Current;
            if (question != null)
                this.logger.Debug($"Asking {question.Id}: \"{question.Prompt}\" (expected \"{question.Answer}\").");
        }
    }
}
