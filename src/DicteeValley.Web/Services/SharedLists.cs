using System.Net;
using System.Net.Http.Json;

namespace DicteeValley.Web.Services;

/// <summary>Saves a weekly list on the server under a short code and fetches lists by code (server/listes.py).</summary>
/// <remarks>No accounts: a code is derived from the list itself, so a saved list never changes.</remarks>
public sealed class SharedLists
{
    private readonly HttpClient http;

    public SharedLists(HttpClient http)
    {
        this.http = http;
    }

    /// <summary>A list as the server returns it.</summary>
    public sealed record SharedList(string Semaine, string Texte, string? Cree)
    {
        /// <summary>The file name the list takes in the browser (the Monday of its week).</summary>
        public string FileName => this.Semaine + ".txt";
    }

    private sealed record SaveReply(string? Code, string? Erreur);

    private static readonly System.Text.Json.JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>The link that opens a shared list.</summary>
    public string Link(string code) => new Uri(this.http.BaseAddress!, "liste/" + code).ToString();

    /// <summary>Save a week on the server.</summary>
    /// <returns>The code, or null and a reason.</returns>
    public async Task<(string? Code, string? Error)> Save(string fileName, string text)
    {
        try
        {
            string week = Path.GetFileNameWithoutExtension(fileName);
            HttpResponseMessage reply = await this.http.PostAsJsonAsync("api/listes", new { semaine = week, texte = text });
            if (reply.StatusCode == HttpStatusCode.TooManyRequests)
                return (null, "Trop d'essais d'un coup, réessayez dans une minute.");
            SaveReply? body = await reply.Content.ReadFromJsonAsync<SaveReply>(Json);
            return body?.Code != null ? (body.Code, null) : (null, body?.Erreur ?? "Le serveur n'a pas répondu.");
        }
        catch (Exception)
        {
            return (null, "Pas de connexion au serveur.");
        }
    }

    /// <summary>Fetch a list by its code (case and spaces ignored).</summary>
    /// <returns>The list, or null if there is no such code or the server cannot be reached.</returns>
    public async Task<SharedList?> Get(string code)
    {
        string clean = new string(code.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (clean.Length == 0)
            return null;
        try
        {
            HttpResponseMessage reply = await this.http.GetAsync("api/listes/" + clean);
            return reply.IsSuccessStatusCode ? await reply.Content.ReadFromJsonAsync<SharedList>(Json) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
