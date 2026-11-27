using System;
using System.Collections.Generic;
using System.IO;
using DicteeValley.Core.Conjugation;
using DicteeValley.Core.Grading;
using DicteeValley.Core.Language;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Questions;
using DicteeValley.Core.Scheduling;
using DicteeValley.Core.Sources;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace DicteeValley
{
    /// <summary>The mod entry point: loads config and data, wires the pieces together, and registers events and commands.</summary>
    public sealed class ModEntry : Mod
    {
        /// <summary>The mod settings.</summary>
        private ModConfig config = new ModConfig();

        /// <summary>The gate/menu controller; null if start-up failed.</summary>
        private PracticeController? controller;

        /// <inheritdoc />
        public override void Entry(IModHelper helper)
        {
            try
            {
                this.config = this.LoadConfig();
                var logger = new SmapiLogger(this.Monitor);

                LanguagePack language = this.LoadLanguage(logger);
                ConjugationTable conjugations = this.LoadConjugations(logger, language);
                string wordsDir = this.EnsureWordsFolder(language);

                // Each part sits behind an interface; swapping one means changing only these lines.
                IWordListSource source = new TextFileWordListSource(wordsDir, () => this.config.DefaultTense, conjugations, logger, language);
                var generators = new List<IQuestionGenerator>
                {
                    new ConjugationQuestionGenerator(conjugations, logger, language),
                    new PluralQuestionGenerator(logger, language),
                    new LookCoverWriteQuestionGenerator(logger, language)
                };
                IGrader grader = new LanguageGrader(logger, language);
                IScheduler MakeScheduler() => new LeitnerScheduler(new Random(), this.config.ReviewShare, logger);
                var store = new SmapiProgressStore(helper, logger);

                this.controller = new PracticeController(this.Monitor, () => this.config, source, generators, grader, MakeScheduler, store, logger, language);

                helper.Events.GameLoop.GameLaunched += this.OnGameLaunched;
                helper.Events.GameLoop.DayStarted += this.OnDayStarted;
                helper.Events.GameLoop.UpdateTicked += this.OnUpdateTicked;
                helper.Events.GameLoop.ReturnedToTitle += this.OnReturnedToTitle;
                helper.Events.Input.ButtonsChanged += this.OnButtonsChanged;
                helper.Events.Player.Warped += (_, e) => this.Safely("Warped", () =>
                {
                    if (e.IsLocalPlayer)
                        this.controller?.OnWarped(e.NewLocation?.Name);
                });
                helper.ConsoleCommands.Add("dictee_mission", "Start one of Pierre's dictée missions now (ignores the daily limit).", (_, _) => this.Safely("dictee_mission", () => this.Monitor.Log(this.controller?.StartMissionFromConsole() ?? "The mod did not start correctly.", LogLevel.Info)));

                helper.ConsoleCommands.Add("dictee_check", "Re-read the words folder and print what was found (file used, counts, skipped lines).", this.CommandCheck);
                helper.ConsoleCommands.Add("dictee_start", "Start a practice session now. Usage: dictee_start [gate] — add 'gate' to make it unskippable like the daily one.", this.CommandStart);
                helper.ConsoleCommands.Add("dictee_reset", "Forget that today's practice was done, so the daily gate triggers again.", this.CommandReset);

                helper.ConsoleCommands.Add("dictee_bypass", "Parent escape hatch: close the practice menu now (same as the ParentBypassKey). It is logged as bypassed.", this.CommandBypass);

                this.Monitor.Log($"Dictée Valley loaded. Language={language.Code} ({language.Name}), Enabled={this.config.Enabled}, gate={this.config.GateMode}, {this.config.QuestionsPerSession} questions, tiers=[{string.Join(",", this.config.Tiers)}], bypass key={this.config.ParentBypassKey}. Words folder: {wordsDir}", LogLevel.Info);
            }
            catch (Exception ex)
            {
                // Whatever happens here, the game itself must still start.
                this.Monitor.Log($"Dictée Valley failed to start and is inactive for this run: {ex}", LogLevel.Error);
            }
        }

        /*********
        ** Start-up helpers
        *********/
        /// <summary>Read <c>config.json</c>, falling back to defaults if it is malformed.</summary>
        /// <returns>The config, with out-of-range values corrected.</returns>
        private ModConfig LoadConfig()
        {
            ModConfig loaded;
            try
            {
                loaded = this.Helper.ReadConfig<ModConfig>();
                this.Monitor.Log("config.json loaded.", LogLevel.Trace);
            }
            catch (Exception ex)
            {
                this.Monitor.Log($"config.json could not be read ({ex.Message}); using default settings. Delete the file to regenerate it.", LogLevel.Error);
                loaded = new ModConfig();
            }

            foreach (string fix in loaded.Sanitize())
                this.Monitor.Log("config.json: " + fix, LogLevel.Warn);
            return loaded;
        }

        /// <summary>Work out which language is being practised: French is built in, others come from <c>languages/&lt;code&gt;.json</c>.</summary>
        /// <param name="logger">Where to log.</param>
        /// <returns>The language pack; French if the configured one cannot be loaded.</returns>
        private LanguagePack LoadLanguage(IDicteeLogger logger)
        {
            string code = this.config.Language.Trim();
            string path = Path.Combine(this.Helper.DirectoryPath, "languages", code + ".json");
            try
            {
                if (!File.Exists(path))
                {
                    if (!code.Equals("fr", StringComparison.OrdinalIgnoreCase))
                        this.Monitor.Log($"config.json asks for language \"{code}\" but {path} does not exist; using French.", LogLevel.Error);
                    return LanguagePack.Default;
                }

                LanguagePack? pack = LanguagePack.Load(File.ReadAllText(path), logger);
                if (pack == null)
                {
                    this.Monitor.Log($"The language file {path} could not be used; using French.", LogLevel.Error);
                    return LanguagePack.Default;
                }
                if (string.IsNullOrWhiteSpace(pack.Code))
                    pack.Code = code;
                this.Monitor.Log($"Language file loaded: {path} ({pack.Name}, {pack.Tenses.Count} tense(s), {pack.Strings.Count} text(s)).", LogLevel.Debug);
                return pack;
            }
            catch (Exception ex)
            {
                this.Monitor.Log($"Could not read the language file {path} ({ex.Message}); using French.", LogLevel.Error);
                return LanguagePack.Default;
            }
        }

        /// <summary>Read the language's conjugation file from <c>assets</c>.</summary>
        /// <param name="logger">Where to log.</param>
        /// <param name="language">The language being practised.</param>
        /// <returns>The table (empty if the file is missing or malformed; conjugation questions are then skipped).</returns>
        private ConjugationTable LoadConjugations(IDicteeLogger logger, LanguagePack language)
        {
            string path = Path.Combine(this.Helper.DirectoryPath, "assets", language.ConjugationsFile);
            try
            {
                ConjugationTable table = ConjugationTable.Parse(File.ReadAllText(path), logger, language);
                this.Monitor.Log($"Loaded {table.Count} verb/tense conjugation(s) from {path}.", LogLevel.Debug);
                return table;
            }
            catch (Exception ex)
            {
                this.Monitor.Log($"Could not read {path} ({ex.Message}); conjugation questions are disabled.", LogLevel.Error);
                return ConjugationTable.Parse("{}", logger, language);
            }
        }

        /// <summary>Make sure the words folder exists: <c>words</c> for French, <c>words/&lt;code&gt;</c> for any other language.</summary>
        /// <param name="language">The language being practised.</param>
        /// <returns>The folder path.</returns>
        private string EnsureWordsFolder(LanguagePack language)
        {
            string path = Path.Combine(this.Helper.DirectoryPath, "words");
            if (!language.Code.Equals("fr", StringComparison.OrdinalIgnoreCase))
                path = Path.Combine(path, language.Code);
            try
            {
                if (!Directory.Exists(path))
                {
                    Directory.CreateDirectory(path);
                    this.Monitor.Log($"Created the words folder: {path}. Drop the weekly .txt files there.", LogLevel.Warn);
                }
            }
            catch (Exception ex)
            {
                this.Monitor.Log($"Could not create the words folder {path}: {ex.Message}", LogLevel.Error);
            }
            return path;
        }

        /// <summary>Run an event handler or command so that an exception is logged instead of reaching the game.</summary>
        /// <param name="what">A description for the log.</param>
        /// <param name="action">The code to run.</param>
        private void Safely(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                this.Monitor.Log($"Error in {what}: {ex}", LogLevel.Error);
            }
        }

        /*********
        ** Event handlers
        *********/
        /// <summary>After the game launches: print the word-list summary so the parent can see it in the console.</summary>
        /// <param name="sender">The event sender.</param>
        /// <param name="e">The event data.</param>
        private void OnGameLaunched(object? sender, GameLaunchedEventArgs e)
        {
            this.Safely("GameLaunched", () => this.controller?.CheckWords());
        }

        /// <summary>At the start of each in-game day (including right after loading a save): check the gate.</summary>
        /// <param name="sender">The event sender.</param>
        /// <param name="e">The event data.</param>
        private void OnDayStarted(object? sender, DayStartedEventArgs e)
        {
            this.Safely("DayStarted", () => this.controller?.OnDayStarted());
        }

        /// <summary>Every tick: open or re-open the gated menu when appropriate.</summary>
        /// <param name="sender">The event sender.</param>
        /// <param name="e">The event data.</param>
        private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
        {
            this.Safely("UpdateTicked", () => this.controller?.OnUpdateTicked());
        }

        /// <summary>When the player returns to the title screen: drop any session in progress.</summary>
        /// <param name="sender">The event sender.</param>
        /// <param name="e">The event data.</param>
        private void OnReturnedToTitle(object? sender, ReturnedToTitleEventArgs e)
        {
            this.Safely("ReturnedToTitle", () => this.controller?.OnReturnedToTitle());
        }

        /// <summary>When buttons change: watch for the parent bypass combination.</summary>
        /// <param name="sender">The event sender.</param>
        /// <param name="e">The event data.</param>
        private void OnButtonsChanged(object? sender, ButtonsChangedEventArgs e)
        {
            this.Safely("ButtonsChanged", () =>
            {
                if (this.config.ParentBypassKey.JustPressed())
                    this.controller?.OnBypassPressed();
            });
        }

        /*********
        ** Console commands
        *********/
        /// <summary>Handle <c>dictee_check</c>.</summary>
        /// <param name="command">The command name.</param>
        /// <param name="args">The arguments.</param>
        private void CommandCheck(string command, string[] args)
        {
            this.Safely("dictee_check", () =>
            {
                if (this.controller == null)
                {
                    this.Monitor.Log("The mod did not start correctly; see the errors at launch.", LogLevel.Error);
                    return;
                }
                // The load summary itself is logged by the word source; these are the extra lines.
                foreach (string line in this.controller.CheckWords())
                    this.Monitor.Log(line, LogLevel.Info);
            });
        }

        /// <summary>Handle <c>dictee_start</c>.</summary>
        /// <param name="command">The command name.</param>
        /// <param name="args">The arguments.</param>
        private void CommandStart(string command, string[] args)
        {
            this.Safely("dictee_start", () =>
            {
                bool gated = args.Length > 0 && args[0].Equals("gate", StringComparison.OrdinalIgnoreCase);
                this.Monitor.Log(this.controller?.StartFromConsole(gated) ?? "The mod did not start correctly.", LogLevel.Info);
            });
        }

        /// <summary>Handle <c>dictee_bypass</c>.</summary>
        /// <param name="command">The command name.</param>
        /// <param name="args">The arguments.</param>
        private void CommandBypass(string command, string[] args)
        {
            this.Safely("dictee_bypass", () =>
            {
                this.controller?.OnBypassPressed();
                this.Monitor.Log("Bypass requested from the console.", LogLevel.Info);
            });
        }

        /// <summary>Handle <c>dictee_reset</c>.</summary>
        /// <param name="command">The command name.</param>
        /// <param name="args">The arguments.</param>
        private void CommandReset(string command, string[] args)
        {
            this.Safely("dictee_reset", () => this.Monitor.Log(this.controller?.ResetToday() ?? "The mod did not start correctly.", LogLevel.Info));
        }
    }
}
