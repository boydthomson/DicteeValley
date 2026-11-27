using System;
using System.Collections.Generic;
using System.Globalization;

namespace DicteeValley.Core.Progress
{
    /// <summary>What is remembered between sessions (stored in SMAPI global data, so it is not per-save).</summary>
    public sealed class ProgressState
    {
        /// <summary>The real date (yyyy-MM-dd) the gate was last opened, by completing a session or by the parent bypass.</summary>
        public string? LastGateOpenDate { get; set; }

        /// <summary>The real date (yyyy-MM-dd) a session was last completed (bypasses do not count).</summary>
        public string? LastCompletedDate { get; set; }

        /// <summary>The in-game day key last satisfied, for the InGameDay gate mode.</summary>
        public string? LastInGameDayKey { get; set; }

        /// <summary>The gate period (real date or in-game day key) the gold reward was last given for: one reward per period.</summary>
        public string? LastRewardKey { get; set; }

        /// <summary>The in-game day key the mission counter below belongs to.</summary>
        public string? MissionDayKey { get; set; }

        /// <summary>How many Pierre missions were completed on <see cref="MissionDayKey"/>.</summary>
        public int MissionsDoneThatDay { get; set; }

        /// <summary>Total Pierre missions completed.</summary>
        public int MissionsCompleted { get; set; }

        /// <summary>Consecutive real days with a completed session.</summary>
        public int Streak { get; set; }

        /// <summary>The longest streak so far.</summary>
        public int BestStreak { get; set; }

        /// <summary>Total sessions completed.</summary>
        public int SessionsCompleted { get; set; }

        /// <summary>Leitner box (1 = needs most practice … 5 = known) per question id. Unseen questions are absent.</summary>
        public Dictionary<string, int> Boxes { get; set; } = new Dictionary<string, int>();

        /// <summary>How many times each question id has been missed, ever.</summary>
        public Dictionary<string, int> MissCounts { get; set; } = new Dictionary<string, int>();
    }

    /// <summary>One answer attempt, for the parent log.</summary>
    public sealed class AttemptRecord
    {
        /// <summary>The question id.</summary>
        public string QuestionId { get; set; } = "";

        /// <summary>The question type name.</summary>
        public string Type { get; set; } = "";

        /// <summary>What was shown.</summary>
        public string Prompt { get; set; } = "";

        /// <summary>The correct answer.</summary>
        public string Expected { get; set; } = "";

        /// <summary>What was typed.</summary>
        public string Given { get; set; } = "";

        /// <summary>The grading verdict name.</summary>
        public string Verdict { get; set; } = "";

        /// <summary>Whether this attempt was the "retype the correction" step after a miss.</summary>
        public bool IsRetype { get; set; }
    }

    /// <summary>One practice session, for the parent log.</summary>
    public sealed class SessionRecord
    {
        /// <summary>The real date, yyyy-MM-dd.</summary>
        public string Date { get; set; } = "";

        /// <summary>When the session started (local, ISO 8601).</summary>
        public string StartedAt { get; set; } = "";

        /// <summary>When the session ended (local, ISO 8601).</summary>
        public string FinishedAt { get; set; } = "";

        /// <summary>"completed", "bypassed" (parent key) or "abandoned" (game closed / returned to title).</summary>
        public string Outcome { get; set; } = "";

        /// <summary>The word file used.</summary>
        public string WeekFile { get; set; } = "";

        /// <summary>The number of correct answers required.</summary>
        public int Target { get; set; }

        /// <summary>The number of correct answers given.</summary>
        public int CorrectCount { get; set; }

        /// <summary>The number of misses (retype steps are not counted).</summary>
        public int MissCount { get; set; }

        /// <summary>The streak after this session.</summary>
        public int Streak { get; set; }

        /// <summary>Every attempt, in order.</summary>
        public List<AttemptRecord> Attempts { get; set; } = new List<AttemptRecord>();
    }

    /// <summary>Persists progress. Implementations must never throw.</summary>
    public interface IProgressStore
    {
        /// <summary>Load the saved state (a fresh state if none exists or it is unreadable).</summary>
        /// <returns>The state, never null.</returns>
        ProgressState LoadState();

        /// <summary>Save the state.</summary>
        /// <param name="state">The state to save.</param>
        void SaveState(ProgressState state);

        /// <summary>Append a session to the parent log (<c>progress.json</c> and <c>progress.log</c>).</summary>
        /// <param name="session">The session to record.</param>
        void AppendSession(SessionRecord session);
    }

    /// <summary>How often the practice gate applies.</summary>
    public enum GateMode
    {
        /// <summary>Once per real-life day (the default).</summary>
        RealDay,

        /// <summary>Every in-game morning.</summary>
        InGameDay,

        /// <summary>Never: practice only starts from the console command.</summary>
        Off
    }

    /// <summary>The pure rules for the daily gate and the streak counter.</summary>
    public static class DailyGate
    {
        /// <summary>The date format used in <see cref="ProgressState"/>.</summary>
        public const string DateFormat = "yyyy-MM-dd";

        /// <summary>Format a date the way the state stores it.</summary>
        /// <param name="date">The date.</param>
        /// <returns>The yyyy-MM-dd text.</returns>
        public static string Format(DateOnly date)
        {
            return date.ToString(DateFormat, CultureInfo.InvariantCulture);
        }

        /// <summary>Whether a practice session is required before play.</summary>
        /// <param name="mode">The configured gate mode.</param>
        /// <param name="today">Today's real local date.</param>
        /// <param name="inGameDayKey">A key identifying the current save and in-game day.</param>
        /// <param name="state">The saved progress.</param>
        /// <returns>True if the gate must close.</returns>
        public static bool IsRequired(GateMode mode, DateOnly today, string inGameDayKey, ProgressState state)
        {
            switch (mode)
            {
                case GateMode.RealDay:
                    return state.LastGateOpenDate != Format(today);
                case GateMode.InGameDay:
                    return state.LastInGameDayKey != inGameDayKey;
                default:
                    return false;
            }
        }

        /// <summary>Record that the gate was opened (session completed or bypassed) and update the streak.</summary>
        /// <param name="state">The state to update.</param>
        /// <param name="today">Today's real local date.</param>
        /// <param name="inGameDayKey">A key identifying the current save and in-game day.</param>
        /// <param name="completed">True if a session was completed; false for a parent bypass (no streak credit).</param>
        public static void MarkOpened(ProgressState state, DateOnly today, string inGameDayKey, bool completed)
        {
            state.LastGateOpenDate = Format(today);
            state.LastInGameDayKey = inGameDayKey;
            if (!completed)
                return;

            state.SessionsCompleted++;
            if (state.LastCompletedDate == Format(today))
                return; // a second session on the same day does not extend the streak

            // Yesterday → the streak continues; anything older (or never) → it restarts at 1.
            state.Streak = state.LastCompletedDate == Format(today.AddDays(-1)) ? state.Streak + 1 : 1;
            state.BestStreak = Math.Max(state.BestStreak, state.Streak);
            state.LastCompletedDate = Format(today);
        }
    }

    /// <summary>The pure rules for Pierre's missions: a limited number per in-game day.</summary>
    public static class MissionRules
    {
        /// <summary>How many missions are still available today.</summary>
        /// <param name="state">The saved progress.</param>
        /// <param name="inGameDayKey">A key identifying the current save and in-game day.</param>
        /// <param name="perDay">The configured number of missions per in-game day.</param>
        /// <returns>The number of missions left (never negative).</returns>
        public static int Remaining(ProgressState state, string inGameDayKey, int perDay)
        {
            int done = state.MissionDayKey == inGameDayKey ? state.MissionsDoneThatDay : 0;
            return Math.Max(0, perDay - done);
        }

        /// <summary>Record a completed mission.</summary>
        /// <param name="state">The progress to update.</param>
        /// <param name="inGameDayKey">A key identifying the current save and in-game day.</param>
        public static void MarkCompleted(ProgressState state, string inGameDayKey)
        {
            if (state.MissionDayKey != inGameDayKey)
            {
                state.MissionDayKey = inGameDayKey;
                state.MissionsDoneThatDay = 0;
            }
            state.MissionsDoneThatDay++;
            state.MissionsCompleted++;
        }
    }
}
