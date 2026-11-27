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
    /// <summary>Connects the pure quiz logic to the game: the daily gate, Pierre's missions, the practice menu, rewards and the parent log.</summary>
    /// <remarks>Depends only on the core interfaces (<see cref="IWordListSource"/>, <see cref="IQuestionGenerator"/>,
    /// <see cref="IGrader"/>, <see cref="IScheduler"/>, <see cref="IProgressStore"/>), so any of them can be swapped.</remarks>
    internal sealed class PracticeController
    {
        /// <summary>Why a session was started.</summary>
        private enum SessionKind
        {
            /// <summary>The daily gate: blocks the game until finished.</summary>
            Gate,

            /// <summary>Extra practice from the console: can be left with Escape, no special reward.</summary>
            Extra,

            /// <summary>One of Pierre's missions: can be left with Escape, big reward when completed.</summary>
            Mission
        }

        /// <summary>The location name of Pierre's shop.</summary>
        private const string PierreShop = "SeedShop";

        /// <summary>The ways Pierre asks for help (the game's dialogue font has no œ, so these avoid it).</summary>
        private static readonly string[] MissionPitches =
        {
            "Pierre : « J'ai perdu toutes mes étiquettes ! Peux-tu m'aider à les réécrire sans fautes ? »",
            "Pierre : « Un client exigeant veut une commande écrite parfaitement. Tu veux bien t'en occuper ? »",
            "Pierre : « Mon catalogue est plein d'erreurs... J'ai besoin de quelqu'un qui écrit bien ! »",
            "Pierre : « Mission spéciale du magasin ! Quelques mots à écrire, et une belle récompense. »"
        };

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

        /// <summary>Random source for mission flavour and rewards.</summary>
        private readonly Random random = new Random();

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

        /// <summary>Whether Pierre should offer a mission as soon as the player is free.</summary>
        private bool missionOfferPending;

        /// <summary>Whether an accepted mission should start as soon as the player is free.</summary>
        private bool missionStartPending;

        /// <summary>Why the current session was started.</summary>
        private SessionKind sessionKind;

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
        /// <remarks>Built from the farm's id, this player's id and the world date, so it also works for a farmhand
        /// in multiplayer (who has no save folder of their own) and is separate for each player on a farm.</remarks>
        private static string InGameDayKey => $"{Game1.uniqueIDForThisGame}:{Game1.player.UniqueMultiplayerID}:{Game1.Date.TotalDays}";

        /// <summary>The key of the current gate period: the in-game day or the real date, depending on the gate mode.</summary>
        private string RewardKey => this.config().GateMode == GateMode.InGameDay ? InGameDayKey : DailyGate.Format(Today);

        /*********
        ** Event entry points (called by ModEntry inside try/catch)
        *********/
        /// <summary>Decide at the start of an in-game day whether practice is required.</summary>
        public void OnDayStarted()
        {
            ModConfig cfg = this.config();
            this.missionOfferPending = false;
            this.missionStartPending = false;
            if (!cfg.Enabled)
            {
                this.monitor.Log("Gate check skipped: the mod is disabled in config.json.", LogLevel.Trace);
                return;
            }
            if (Context.IsMultiplayer && !cfg.EnableInMultiplayer)
            {
                this.monitor.Log("Gate check skipped: EnableInMultiplayer is off in config.json.", LogLevel.Debug);
                return;
            }
            if (Context.IsMultiplayer)
                this.monitor.Log("Multiplayer game: the quiz runs for this player only, and the in-game clock keeps running during it.", LogLevel.Debug);
            if (this.gateActive || this.gatePending)
                return;

            this.state = this.store.LoadState(); // re-read so a reset from another save or a hand edit is respected
            bool required = DailyGate.IsRequired(cfg.GateMode, Today, InGameDayKey, this.State);
            this.monitor.Log($"Gate check: mode={cfg.GateMode}, today={DailyGate.Format(Today)}, lastOpen={this.State.LastGateOpenDate ?? "never"}, inGameDay={InGameDayKey} → practice {(required ? "REQUIRED" : "not required")}.", LogLevel.Debug);
            this.gatePending = required;

            if (!required && this.MissionsLeft() > 0)
                this.TryHud("Pierre a une mission pour toi !");
        }

        /// <summary>The player entered a location: Pierre offers a mission in his shop.</summary>
        /// <param name="locationName">The name of the new location.</param>
        public void OnWarped(string? locationName)
        {
            this.missionOfferPending = false;
            if (locationName != PierreShop || this.menu != null || this.gateActive || this.gatePending || (Context.IsMultiplayer && !this.config().EnableInMultiplayer))
                return;
            int left = this.MissionsLeft();
            this.monitor.Log($"Entered Pierre's shop: {left} mission(s) left today.", LogLevel.Trace);
            this.missionOfferPending = left > 0;
        }

        /// <summary>Open or re-open menus when the player is free, and notice when a menu went away.</summary>
        public void OnUpdateTicked()
        {
            if (!Context.IsWorldReady)
                return;

            if (this.gatePending && Context.IsPlayerFree)
            {
                // Waiting for IsPlayerFree keeps the quiz from colliding with wake-up events or other menus.
                this.gatePending = false;
                if (!this.StartSession(SessionKind.Gate))
                    this.monitor.Log("Practice could not start, so the game is not blocked today. Run dictee_check for details.", LogLevel.Error);
                return;
            }

            if (this.missionStartPending && Context.IsPlayerFree)
            {
                this.missionStartPending = false;
                if (!this.StartSession(SessionKind.Mission))
                    this.monitor.Log("The mission could not start. Run dictee_check for details.", LogLevel.Error);
                return;
            }

            if (this.missionOfferPending && this.menu == null && Context.IsPlayerFree && Game1.currentLocation?.Name == PierreShop)
            {
                this.missionOfferPending = false;
                this.OfferMission();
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
            this.missionOfferPending = false;
            this.missionStartPending = false;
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
                lines.Add($"Gate: mode={this.config().GateMode}, last opened {s.LastGateOpenDate ?? "never"}, streak {s.Streak} (best {s.BestStreak}), sessions completed {s.SessionsCompleted}, Pierre missions completed {s.MissionsCompleted}.");
            }
            return lines;
        }

        /// <summary>Start a practice session now (for <c>dictee_start</c>).</summary>
        /// <param name="gated">Whether the session blocks the game like the daily gate.</param>
        /// <returns>A message describing what happened.</returns>
        public string StartFromConsole(bool gated)
        {
            return this.StartFromConsole(gated ? SessionKind.Gate : SessionKind.Extra);
        }

        /// <summary>Start one of Pierre's missions now, ignoring the daily limit (for <c>dictee_mission</c>).</summary>
        /// <returns>A message describing what happened.</returns>
        public string StartMissionFromConsole()
        {
            return this.StartFromConsole(SessionKind.Mission);
        }

        /// <summary>Forget that today's practice was done (for <c>dictee_reset</c>).</summary>
        /// <returns>A message describing what happened.</returns>
        public string ResetToday()
        {
            this.State.LastGateOpenDate = null;
            this.State.LastInGameDayKey = null;
            this.State.LastRewardKey = null;
            this.State.MissionDayKey = null;
            this.State.MissionsDoneThatDay = 0;
            this.store.SaveState(this.State);
            return "Today's gate and missions were reset: practice will be required at the start of the next in-game day (or after reloading the save).";
        }

        /*********
        ** Private methods
        *********/
        /// <summary>Start a session from a console command, with the usual sanity checks.</summary>
        /// <param name="kind">The kind of session.</param>
        /// <returns>A message describing what happened.</returns>
        private string StartFromConsole(SessionKind kind)
        {
            if (!Context.IsWorldReady)
                return "Load a save first.";
            if (this.menu != null)
                return "A practice session is already open.";
            if (!Context.IsPlayerFree)
                return "The player is busy (menu or event open); try again in a moment.";
            return this.StartSession(kind) ? $"{kind} session started." : "Could not start a session; see the errors above.";
        }

        /// <summary>How many Pierre missions can still be done today (0 when missions are switched off).</summary>
        /// <returns>The number of missions left.</returns>
        private int MissionsLeft()
        {
            ModConfig cfg = this.config();
            if (!cfg.Enabled || !cfg.EnableMissions || !Context.IsWorldReady)
                return 0;
            return MissionRules.Remaining(this.State, InGameDayKey, cfg.MissionsPerDay);
        }

        /// <summary>Show Pierre's offer as a yes/no question.</summary>
        private void OfferMission()
        {
            ModConfig cfg = this.config();
            string pitch = MissionPitches[this.random.Next(MissionPitches.Length)];
            string text = $"{pitch}^^Mission : {cfg.MissionQuestions} bonnes réponses. Récompense : {cfg.MissionGold} pièces d'or et un cadeau !";
            var answers = new[] { new Response("oui", "Oui, j'accepte !"), new Response("non", "Plus tard") };
            this.monitor.Log("Pierre offers a mission.", LogLevel.Debug);
            Game1.currentLocation.createQuestionDialogue(text, answers, (_, answer) =>
            {
                try
                {
                    this.monitor.Log($"Mission offer answered: {answer}.", LogLevel.Debug);
                    // The dialogue box is still closing here, so the menu opens on a later tick.
                    this.missionStartPending = answer == "oui";
                }
                catch (Exception ex)
                {
                    this.monitor.Log($"Error handling the mission answer: {ex}", LogLevel.Error);
                }
            });
        }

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
        /// <param name="kind">Why the session is being started.</param>
        /// <returns>True if the menu was opened.</returns>
        private bool StartSession(SessionKind kind)
        {
            ModConfig cfg = this.config();
            int target = kind == SessionKind.Mission ? cfg.MissionQuestions : cfg.QuestionsPerSession;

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
            IReadOnlyList<Question> plan = scheduler.PlanSession(current, review, this.State, target);
            if (plan.Count == 0)
            {
                this.monitor.Log("The scheduler returned an empty plan; cannot start a practice session.", LogLevel.Error);
                return false;
            }

            this.session = new PracticeSession(plan, target, this.grader, scheduler, this.State, this.logger);
            this.sessionKind = kind;
            this.sessionRecorded = false;
            this.sessionStarted = DateTime.Now;
            this.sessionWeekFile = load.Current.SourceName;
            bool gated = kind == SessionKind.Gate;
            string title = kind == SessionKind.Mission ? "Mission de Pierre" : "Dictée";
            this.menu = new PracticeMenu(this.session, gated, cfg.ShowSeconds, cfg.AccentButtons, this.State.Streak, this.monitor, this.OnSessionFinished, this.OnMenuFatalError, title);
            this.gateActive = gated;
            Game1.activeClickableMenu = this.menu;
            this.monitor.Log($"Practice session started ({(kind == SessionKind.Gate ? "daily gate" : kind == SessionKind.Mission ? "Pierre mission" : "console")}): {target} correct answers needed, words from {this.sessionWeekFile}.", LogLevel.Info);
            return true;
        }

        /// <summary>Called by the menu when the last correct answer is given: pay rewards and write the log.</summary>
        /// <returns>The lines for the summary screen.</returns>
        private List<string> OnSessionFinished()
        {
            var lines = new List<string>();
            PracticeSession? done = this.session;
            if (done == null)
                return lines;

            lines.Add($"{done.CorrectCount} bonne{(done.CorrectCount > 1 ? "s" : "")} réponse{(done.CorrectCount > 1 ? "s" : "")}, {done.MissCount} erreur{(done.MissCount > 1 ? "s" : "")}.");
            if (this.sessionKind == SessionKind.Mission)
                this.FinishMission(done, lines);
            else
                this.FinishPractice(done, lines);

            List<string> missed = done.Attempts.Where(a => !a.IsRetype && a.Verdict != Verdict.Correct.ToString()).Select(a => a.Expected).Distinct().Take(6).ToList();
            if (missed.Count > 0)
                lines.Add("À revoir : " + string.Join(", ", missed) + ".");

            this.store.SaveState(this.State);
            this.RecordSession("completed");
            this.gateActive = false; // the game may continue as soon as the summary is dismissed
            return lines;
        }

        /// <summary>Finish a daily-gate or extra-practice session: open the gate and pay the daily reward once.</summary>
        /// <param name="done">The finished session.</param>
        /// <param name="lines">The summary lines to add to.</param>
        private void FinishPractice(PracticeSession done, List<string> lines)
        {
            ModConfig cfg = this.config();
            DailyGate.MarkOpened(this.State, Today, InGameDayKey, completed: true);

            // One gold reward per gate period, so extra practice is welcome but cannot be farmed.
            string rewardKey = this.RewardKey;
            if (this.State.LastRewardKey != rewardKey)
            {
                int gold = cfg.RewardGold + (done.IsPerfect ? cfg.PerfectBonusGold : 0);
                if (gold > 0 && this.TryGiveGold(gold))
                {
                    lines.Add(done.IsPerfect && cfg.PerfectBonusGold > 0
                        ? $"Récompense : {cfg.RewardGold} pièces d'or + {cfg.PerfectBonusGold} de bonus sans faute !"
                        : $"Récompense : {gold} pièces d'or.");
                }
                this.State.LastRewardKey = rewardKey;
            }
            else
            {
                lines.Add("Récompense déjà reçue aujourd'hui.");
            }

            lines.Add($"Série : {this.State.Streak} jour{(this.State.Streak > 1 ? "s" : "")} de suite.");
            if (this.MissionsLeft() > 0)
                lines.Add("Passe voir Pierre : il a une mission pour toi !");
            this.monitor.Log($"Practice completed: {done.CorrectCount} correct, {done.MissCount} miss(es), streak {this.State.Streak}. Gate open for {this.RewardKey}.", LogLevel.Info);
        }

        /// <summary>Finish one of Pierre's missions: gold, a gift, a bonus gift for a perfect run, and friendship.</summary>
        /// <param name="done">The finished session.</param>
        /// <param name="lines">The summary lines to add to.</param>
        private void FinishMission(PracticeSession done, List<string> lines)
        {
            ModConfig cfg = this.config();
            MissionRules.MarkCompleted(this.State, InGameDayKey);
            lines.Add("Mission accomplie ! Pierre est ravi.");

            if (cfg.MissionGold > 0 && this.TryGiveGold(cfg.MissionGold))
                lines.Add($"Récompense : {cfg.MissionGold} pièces d'or.");

            string? gift = this.TryGiveItem(cfg.MissionItems);
            if (gift != null)
                lines.Add($"Cadeau : {gift}.");
            if (done.IsPerfect)
            {
                string? bonus = this.TryGiveItem(cfg.MissionPerfectItems);
                if (bonus != null)
                    lines.Add($"Bonus sans faute : {bonus} !");
            }

            try
            {
                NPC? pierre = Game1.getCharacterFromName("Pierre");
                // Friendship only exists once she has met Pierre in this save.
                if (pierre != null && cfg.MissionFriendship > 0 && Game1.player.friendshipData.ContainsKey("Pierre"))
                {
                    Game1.player.changeFriendship(cfg.MissionFriendship, pierre);
                    lines.Add("Pierre t'apprécie encore plus.");
                }
            }
            catch (Exception ex)
            {
                this.monitor.Log($"Could not change friendship with Pierre: {ex.Message}", LogLevel.Warn);
            }
            this.monitor.Log($"Pierre mission completed: {done.CorrectCount} correct, {done.MissCount} miss(es), perfect={done.IsPerfect}. Missions completed in total: {this.State.MissionsCompleted}.", LogLevel.Info);
        }

        /// <summary>Give the player gold. Never throws.</summary>
        /// <param name="gold">The amount.</param>
        /// <returns>True if the gold was given.</returns>
        private bool TryGiveGold(int gold)
        {
            try
            {
                Game1.player.Money += gold;
                this.monitor.Log($"Reward: {gold}g.", LogLevel.Debug);
                return true;
            }
            catch (Exception ex)
            {
                this.monitor.Log($"Could not give the gold reward: {ex.Message}", LogLevel.Error);
                return false;
            }
        }

        /// <summary>Give the player one random item from a list of "item id:count" entries. Never throws.</summary>
        /// <param name="pool">The entries to choose from.</param>
        /// <returns>A description such as "5 × Quality Fertilizer", or null if nothing could be given.</returns>
        private string? TryGiveItem(List<string> pool)
        {
            // Try the entries in random order, so one bad id in config.json does not cost her the gift.
            foreach (string entry in pool.OrderBy(_ => this.random.Next()))
            {
                try
                {
                    string[] parts = entry.Split(':');
                    string id = parts[0].Trim();
                    int count = parts.Length > 1 && int.TryParse(parts[1], out int parsed) ? Math.Max(1, parsed) : 1;
                    if (ItemRegistry.GetData(id) == null)
                    {
                        this.monitor.Log($"config.json: reward item \"{entry}\" is not a known item id; skipped.", LogLevel.Warn);
                        continue;
                    }
                    Item item = ItemRegistry.Create(id, count);
                    string description = count > 1 ? $"{count} × {item.DisplayName}" : item.DisplayName;
                    Game1.player.addItemByMenuIfNecessary(item);
                    this.monitor.Log($"Reward item: {description} ({id}).", LogLevel.Debug);
                    return description;
                }
                catch (Exception ex)
                {
                    this.monitor.Log($"Could not give reward item \"{entry}\": {ex.Message}", LogLevel.Warn);
                }
            }
            return null;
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

            string kind = this.sessionKind == SessionKind.Mission ? " (Pierre mission)" : this.sessionKind == SessionKind.Extra ? " (extra practice)" : "";
            this.store.SaveState(this.State); // keeps the misses even when the session was not finished
            this.store.AppendSession(new SessionRecord
            {
                Date = DailyGate.Format(Today),
                StartedAt = this.sessionStarted.ToString("s"),
                FinishedAt = DateTime.Now.ToString("s"),
                Outcome = outcome + kind,
                WeekFile = this.sessionWeekFile,
                Target = current.Target,
                CorrectCount = current.CorrectCount,
                MissCount = current.MissCount,
                Streak = this.State.Streak,
                Attempts = current.Attempts.ToList()
            });
            this.monitor.Log($"Session recorded in progress.json / progress.log as \"{outcome}{kind}\".", LogLevel.Debug);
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
