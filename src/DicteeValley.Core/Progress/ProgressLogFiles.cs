using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DicteeValley.Core.Logging;

namespace DicteeValley.Core.Progress
{
    /// <summary>Writes the parent log: <c>progress.json</c> (machine-readable) and <c>progress.log</c> (readable).</summary>
    public sealed class ProgressLogFiles
    {
        /// <summary>The folder the two files live in.</summary>
        private readonly string directory;

        /// <summary>Where to log problems.</summary>
        private readonly IDicteeLogger logger;

        /// <summary>JSON settings: indented, and accents written as-is rather than \u escapes.</summary>
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        /// <summary>Construct an instance.</summary>
        /// <param name="directory">The folder to write to.</param>
        /// <param name="logger">Where to log problems.</param>
        public ProgressLogFiles(string directory, IDicteeLogger? logger = null)
        {
            this.directory = directory;
            this.logger = logger ?? NullDicteeLogger.Instance;
        }

        /// <summary>Append a session to both files. Never throws.</summary>
        /// <param name="session">The session to record.</param>
        public void Append(SessionRecord session)
        {
            this.AppendJson(session);
            this.AppendText(session);
        }

        /// <summary>Format a session as the readable lines written to <c>progress.log</c>.</summary>
        /// <param name="session">The session.</param>
        /// <returns>The text, ending with a newline.</returns>
        public static string FormatText(SessionRecord session)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{session.Date}  {session.Outcome.ToUpperInvariant()}  {session.CorrectCount}/{session.Target} correct, {session.MissCount} miss(es), streak {session.Streak}  [{session.WeekFile}]");
            List<AttemptRecord> firstTries = session.Attempts.Where(a => !a.IsRetype).ToList();
            sb.AppendLine("  asked: " + (firstTries.Count == 0 ? "(nothing)" : string.Join("; ", firstTries.Select(a => a.Prompt).Distinct())));
            foreach (AttemptRecord miss in firstTries.Where(a => a.Verdict != "Correct"))
                sb.AppendLine($"  MISS  {miss.Prompt}  typed \"{miss.Given}\"  expected \"{miss.Expected}\"  ({miss.Verdict})");
            return sb.ToString();
        }

        /// <summary>Append to <c>progress.json</c>, which holds a JSON array of sessions.</summary>
        /// <param name="session">The session to record.</param>
        private void AppendJson(SessionRecord session)
        {
            string path = Path.Combine(this.directory, "progress.json");
            try
            {
                var sessions = new List<SessionRecord>();
                if (File.Exists(path))
                {
                    try
                    {
                        sessions = JsonSerializer.Deserialize<List<SessionRecord>>(File.ReadAllText(path, Encoding.UTF8)) ?? new List<SessionRecord>();
                    }
                    catch (JsonException ex)
                    {
                        // Keep the damaged file for the parent rather than silently overwriting history.
                        string backup = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                        File.Move(path, backup);
                        this.logger.Warn($"progress.json was not valid JSON ({ex.Message}); moved it to {Path.GetFileName(backup)} and started a new one.");
                    }
                }
                sessions.Add(session);
                File.WriteAllText(path, JsonSerializer.Serialize(sessions, JsonOptions), new UTF8Encoding(false));
                this.logger.Trace($"progress.json updated ({sessions.Count} session(s)).");
            }
            catch (Exception ex)
            {
                this.logger.Error($"Could not write {path}: {ex.Message}");
            }
        }

        /// <summary>Append to the readable <c>progress.log</c>.</summary>
        /// <param name="session">The session to record.</param>
        private void AppendText(SessionRecord session)
        {
            string path = Path.Combine(this.directory, "progress.log");
            try
            {
                File.AppendAllText(path, FormatText(session), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                this.logger.Error($"Could not write {path}: {ex.Message}");
            }
        }
    }
}
