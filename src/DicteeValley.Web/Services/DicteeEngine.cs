using System.Reflection;
using DicteeValley.Core.Conjugation;
using DicteeValley.Core.Grading;
using DicteeValley.Core.Language;
using DicteeValley.Core.Logging;
using DicteeValley.Core.Model;
using DicteeValley.Core.Parsing;
using DicteeValley.Core.Progress;
using DicteeValley.Core.Questions;
using DicteeValley.Core.Scheduling;
using DicteeValley.Core.Sources;

namespace DicteeValley.Web.Services;

/// <summary>Why a session was started (the mod's gate and Pierre missions, without the game).</summary>
public enum SessionKind
{
    Daily,
    Mission
}

/// <summary>Writes Core log lines to the browser console.</summary>
public sealed class ConsoleLogger : IDicteeLogger
{
    public void Trace(string message) { }
    public void Debug(string message) => Console.WriteLine("[dictee] " + message);
    public void Info(string message) => Console.WriteLine("[dictee] " + message);
    public void Warn(string message) => Console.WriteLine("[dictee] WARN " + message);
    public void Error(string message) => Console.WriteLine("[dictee] ERROR " + message);
}

/// <summary>The web counterpart of the mod's ModEntry + PracticeController: wires the unchanged Core classes together.</summary>
public sealed class DicteeEngine
{
    /// <summary>Where the word files live in the WebAssembly in-memory file system.</summary>
    private const string WordsDir = "/dictee/words";

    private readonly BrowserStore store;
    private readonly IDicteeLogger logger = new ConsoleLogger();
    private readonly TextFileWordListSource source;
    private readonly IReadOnlyList<IQuestionGenerator> generators;
    private readonly IGrader grader;
    private ProgressState? state;
    private DateTime sessionStarted;
    private bool sessionRecorded;

    public DicteeEngine(BrowserStore store)
    {
        this.store = store;
        this.Language = LanguagePack.Default;
        this.Conjugations = ConjugationTable.Parse(ReadResource("assets/conjugations.json"), this.logger, this.Language);
        this.Settings = store.Get("settings", () => new WebSettings()).Fixed();
        this.source = new TextFileWordListSource(WordsDir, () => null, this.Conjugations, this.logger, this.Language);
        this.generators = new IQuestionGenerator[]
        {
            new ConjugationQuestionGenerator(this.Conjugations, this.logger, this.Language),
            new PluralQuestionGenerator(this.logger, this.Language),
            new LookCoverWriteQuestionGenerator(this.logger, this.Language)
        };
        this.grader = new LanguageGrader(this.logger, this.Language);
        this.SyncWordFiles();
    }

    public LanguagePack Language { get; }
    public ConjugationTable Conjugations { get; }
    public WebSettings Settings { get; private set; }
    public ProgressState State => this.state ??= this.store.LoadState();
    public PracticeSession? Session { get; private set; }
    public SessionKind Kind { get; private set; }
    public string SessionWeekFile { get; private set; } = "";
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Sticker rewards (the web stand-in for the mod's gold and gifts).</summary>
    public static readonly string[] CommonStickers =
    {
        "🦊", "🐰", "🐱", "🐶", "🐼", "🐨", "🐸", "🐵", "🐢", "🐙", "🦋", "🐝", "🐞", "🦉", "🐧", "🐳",
        "🦔", "🐿️", "🦦", "🐹", "🦁", "🐯", "🐮", "🐷", "🐔", "🦜", "🦩", "🐬", "🦭", "🐌", "🦕", "🐠"
    };

    /// <summary>Rare stickers, only for a session without a single mistake.</summary>
    public static readonly string[] GoldenStickers = { "🦄", "🌈", "👑", "💎", "🏆", "🌟", "🐉", "🎀" };

    /// <summary>Missions per day that still earn a sticker (more missions are welcome, but earn nothing).</summary>
    public const int RewardedMissionsPerDay = 3;

    /// <summary>The stickers earned by the last finished session.</summary>
    public List<string> LastAwards { get; } = new();

    /// <summary>Every sticker earned, with how many times.</summary>
    public Dictionary<string, int> Stickers() => this.store.Get("stickers", () => new Dictionary<string, int>());

    /// <summary>The Monday of the current week, which names this week's file.</summary>
    public static DateOnly ThisMonday
    {
        get
        {
            DateOnly today = Today;
            int back = ((int)today.DayOfWeek + 6) % 7;
            return today.AddDays(-back);
        }
    }

    /// <summary>The built-in weekly files compiled from the mod's words folder (name → text).</summary>
    public static Dictionary<string, string> BuiltInWeeks()
    {
        var weeks = new Dictionary<string, string>();
        Assembly asm = typeof(DicteeEngine).Assembly;
        foreach (string name in asm.GetManifestResourceNames().Where(n => n.StartsWith("words/") && n.EndsWith(".txt")))
            weeks[name.Substring("words/".Length)] = ReadResource(name);
        return weeks;
    }

    public Dictionary<string, string> CustomWeeks() => this.store.LoadCustomWeeks();

    /// <summary>The text of a week file as the source will see it (the parent's version wins).</summary>
    public string? WeekText(string name)
    {
        if (this.CustomWeeks().TryGetValue(name, out string? custom))
            return custom;
        return BuiltInWeeks().TryGetValue(name, out string? builtIn) ? builtIn : null;
    }

    public void SaveCustomWeek(string name, string text)
    {
        Dictionary<string, string> weeks = this.store.LoadCustomWeeks();
        weeks[name] = text;
        this.store.SaveCustomWeeks(weeks);
        this.SyncWordFiles();
    }

    public void DeleteCustomWeek(string name)
    {
        Dictionary<string, string> weeks = this.store.LoadCustomWeeks();
        if (weeks.Remove(name))
        {
            this.store.SaveCustomWeeks(weeks);
            this.SyncWordFiles();
        }
    }

    /// <summary>Parse a list for display (the same parser the session uses).</summary>
    public WeekList Preview(string text) =>
        WordListParser.Parse(text, new ParseOptions { Language = this.Language, DefaultYear = Today.Year });

    /// <summary>How a week file is used today: this week's list, a review list, or one that starts later.</summary>
    public string WeekRole(string fileName)
    {
        WordListLoadResult load = this.Load();
        if (load.Current?.SourceName == fileName)
            return "C'est la liste de la semaine.";
        if (load.Review.Any(w => w.SourceName == fileName))
            return "Elle sert à la révision.";
        string week = Path.GetFileNameWithoutExtension(fileName);
        return DateOnly.TryParse(week, out DateOnly monday) && monday > Today
            ? $"Elle commencera le lundi {monday.ToString("d MMMM", Fr)}."
            : "Elle n'est pas utilisée.";
    }

    /// <summary>French dates for display.</summary>
    public static readonly System.Globalization.CultureInfo Fr = new("fr-CA");

    public void SaveSettings(WebSettings settings)
    {
        this.Settings = settings.Fixed();
        this.store.Set("settings", this.Settings);
    }

    /// <summary>Load the lists exactly as the mod does (newest file not in the future = this week, older = review).</summary>
    public WordListLoadResult Load() => this.source.Load(Today);

    /// <summary>The <c>dictee_check</c> console command: load summary plus question counts per type.</summary>
    public List<string> Check()
    {
        WordListLoadResult load = this.Load();
        var lines = new List<string>(load.Summary);
        if (load.Current != null)
        {
            WeekList filtered = load.Current.FilterTiers(this.Settings.Tiers);
            foreach (IQuestionGenerator generator in this.EnabledGenerators())
                lines.Add($"Questions available — {generator.Type}: {generator.Generate(filtered).Count}");
        }
        return lines;
    }

    /// <summary>Build a session from the current word files (PracticeController.StartSession without the game).</summary>
    /// <returns>Null on success, otherwise why it could not start.</returns>
    public string? StartSession(SessionKind kind)
    {
        this.RecordSession("abandoned");
        int target = kind == SessionKind.Mission ? this.Settings.MissionQuestions : this.Settings.QuestionsPerSession;
        WordListLoadResult load = this.Load();
        if (load.Current == null)
            return "Aucune liste de mots utilisable. Ajoutez-en une dans l'espace parents.";

        List<IQuestionGenerator> enabled = this.EnabledGenerators().ToList();
        WeekList currentWeek = load.Current.FilterTiers(this.Settings.Tiers);
        List<Question> current = enabled.SelectMany(g => g.Generate(currentWeek)).ToList();
        var currentIds = new HashSet<string>(current.Select(q => q.Id));
        List<Question> review = load.Review
            .SelectMany(week => enabled.SelectMany(g => g.Generate(week.FilterTiers(this.Settings.Tiers))))
            .Where(q => !currentIds.Contains(q.Id))
            .GroupBy(q => q.Id).Select(g => g.First())
            .ToList();
        if (current.Count == 0 && review.Count == 0)
            return $"La liste {load.Current.SourceName} ne donne aucune question avec les réglages actuels.";

        IScheduler scheduler = new LeitnerScheduler(new Random(), this.Settings.ReviewShare, this.logger);
        IReadOnlyList<Question> plan = scheduler.PlanSession(current, review, this.State, target);
        if (plan.Count == 0)
            return "Impossible de préparer la séance.";

        this.Session = new PracticeSession(plan, target, this.grader, scheduler, this.State, this.logger);
        this.Kind = kind;
        this.SessionWeekFile = load.Current.SourceName;
        this.sessionStarted = DateTime.Now;
        this.sessionRecorded = false;
        return null;
    }

    /// <summary>The session reached its target: update the streak, save, log (PracticeController.OnSessionFinished).</summary>
    /// <returns>The summary lines.</returns>
    public List<string> FinishSession()
    {
        var lines = new List<string>();
        PracticeSession? done = this.Session;
        if (done == null)
            return lines;

        this.LastAwards.Clear();
        string todayKey = DailyGate.Format(Today);
        lines.Add(this.Language.T("sum.score", done.CorrectCount, done.MissCount));
        if (this.Kind == SessionKind.Mission)
        {
            // Like Pierre's missions: a gift for the first few per day, a bonus gift for a perfect run.
            bool rewarded = MissionRules.Remaining(this.State, todayKey, RewardedMissionsPerDay) > 0;
            MissionRules.MarkCompleted(this.State, todayKey);
            lines.Add("Mission accomplie !");
            if (rewarded)
                this.Award(done.IsPerfect);
            else
                lines.Add("Plus d'autocollant de mission aujourd'hui, mais bravo pour l'entraînement !");
        }
        else
        {
            DailyGate.MarkOpened(this.State, Today, todayKey, completed: true);
            // One reward per day, so extra practice is welcome but cannot be farmed (LastRewardKey, as in the mod).
            if (this.State.LastRewardKey != todayKey)
            {
                this.Award(done.IsPerfect);
                this.State.LastRewardKey = todayKey;
            }
            else
            {
                lines.Add("Autocollant du jour déjà gagné. Reviens demain !");
            }
        }
        lines.Add(this.Language.T("sum.streak", this.State.Streak));

        List<string> missed = done.Attempts.Where(a => !a.IsRetype && a.Verdict != Verdict.Correct.ToString())
            .Select(a => a.Expected).Distinct().Take(6).ToList();
        if (missed.Count > 0)
            lines.Add(this.Language.T("sum.review", string.Join(", ", missed)));

        this.store.SaveState(this.State);
        this.RecordSession("completed");
        return lines;
    }

    /// <summary>Words to dictate in Coco's game: this week's look-cover-write questions first, then review weeks.</summary>
    public List<Question> CocoWords()
    {
        WordListLoadResult load = this.Load();
        var lcw = new LookCoverWriteQuestionGenerator(this.logger, this.Language);
        var all = new List<Question>();
        if (load.Current != null)
            all.AddRange(lcw.Generate(load.Current.FilterTiers(this.Settings.Tiers)));
        foreach (WeekList week in load.Review)
            all.AddRange(lcw.Generate(week.FilterTiers(this.Settings.Tiers)));
        return all.GroupBy(q => q.Answer).Select(g => g.First()).ToList();
    }

    /// <summary>Grade with the mod's own grader (accents count, helpful feedback).</summary>
    public GradeResult Grade(Question question, string answer) => this.grader.Grade(question, answer);

    /// <summary>Small saved state for the mini games (hats, feathers...).</summary>
    public T GetData<T>(string key, Func<T> fallback) => this.store.Get(key, fallback);

    public void SetData<T>(string key, T value) => this.store.Set(key, value);

    /// <summary>Give a specific sticker if it is not in the album yet. Returns true if it was new.</summary>
    public bool GiveSticker(string sticker)
    {
        Dictionary<string, int> stickers = this.Stickers();
        if (stickers.ContainsKey(sticker))
            return false;
        stickers[sticker] = 1;
        this.store.Set("stickers", stickers);
        return true;
    }

    /// <summary>Give one sticker, plus a golden one for a perfect session.</summary>
    private void Award(bool perfect)
    {
        var random = new Random();
        Dictionary<string, int> stickers = this.Stickers();
        // Prefer stickers not collected yet, so the album fills up.
        string Pick(string[] pool)
        {
            string[] fresh = pool.Where(x => !stickers.ContainsKey(x)).ToArray();
            string[] from = fresh.Length > 0 ? fresh : pool;
            return from[random.Next(from.Length)];
        }
        var won = new List<string> { Pick(CommonStickers) };
        if (perfect)
            won.Add(Pick(GoldenStickers));
        foreach (string sticker in won)
            stickers[sticker] = stickers.TryGetValue(sticker, out int n) ? n + 1 : 1;
        this.store.Set("stickers", stickers);
        this.LastAwards.AddRange(won);
    }

    /// <summary>Leave a session before the end (its misses still count for the Leitner boxes).</summary>
    public void AbandonSession()
    {
        this.RecordSession("abandoned");
        this.Session = null;
    }

    public void SaveState() => this.store.SaveState(this.State);

    public List<SessionRecord> Sessions() => this.store.LoadSessions();

    /// <summary>The <c>dictee_reset</c> command, plus a full wipe of the Leitner boxes when asked.</summary>
    public void Reset(bool everything)
    {
        if (everything)
        {
            this.state = new ProgressState();
            this.store.SetRaw("sessions", null);
            this.store.SetRaw("stickers", null);
        }
        else
        {
            this.State.LastGateOpenDate = null;
            this.State.LastInGameDayKey = null;
            this.State.MissionDayKey = null;
            this.State.MissionsDoneThatDay = 0;
        }
        this.store.SaveState(this.State);
    }

    public bool DoneToday => this.State.LastCompletedDate == DailyGate.Format(Today);

    /// <summary>The streak as it stands today: it is broken if neither today nor yesterday was completed.</summary>
    public int LiveStreak =>
        this.State.LastCompletedDate == DailyGate.Format(Today) || this.State.LastCompletedDate == DailyGate.Format(Today.AddDays(-1))
            ? this.State.Streak
            : 0;

    private IEnumerable<IQuestionGenerator> EnabledGenerators() => this.generators.Where(g =>
        (g.Type == QuestionType.Conjugation && this.Settings.EnableConjugation)
        || (g.Type == QuestionType.Plural && this.Settings.EnablePlural)
        || (g.Type == QuestionType.LookCoverWrite && this.Settings.EnableLookCoverWrite));

    private void RecordSession(string outcome)
    {
        PracticeSession? current = this.Session;
        if (current == null || this.sessionRecorded || current.Attempts.Count == 0)
            return;
        this.sessionRecorded = true;
        this.store.SaveState(this.State);
        this.store.AppendSession(new SessionRecord
        {
            Date = DailyGate.Format(Today),
            StartedAt = this.sessionStarted.ToString("s"),
            FinishedAt = DateTime.Now.ToString("s"),
            Outcome = outcome + (this.Kind == SessionKind.Mission ? " (mission)" : ""),
            WeekFile = this.SessionWeekFile,
            Target = current.Target,
            CorrectCount = current.CorrectCount,
            MissCount = current.MissCount,
            Streak = this.State.Streak,
            Attempts = current.Attempts.ToList()
        });
    }

    /// <summary>Write built-in and parent files into the in-memory folder that TextFileWordListSource reads.</summary>
    private void SyncWordFiles()
    {
        if (Directory.Exists(WordsDir))
            Directory.Delete(WordsDir, recursive: true);
        Directory.CreateDirectory(WordsDir);
        foreach (var (name, text) in BuiltInWeeks())
            File.WriteAllText(Path.Combine(WordsDir, name), text);
        foreach (var (name, text) in this.store.LoadCustomWeeks())
        {
            if (IsSafeName(name))
                File.WriteAllText(Path.Combine(WordsDir, name), text);
        }
    }

    private static bool IsSafeName(string name) =>
        name.EndsWith(".txt") && name.Length < 80 && name.IndexOfAny(new[] { '/', '\\' }) < 0 && !name.StartsWith(".");

    private static string ReadResource(string name)
    {
        using Stream? stream = typeof(DicteeEngine).Assembly.GetManifestResourceStream(name);
        if (stream == null)
            return "";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
