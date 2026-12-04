namespace DicteeValley.Web.Services;

/// <summary>The web equivalent of the mod's config.json (only the settings that mean something outside the game).</summary>
public sealed class WebSettings
{
    public int QuestionsPerSession { get; set; } = 10;
    public int MissionQuestions { get; set; } = 5;
    public List<int> Tiers { get; set; } = new() { 2, 3 };
    public bool EnableConjugation { get; set; } = true;
    public bool EnablePlural { get; set; } = true;
    public bool EnableLookCoverWrite { get; set; } = true;
    public double ShowSeconds { get; set; } = 4;
    public double ReviewShare { get; set; } = 0.2;
    public bool Speak { get; set; } = true;
    public bool Sounds { get; set; } = true;

    /// <summary>Clamp anything a hand edit could have broken, like ModConfig does.</summary>
    public WebSettings Fixed()
    {
        this.QuestionsPerSession = Math.Clamp(this.QuestionsPerSession, 1, 50);
        this.MissionQuestions = Math.Clamp(this.MissionQuestions, 1, 50);
        if (this.Tiers == null || this.Tiers.Count == 0)
            this.Tiers = new() { 2, 3 };
        this.ShowSeconds = Math.Clamp(this.ShowSeconds, 1, 20);
        this.ReviewShare = Math.Clamp(this.ReviewShare, 0, 1);
        return this;
    }
}
