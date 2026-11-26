using System;
using System.Collections.Generic;
using System.IO;
using DicteeValley.Core.Conjugation;
using DicteeValley.Core.Logging;

namespace DicteeValley.Core.Tests
{
    /// <summary>A logger which keeps everything, so tests can assert on warnings and errors.</summary>
    public sealed class ListLogger : IDicteeLogger
    {
        /// <summary>Every message, prefixed with its level.</summary>
        public List<string> Lines { get; } = new List<string>();

        /// <inheritdoc />
        public void Trace(string message) => this.Lines.Add("TRACE " + message);

        /// <inheritdoc />
        public void Debug(string message) => this.Lines.Add("DEBUG " + message);

        /// <inheritdoc />
        public void Info(string message) => this.Lines.Add("INFO " + message);

        /// <inheritdoc />
        public void Warn(string message) => this.Lines.Add("WARN " + message);

        /// <inheritdoc />
        public void Error(string message) => this.Lines.Add("ERROR " + message);

        /// <summary>Count the messages at a level.</summary>
        /// <param name="level">The level prefix, e.g. "ERROR".</param>
        /// <returns>The number of messages.</returns>
        public int Count(string level) => this.Lines.FindAll(l => l.StartsWith(level + " ", StringComparison.Ordinal)).Count;
    }

    /// <summary>Access to the shipped seed files.</summary>
    public static class Seed
    {
        /// <summary>The folder the seed files are copied to.</summary>
        public static string Dir => Path.Combine(AppContext.BaseDirectory, "seed");

        /// <summary>Read a seed file as text.</summary>
        /// <param name="name">The file name.</param>
        /// <returns>The file content.</returns>
        public static string Read(string name) => File.ReadAllText(Path.Combine(Dir, name));

        /// <summary>Load the shipped conjugation table.</summary>
        /// <param name="logger">An optional logger.</param>
        /// <returns>The table.</returns>
        public static ConjugationTable Conjugations(IDicteeLogger? logger = null) => ConjugationTable.Parse(Read("conjugations.json"), logger);
    }

    /// <summary>A temporary folder deleted when disposed.</summary>
    public sealed class TempDir : IDisposable
    {
        /// <summary>The folder path.</summary>
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dictee-tests-" + Guid.NewGuid().ToString("N"));

        /// <summary>Create the folder.</summary>
        public TempDir() => Directory.CreateDirectory(this.Path);

        /// <summary>Write a file into the folder.</summary>
        /// <param name="name">The file name.</param>
        /// <param name="bytes">The content.</param>
        public void Write(string name, byte[] bytes) => File.WriteAllBytes(System.IO.Path.Combine(this.Path, name), bytes);

        /// <summary>Write a UTF-8 text file into the folder.</summary>
        /// <param name="name">The file name.</param>
        /// <param name="text">The content.</param>
        public void Write(string name, string text) => File.WriteAllText(System.IO.Path.Combine(this.Path, name), text);

        /// <inheritdoc />
        public void Dispose()
        {
            try { Directory.Delete(this.Path, recursive: true); } catch (IOException) { }
        }
    }
}
