using System;
using System.Collections.Generic;
using System.Linq;
using DicteeValley.Core.Grading;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Model;
using DicteeValley.Core.Progress;
using DicteeValley.Core.Questions;
using DicteeValley.Core.Scheduling;
using DicteeValley.Core.Sources;
using StardewModdingAPI;
using StardewValley;

namespace DicteeValley
{
    /// <summary>Connects the pure quiz logic to the game: the daily gate, the practice menu, rewards and the parent log.</summary>
    /// <remarks>Depends only on the core interfaces (<see cref="IWordListSource"/>, <see cref="IQuestionGenerator"/>,
    /// <see cref="IGrader"/>, <see cref="IScheduler"/>, <see cref="IProgressStore"/>), so any of them can be swapped.</remarks>
    internal sealed class PracticeController
    {
        /// <summary>The SMAPI monitor.</summary>
        private readonly IMonitor monitor;

        /// <summary>Gets the current config (it can be reloaded).</summary>
        private readonly Func<ModConfig> config;

        /// <summary>Where the weekly lists come from.</summary>
        private readonly IWordListSource source;

        /// <summary>One generator per question type.</summary>
        private readonly IReadOnlyList<IQuestionGenerator> generators;

        /// <summary>The grader.</summary>
        private readonly IGrader grader;

        /// <summary>Creates the scheduler for a session (it depends on config values).</summary>
        private readonly Func<IScheduler> schedulerFactory;

        /// <summary>Where progress is kept.</summary>
        private readonly IProgressStore store;

        /// <summary>The core logger.</summary>
        private readonly IDicteeLogger logger;

        /// <summary>The saved progress, loaded lazily.</summary>
        private ProgressState? state;

        /// <summary>The open practice menu, if any.</summary>
        private PracticeMenu? menu;

        /// <summary>The session being played, if any.</summary>
        private PracticeSession? session;

        /// <summary>Whether a gated session should be opened as soon as the player is free.</summary>
        private bool gatePending;

        /// <summary>Whether a gated session is in progress (the menu must stay up).</summary>
        private bool gateActive;

        /// <summary>Whether the current session was started by the gate (rather than the console command).</summary>
        private bool sessionGated;

        /// <summary>Whether the current session's outcome has been recorded.</summary>
        private bool sessionRecorded;

        /// <summary>When the current session started.</summary>
        private DateTime sessionStarted;

        /// <summary>The word file used by the current session.</summary>
        private string sessionWeekFile = "";

        /// <summary>Construct an instance.</summary>
        /// <param name="monitor">The SMAPI monitor.</param>
        /// <param name="config">Gets the current config.</param>
        /// <param name="source">Where the weekly lists come from.</param>
        /// <param name="generators">One generator per question type.</param>
        /// <param name="grader">The grader.</param>
        /// <param name="schedulerFactory">Creates the scheduler for a session.</param>
        /// <param name="store">Where progress is kept.</param>
        /// <param name="logger">The core logger.</param>
        public PracticeController(IMonitor monitor, Func<ModConfig> config, IWordListSource source, IReadOnlyList<IQuestionGenerator> generators, IGrader grader, Func<IScheduler> schedulerFactory, IProgressStore store, IDicteeLogger logger)
        {
            this.monitor = monitor;
            this.config = config;
            this.source = source;
            this.generators = generators;
            this.grader = grader;
            this.schedulerFactory = schedulerFactory;
            this.store = store;
            this.logger = logger;
        }

        /// <summary>The saved progress (loaded on first use).</summary>
        private ProgressState State => this.state ??= this.store.LoadState();

        /// <summary>Today's real local date.</summary>
        private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

        /// <summary>A key identifying the loaded save and its in-game day.</summary>
        private static string InGameDayKey => $"{Constants.SaveFolderName}:{Game1.stats.DaysPlayed}";

        /*********
        ** Event entry points (called by ModEntry inside try/catch)
        *********/
        /// <summary>Decide at the start of an in-game day whether practice is required.</summary>
        public void OnDayStarted()
        {
            ModConfig cfg = this.config();
            if (!cfg.Enabled)
            {
                this.monitor.Log("Gate check skipped: the mod is disabled in config.json.", LogLevel.Trace);
                return;
            }
            if (Context.IsMultiplayer)
            {
                this.monitor.Log("Gate check skipped: multiplayer is not supported.", LogLevel.Debug);
                return;
            }
            if (this.gateActive || this.gatePending)
                return;

            this.state = this.store.LoadState(); // re-read so a reset from another save or a hand edit is respected
            bool required = DailyGate.IsRequired(cfg.GateMode, Today, InGameDayKey, this.State);
            this.monitor.Log($"Gate check: mode={cfg.GateMode}, today={DailyGate.Format(Today)}, lastOpen={this.State.LastGateOpenDate ?? "never"}, inGameDay={InGameDayKey} → practice {(required ? "REQUIRED" : "not required")}.", LogLevel.Debug);
            this.gatePending = required;
        }

        /// <summary>Open or re-open the gated menu when the player is free, and notice when a menu went away.</summary>
        public void OnUpdateTicked()
        {
            if (!Context.IsWorldReady)
                return;

            if (this.gatePending && Context.IsPlayerFree)
            {
                // Waiting for IsPlayerFree keeps the quiz from colliding with wake-up events or other menus.
                this.gatePending = false;
                if (!this.StartSession(gated: true))
                    this.monitor.Log("Practice could not start, so the game is not blocked today. Run dictee_check for details.", LogLevel.Error);
                return;
            }

            if (this.menu == null || Game1.activeClickableMenu == this.menu)
                return;

            // Our menu is no longer on screen.
            if (this.gateActive && !this.menu.IsDone)
            {
                if (Context.IsPlayerFree)
                {
                    this.monitor.Log("The practice menu was closed before the session ended; re-opening it.", LogLevel.Debug);
                    Game1.activeClickableMenu = this.menu;
                }
                return;
            }

            this.menu.ReleaseKeyboard();
            if (!this.sessionRecorded)
                this.RecordSession("abandoned");
            this.monitor.Log("Practice menu closed.", LogLevel.Trace);
            this.menu = null;
            this.session = null;
        }

        /// <summary>The parent pressed the bypass key combination.</summary>
        public void OnBypassPressed()
        {
            if (this.menu == null || !this.gateActive)
            {
                this.gatePending = false; // also cancels a gate which has not opened yet
                return;
            }

            this.monitor.Log("PARENT BYPASS: the practice menu was closed with the bypass key. No reward, no streak credit.", LogLevel.Warn);
            DailyGate.MarkOpened(this.State, Today, InGameDayKey, completed: false);
            this.store.SaveState(this.State);
            this.RecordSession("bypassed");
            this.ReleaseGate();
            this.TryHud("Dictée : séance passée (parent).");
        }

        /// <summary>The player returned to the title screen: drop any session in progress.</summary>
        public void OnReturnedToTitle()
        {
            if (this.session != null && !this.sessionRecorded)
                this.RecordSession("abandoned");
            this.menu?.ReleaseKeyboard();
            this.menu = null;
            this.session = null;
            this.gateActive = false;
            this.gatePending = false;
        }

        /*********
        ** Console commands
        *********/
        /// <summary>Re-read the words folder and return the load summary (for <c>dictee_check</c>).</summary>
        /// <returns>The summary lines, including how many questions each generator would produce.</returns>
        public List<string> CheckWords()
        {
            WordListLoadResult load = this.source.Load(Today); // logs its own summary at Info level
            var lines = new List<string>();
            if (load.Current != null)
            {
                WeekList filtered = load.Current.FilterTiers(this.config().Tiers);
                foreach (IQuestionGenerator generator in this.EnabledGenerators())
                    lines.Add($"Questions available — {generator.Type}: {generator.Generate(filtered).Count}");
                ProgressState s = this.State;
                lines.Add($"Gate: mode={this.config().GateMode}, last opened {s.LastGateOpenDate ?? "never"}, streak {s.Streak} (best {s.BestStreak}), sessions completed {s.SessionsCompleted}.");
            }
            return lines;
        }

        /// <summary>Start a practice session now (for <c>dictee_start</c>).</summary>
        /// <param name="gated">Whether the session blocks the game like the daily gate.</param>
        /// <returns>A message describing what happened.</returns>
        public string StartFromConsole(bool gated)
        {
            if (!Context.IsWorldReady)
                return "Load a save first.";
            if (this.menu != null)
                return "A practice session is already open.";
            if (!Context.IsPlayerFree)
                return "The player is busy (menu or event open); try again in a moment.";
            return this.StartSession(gated) ? "Practice session started." : "Could not start a session; see the errors above.";
        }

        /// <summary>Forget that today's practice was done (for <c>dictee_reset</c>).</summary>
        /// <returns>A message describing what happened.</returns>
        public string ResetToday()
        {
            this.State.LastGateOpenDate = null;
            this.State.LastInGameDayKey = null;
            this.State.LastRewardDate = null;
            this.store.SaveState(this.State);
            return "Today's gate was reset: practice will be required at the start of the next in-game day (or after reloading the save).";
        }

        /*********
        ** Private methods
        *********/
        /// <summary>The generators switched on in the config.</summary>
        /// <returns>The enabled generators.</returns>
        private IEnumerable<IQuestionGenerator> EnabledGenerators()
        {
            ModConfig cfg = this.config();
            return this.generators.Where(g =>
                (g.Type == QuestionType.Conjugation && cfg.EnableConjugation)
                || (g.Type == QuestionType.Plural && cfg.EnablePlural)
                || (g.Type == QuestionType.LookCoverWrite && cfg.EnableLookCoverWrite));
        }

        /// <summary>Build a session from the current word files and open the menu.</summary>
        /// <param name="gated">Whether the menu blocks the game until the session is done.</param>
        /// <returns>True if the menu was opened.</returns>
        private bool StartSession(bool gated)
        {
            ModConfig cfg = this.config();

            // The folder is re-read at the start of every session, so a new week's file needs no restart.
            WordListLoadResult load = this.source.Load(Today);
            if (load.Current == null)
            {
                this.monitor.Log("No usable word list; cannot start a practice session.", LogLevel.Error);
                return false;
            }

            List<IQuestionGenerator> enabled = this.EnabledGenerators().ToList();
            WeekList currentWeek = load.Current.FilterTiers(cfg.Tiers);
            List<Question> current = enabled.SelectMany(g => g.Generate(currentWeek)).ToList();
            var currentIds = new HashSet<string>(current.Select(q => q.Id));
            List<Question> review = load.Review
                .SelectMany(week => enabled.SelectMany(g => g.Generate(week.FilterTiers(cfg.Tiers))))
                .Where(q => !currentIds.Contains(q.Id))
                .GroupBy(q => q.Id).Select(g => g.First())
                .ToList();
            this.monitor.Log($"Question pool: {current.Count} from {load.Current.SourceName}, {review.Count} review from {load.Review.Count} older week(s).", LogLevel.Debug);

            if (current.Count == 0 && review.Count == 0)
            {
                this.monitor.Log($"The word list {load.Current.SourceName} produced no questions with the current settings (tiers/question types).", LogLevel.Error);
                return false;
            }

            IScheduler scheduler = this.schedulerFactory();
            IReadOnlyList<Question> plan = scheduler.PlanSession(current, review, this.State, cfg.QuestionsPerSession);
            if (plan.Count == 0)
            {
                this.monitor.Log("The scheduler returned an empty plan; cannot start a practice session.", LogLevel.Error);
                return false;
            }

            this.session = new PracticeSession(plan, cfg.QuestionsPerSession, this.grader, scheduler, this.State, this.logger);
            this.sessionGated = gated;
            this.sessionRecorded = false;
            this.sessionStarted = DateTime.Now;
            this.sessionWeekFile = load.Current.SourceName;
            this.menu = new PracticeMenu(this.session, gated, cfg.ShowSeconds, cfg.AccentButtons, this.State.Streak, this.monitor, this.OnSessionFinished, this.OnMenuFatalError);
            this.gateActive = gated;
            Game1.activeClickableMenu = this.menu;
            this.monitor.Log($"Practice session started ({(gated ? "daily gate" : "console")}): {cfg.QuestionsPerSession} correct answers needed, words from {this.sessionWeekFile}.", LogLevel.Info);
            return true;
        }

        /// <summary>Called by the menu when the last correct answer is given: open the gate, pay rewards, write the log.</summary>
        /// <returns>The lines for the summary screen.</returns>
        private List<string> OnSessionFinished()
        {
            var lines = new List<string>();
            PracticeSession? done = this.session;
            if (done == null)
                return lines;

            ModConfig cfg = this.config();
            DailyGate.MarkOpened(this.State, Today, InGameDayKey, completed: true);

            lines.Add($"{done.CorrectCount} bonne{(done.CorrectCount > 1 ? "s" : "")} réponse{(done.CorrectCount > 1 ? "s" : "")}, {done.MissCount} erreur{(done.MissCount > 1 ? "s" : "")}.");

            // One gold reward per real day, so extra practice is welcome but cannot be farmed.
            if (this.State.LastRewardDate != DailyGate.Format(Today))
            {
                int gold = cfg.RewardGold + (done.IsPerfect ? cfg.PerfectBonusGold : 0);
                if (gold > 0)
                {
                    try
                    {
                        Game1.player.Money += gold;
                        lines.Add(done.IsPerfect && cfg.PerfectBonusGold > 0
                            ? $"Récompense : {cfg.RewardGold} pièces d'or + {cfg.PerfectBonusGold} de bonus sans faute !"
                            : $"Récompense : {gold} pièces d'or.");
                        this.monitor.Log($"Reward: {gold}g (perfect={done.IsPerfect}).", LogLevel.Debug);
                    }
                    catch (Exception ex)
                    {
                        this.monitor.Log($"Could not give the gold reward: {ex.Message}", LogLevel.Error);
                    }
                }
                this.State.LastRewardDate = DailyGate.Format(Today);
            }
            else
            {
                lines.Add("Récompense déjà reçue aujourd'hui.");
            }

            lines.Add($"Série : {this.State.Streak} jour{(this.State.Streak > 1 ? "s" : "")} de suite.");

            List<string> missed = done.Attempts.Where(a => !a.IsRetype && a.Verdict != Verdict.Correct.ToString()).Select(a => a.Expected).Distinct().Take(6).ToList();
            if (missed.Count > 0)
                lines.Add("À revoir : " + string.Join(", ", missed) + ".");

            this.store.SaveState(this.State);
            this.RecordSession("completed");
            this.gateActive = false; // the game may continue as soon as the summary is dismissed
            this.monitor.Log($"Practice completed: {done.CorrectCount} correct, {done.MissCount} miss(es), streak {this.State.Streak}. Gate open for {DailyGate.Format(Today)}.", LogLevel.Info);
            return lines;
        }

        /// <summary>Called by the menu after repeated errors: never leave the player locked behind a broken menu.</summary>
        /// <param name="error">The last error.</param>
        private void OnMenuFatalError(Exception error)
        {
            this.monitor.Log($"The practice menu failed repeatedly and was closed so the game can continue. Last error: {error.Message}", LogLevel.Error);
            this.RecordSession("abandoned");
            this.ReleaseGate();
        }

        /// <summary>Close the menu and stop blocking the game.</summary>
        private void ReleaseGate()
        {
            this.gateActive = false;
            this.gatePending = false;
            PracticeMenu? open = this.menu;
            this.menu = null;
            this.session = null;
            if (open == null)
                return;

            open.ForceClose = true;
            open.ReleaseKeyboard();
            if (Game1.activeClickableMenu == open)
                Game1.exitActiveMenu();
        }

        /// <summary>Write the current session to the parent log and save the Leitner state.</summary>
        /// <param name="outcome">"completed", "bypassed" or "abandoned".</param>
        private void RecordSession(string outcome)
        {
            PracticeSession? current = this.session;
            if (current == null || this.sessionRecorded)
                return;
            this.sessionRecorded = true;

            this.store.SaveState(this.State); // keeps the misses even when the session was not finished
            this.store.AppendSession(new SessionRecord
            {
                Date = DailyGate.Format(Today),
                StartedAt = this.sessionStarted.ToString("s"),
                FinishedAt = DateTime.Now.ToString("s"),
                Outcome = outcome + (this.sessionGated ? "" : " (extra practice)"),
                WeekFile = this.sessionWeekFile,
                Target = current.Target,
                CorrectCount = current.CorrectCount,
                MissCount = current.MissCount,
                Streak = this.State.Streak,
                Attempts = current.Attempts.ToList()
            });
            this.monitor.Log($"Session recorded in progress.json / progress.log as \"{outcome}\".", LogLevel.Debug);
        }

        /// <summary>Show a HUD message, ignoring failures.</summary>
        /// <param name="text">The message.</param>
        private void TryHud(string text)
        {
            try
            {
                Game1.addHUDMessage(new HUDMessage(text, HUDMessage.newQuest_type));
            }
            catch (Exception ex)
            {
                this.monitor.Log($"Could not show HUD message: {ex.Message}", LogLevel.Trace);
            }
        }
    }
}
