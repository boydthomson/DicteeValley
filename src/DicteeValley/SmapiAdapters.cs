using System;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Progress;
using StardewModdingAPI;

namespace DicteeValley
{
    /// <summary>Sends the core library's log messages to the SMAPI console and log file.</summary>
    internal sealed class SmapiLogger : IDicteeLogger
    {
        /// <summary>The SMAPI monitor.</summary>
        private readonly IMonitor monitor;

        /// <summary>Construct an instance.</summary>
        /// <param name="monitor">The SMAPI monitor to write to.</param>
        public SmapiLogger(IMonitor monitor)
        {
            this.monitor = monitor;
        }

        /// <inheritdoc />
        public void Trace(string message) => this.monitor.Log(message, LogLevel.Trace);

        /// <inheritdoc />
        public void Debug(string message) => this.monitor.Log(message, LogLevel.Debug);

        /// <inheritdoc />
        public void Info(string message) => this.monitor.Log(message, LogLevel.Info);

        /// <inheritdoc />
        public void Warn(string message) => this.monitor.Log(message, LogLevel.Warn);

        /// <inheritdoc />
        public void Error(string message) => this.monitor.Log(message, LogLevel.Error);
    }

    /// <summary>Stores progress in SMAPI global data (shared by all saves) and the parent log in the mod folder.</summary>
    internal sealed class SmapiProgressStore : IProgressStore
    {
        /// <summary>The global data key.</summary>
        private const string DataKey = "progress";

        /// <summary>The SMAPI helper.</summary>
        private readonly IModHelper helper;

        /// <summary>Where to log.</summary>
        private readonly IDicteeLogger logger;

        /// <summary>Writes progress.json and progress.log.</summary>
        private readonly ProgressLogFiles logFiles;

        /// <summary>Construct an instance.</summary>
        /// <param name="helper">The SMAPI helper.</param>
        /// <param name="logger">Where to log.</param>
        public SmapiProgressStore(IModHelper helper, IDicteeLogger logger)
        {
            this.helper = helper;
            this.logger = logger;
            this.logFiles = new ProgressLogFiles(helper.DirectoryPath, logger);
        }

        /// <inheritdoc />
        public ProgressState LoadState()
        {
            try
            {
                ProgressState? state = this.helper.Data.ReadGlobalData<ProgressState>(DataKey);
                if (state == null)
                {
                    this.logger.Debug("No saved progress yet; starting fresh.");
                    return new ProgressState();
                }
                // Guard against nulls from a hand-edited or older file.
                state.Boxes ??= new System.Collections.Generic.Dictionary<string, int>();
                state.MissCounts ??= new System.Collections.Generic.Dictionary<string, int>();
                this.logger.Debug($"Progress loaded: last gate open {state.LastGateOpenDate ?? "never"}, streak {state.Streak}, {state.Boxes.Count} item(s) tracked.");
                return state;
            }
            catch (Exception ex)
            {
                this.logger.Error($"Could not read saved progress ({ex.Message}); starting fresh. Today's practice will be asked again.");
                return new ProgressState();
            }
        }

        /// <inheritdoc />
        public void SaveState(ProgressState state)
        {
            try
            {
                this.helper.Data.WriteGlobalData(DataKey, state);
                this.logger.Trace("Progress saved to global data.");
            }
            catch (Exception ex)
            {
                this.logger.Error($"Could not save progress: {ex.Message}");
            }
        }

        /// <inheritdoc />
        public void AppendSession(SessionRecord session)
        {
            this.logFiles.Append(session); // never throws
        }
    }
}
