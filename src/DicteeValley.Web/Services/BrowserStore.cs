using System.Text.Json;
using DicteeValley.Core.Progress;
using Microsoft.JSInterop;

namespace DicteeValley.Web.Services;

/// <summary>Keeps progress, settings, the parent's own word lists and the session log in the browser's localStorage.</summary>
/// <remarks>Plays the part of the mod's SMAPI global data store; the same <see cref="IProgressStore"/> interface.</remarks>
public sealed class BrowserStore : IProgressStore
{
    private const string Prefix = "dicteevalley.";
    private const int MaxSessions = 100;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private readonly IJSInProcessRuntime js;

    public BrowserStore(IJSRuntime js)
    {
        this.js = (IJSInProcessRuntime)js;
    }

    public string? GetRaw(string key) => this.js.Invoke<string?>("localStorage.getItem", Prefix + key);

    public void SetRaw(string key, string? value)
    {
        if (value == null)
            this.js.InvokeVoid("localStorage.removeItem", Prefix + key);
        else
            this.js.InvokeVoid("localStorage.setItem", Prefix + key, value);
    }

    public T Get<T>(string key, Func<T> fallback)
    {
        try
        {
            string? raw = this.GetRaw(key);
            return raw == null ? fallback() : JsonSerializer.Deserialize<T>(raw, Json) ?? fallback();
        }
        catch (Exception)
        {
            return fallback();
        }
    }

    public void Set<T>(string key, T value) => this.SetRaw(key, JsonSerializer.Serialize(value, Json));

    public ProgressState LoadState() => this.Get("progress", () => new ProgressState());

    public void SaveState(ProgressState state) => this.Set("progress", state);

    public void AppendSession(SessionRecord session)
    {
        List<SessionRecord> all = this.LoadSessions();
        all.Add(session);
        if (all.Count > MaxSessions)
            all.RemoveRange(0, all.Count - MaxSessions);
        this.Set("sessions", all);
    }

    public List<SessionRecord> LoadSessions() => this.Get("sessions", () => new List<SessionRecord>());

    /// <summary>The parent's own weekly files (file name → text), which override built-in files of the same name.</summary>
    public Dictionary<string, string> LoadCustomWeeks() => this.Get("weeks", () => new Dictionary<string, string>());

    public void SaveCustomWeeks(Dictionary<string, string> weeks) => this.Set("weeks", weeks);
}
