namespace DicteeValley.Core.Logging
{
    /// <summary>Minimal logging abstraction so the pure quiz logic can log without referencing SMAPI.</summary>
    public interface IDicteeLogger
    {
        /// <summary>Log very detailed flow information (hidden from players, written to the SMAPI log file).</summary>
        /// <param name="message">The message to log.</param>
        void Trace(string message);

        /// <summary>Log troubleshooting information (question asked, answer given, grading decision...).</summary>
        /// <param name="message">The message to log.</param>
        void Debug(string message);

        /// <summary>Log information the parent may want to see in the console (e.g. the load summary).</summary>
        /// <param name="message">The message to log.</param>
        void Info(string message);

        /// <summary>Log a recoverable problem (e.g. a skipped line in a word file).</summary>
        /// <param name="message">The message to log.</param>
        void Warn(string message);

        /// <summary>Log a serious problem (e.g. an unreadable word file). The game must keep running.</summary>
        /// <param name="message">The message to log.</param>
        void Error(string message);
    }

    /// <summary>A logger which discards everything. Used as a safe default and in tests.</summary>
    public sealed class NullDicteeLogger : IDicteeLogger
    {
        /// <summary>A shared instance.</summary>
        public static readonly NullDicteeLogger Instance = new NullDicteeLogger();

        /// <inheritdoc />
        public void Trace(string message) { }

        /// <inheritdoc />
        public void Debug(string message) { }

        /// <inheritdoc />
        public void Info(string message) { }

        /// <inheritdoc />
        public void Warn(string message) { }

        /// <inheritdoc />
        public void Error(string message) { }
    }
}
