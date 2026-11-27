using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DicteeValley.Core.Conjugation;
using DicteeValley.Core.Grading;
using DicteeValley.Core.Model;
using DicteeValley.Core.Parsing;
using DicteeValley.Core.Progress;
using DicteeValley.Core.Questions;
using DicteeValley.Core.Scheduling;
using DicteeValley.Core.Text;
using Xunit;

namespace DicteeValley.Core.Tests
{
    /// <summary>Tests for conjugation data, question generation, the Leitner scheduler, the session and the daily gate.</summary>
    public class SchedulingTests
    {
        /// <summary>Generate every question for a seed week.</summary>
        private static List<Question> AllQuestions(string file)
        {
            WeekList week = WordListParser.Parse(Seed.Read(file));
            var generators = new IQuestionGenerator[]
            {
                new ConjugationQuestionGenerator(Seed.Conjugations()), new PluralQuestionGenerator(), new LookCoverWriteQuestionGenerator()
            };
            return generators.SelectMany(g => g.Generate(week)).ToList();
        }

        /// <summary>The shipped table has all 11 verbs in 3 tenses, and the imparfait follows stem + endings.</summary>
        [Fact]
        public void ConjugationData_IsCompleteAndRegular()
        {
            var logger = new ListLogger();
            ConjugationTable table = Seed.Conjugations(logger);
            Assert.Equal(33, table.Count);
            Assert.Equal(0, logger.Count("WARN") + logger.Count("ERROR"));

            var stems = new Dictionary<string, string>
            {
                ["aller"] = "all", ["avoir"] = "av", ["devoir"] = "dev", ["être"] = "ét", ["faire"] = "fais", ["finir"] = "finiss",
                ["mettre"] = "mett", ["pouvoir"] = "pouv", ["prendre"] = "pren", ["venir"] = "ven", ["acheter"] = "achet"
            };
            string[] endings = { "ais", "ais", "ait", "ions", "iez", "aient" };
            foreach (var pair in stems)
            {
                Assert.True(table.TryGet(pair.Key, "Imparfait", out string[] forms));
                Assert.Equal(endings.Select(e => pair.Value + e), forms);
                Assert.True(table.TryGet(pair.Key, "présent", out _));
                Assert.True(table.TryGet(pair.Key, "futur", out _));
            }
            Assert.True(table.TryGet("etre", "present", out _) == false); // verbs keep their accents: "etre" is not "être"
            Assert.False(table.TryGet("chanter", "imparfait", out _));
        }

        /// <summary>Bad conjugation JSON never throws and yields an empty or partial table.</summary>
        [Theory]
        [InlineData(null, 0)]
        [InlineData("{ not json", 0)]
        [InlineData("[1,2,3]", 0)]
        [InlineData("{\"aller\": {\"imparfait\": [\"a\",\"b\"]}, \"finir\": {\"imparfait\": [\"a\",\"b\",\"c\",\"d\",\"e\",\"f\"]}, \"x\": 5}", 1)]
        public void ConjugationData_BadJsonIsHandled(string? json, int expectedCount)
        {
            var logger = new ListLogger();
            Assert.Equal(expectedCount, ConjugationTable.Parse(json, logger).Count);
            Assert.True(logger.Count("WARN") + logger.Count("ERROR") >= 1);
        }

        /// <summary>The Nov 23 week gives 60 conjugation, 3 plural and 18 look-cover-write questions with unique ids.</summary>
        [Fact]
        public void Generators_ProduceExpectedCounts()
        {
            List<Question> all = AllQuestions("2026-11-23.txt");
            Assert.Equal(60, all.Count(q => q.Type == QuestionType.Conjugation));
            Assert.Equal(3, all.Count(q => q.Type == QuestionType.Plural));
            Assert.Equal(18, all.Count(q => q.Type == QuestionType.LookCoverWrite));
            Assert.Equal(all.Count, all.Select(q => q.Id).Distinct().Count());
            Assert.Contains(all, q => q.Prompt == "nous — faire — imparfait" && q.Answer == "nous faisions");
            Assert.All(all.Where(q => q.Type == QuestionType.LookCoverWrite), q => Assert.True(q.HidePromptBeforeAnswer));
        }

        /// <summary>A verb missing from the table is skipped with a warning, not a failure.</summary>
        [Fact]
        public void ConjugationGenerator_SkipsUnknownVerbs()
        {
            var logger = new ListLogger();
            var questions = new ConjugationQuestionGenerator(Seed.Conjugations(), logger).Generate(WordListParser.Parse("verbes imparfait: chanter, aller"));
            Assert.Equal(6, questions.Count);
            Assert.Equal(1, logger.Count("WARN"));
        }

        /// <summary>A plan has the requested size, no repeats when the pool is big enough, and a mix of types.</summary>
        [Fact]
        public void Plan_HasRequestedSizeAndVariety()
        {
            var scheduler = new LeitnerScheduler(new Random(1), reviewShare: 0.2);
            IReadOnlyList<Question> plan = scheduler.PlanSession(AllQuestions("2026-11-23.txt"), AllQuestions("2026-11-09.txt"), new ProgressState(), 10);

            Assert.Equal(10, plan.Count);
            Assert.Equal(10, plan.Select(q => q.Id).Distinct().Count());
            Assert.True(plan.Select(q => q.Type).Distinct().Count() >= 3);
        }

        /// <summary>About the configured share of a session comes from older weeks.</summary>
        [Fact]
        public void Plan_IncludesReviewShare()
        {
            List<Question> current = AllQuestions("2026-11-23.txt");
            List<Question> review = AllQuestions("2026-11-09.txt").Where(q => current.All(c => c.Id != q.Id)).ToList();
            var scheduler = new LeitnerScheduler(new Random(2), reviewShare: 0.3);

            IReadOnlyList<Question> plan = scheduler.PlanSession(current, review, new ProgressState(), 10);

            Assert.Equal(3, plan.Count(q => review.Contains(q)));
        }

        /// <summary>Small or empty pools: repeats fill the plan, and no questions at all gives an empty plan.</summary>
        [Fact]
        public void Plan_HandlesSmallAndEmptyPools()
        {
            var scheduler = new LeitnerScheduler(new Random(3));
            var two = new List<Question> { new Question { Id = "a", Answer = "a" }, new Question { Id = "b", Answer = "b" } };

            Assert.Equal(10, scheduler.PlanSession(two, Array.Empty<Question>(), new ProgressState(), 10).Count);
            Assert.Equal(10, scheduler.PlanSession(Array.Empty<Question>(), two, new ProgressState(), 10).Count);
            Assert.Empty(scheduler.PlanSession(Array.Empty<Question>(), Array.Empty<Question>(), new ProgressState(), 10));
            Assert.Empty(scheduler.PlanSession(two, two, new ProgressState(), 0));
        }

        /// <summary>Missed items (box 1) are chosen more often than well-known ones (box 5).</summary>
        [Fact]
        public void Plan_FavoursMissedItems()
        {
            var pool = Enumerable.Range(0, 20).Select(i => new Question { Id = "q" + i, Answer = "x" }).ToList();
            var state = new ProgressState();
            foreach (Question q in pool)
                state.Boxes[q.Id] = 5;
            state.Boxes["q7"] = 1;

            var scheduler = new LeitnerScheduler(new Random(4), reviewShare: 0);
            int hits = 0, baseline = 0;
            for (int i = 0; i < 400; i++)
            {
                IReadOnlyList<Question> plan = scheduler.PlanSession(pool, Array.Empty<Question>(), state, 3);
                hits += plan.Count(q => q.Id == "q7");
                baseline += plan.Count(q => q.Id == "q8");
            }
            Assert.True(hits > baseline * 2.5, $"missed item picked {hits} times vs {baseline} for a known item");
        }

        /// <summary>Leitner boxes: correct moves up (max 5), a miss returns to box 1 and counts.</summary>
        [Fact]
        public void Leitner_BoxesMove()
        {
            var scheduler = new LeitnerScheduler(new Random(5));
            var state = new ProgressState();
            var q = new Question { Id = "q", Answer = "x" };

            scheduler.RecordFirstAttempt(state, q, correct: true);
            Assert.Equal(2, state.Boxes["q"]);
            for (int i = 0; i < 10; i++)
                scheduler.RecordFirstAttempt(state, q, correct: true);
            Assert.Equal(5, state.Boxes["q"]);
            scheduler.RecordFirstAttempt(state, q, correct: false);
            Assert.Equal(1, state.Boxes["q"]);
            Assert.Equal(1, state.MissCounts["q"]);
        }

        /// <summary>A perfect session ends after exactly the target number of correct answers.</summary>
        [Fact]
        public void Session_PerfectRun()
        {
            var plan = Enumerable.Range(0, 5).Select(i => new Question { Id = "q" + i, Answer = "mot" + i }).ToList();
            var state = new ProgressState();
            var session = new PracticeSession(plan, 5, new LanguageGrader(), new LeitnerScheduler(new Random(6)), state);

            for (int i = 0; i < 5; i++)
            {
                Assert.Equal(SessionPhase.Answering, session.Phase);
                Assert.True(session.Submit(session.Current!.Answer).IsCorrect);
            }

            Assert.Equal(SessionPhase.Finished, session.Phase);
            Assert.True(session.IsPerfect);
            Assert.Null(session.Current);
            Assert.All(plan, q => Assert.Equal(2, state.Boxes[q.Id]));
        }

        /// <summary>A miss shows the correction, requires a retype, requeues the item, and does not count as correct.</summary>
        [Fact]
        public void Session_MissRetypeRequeue()
        {
            var plan = Enumerable.Range(0, 5).Select(i => new Question { Id = "q" + i, Answer = "mot" + i }).ToList();
            var state = new ProgressState();
            var session = new PracticeSession(plan, 5, new LanguageGrader(), new LeitnerScheduler(new Random(7)), state);

            Assert.False(session.Submit("faux").IsCorrect);
            Assert.Equal(SessionPhase.Retyping, session.Phase);
            Assert.Equal("q0", session.Current!.Id);
            Assert.Equal(0, session.CorrectCount);

            Assert.False(session.Submit("encore faux").IsCorrect); // a bad retype keeps asking
            Assert.Equal(SessionPhase.Retyping, session.Phase);
            Assert.Equal(1, session.MissCount);

            Assert.True(session.Submit("mot0").IsCorrect); // retype accepted, but not counted
            Assert.Equal(SessionPhase.Answering, session.Phase);
            Assert.Equal(0, session.CorrectCount);
            Assert.Equal("q1", session.Current!.Id);

            var asked = new List<string>();
            while (session.Phase != SessionPhase.Finished)
            {
                asked.Add(session.Current!.Id);
                session.Submit(session.Current.Answer);
            }

            Assert.Equal(new[] { "q1", "q2", "q3", "q0", "q4" }, asked); // q0 came back three questions later
            Assert.Equal(5, session.CorrectCount);
            Assert.False(session.IsPerfect);
            Assert.Equal(1, state.Boxes["q0"]); // missed → box 1, and the later correct answer does not promote it
            Assert.Equal(3, session.Attempts.Count(a => a.QuestionId == "q0" && !a.IsRetype) + session.Attempts.Count(a => a.QuestionId == "q0" && a.IsRetype) - 1);
        }

        /// <summary>Pressing Enter on an empty box changes nothing.</summary>
        [Fact]
        public void Session_EmptyAnswerIsIgnored()
        {
            var plan = new List<Question> { new Question { Id = "q", Answer = "mot" } };
            var session = new PracticeSession(plan, 1, new LanguageGrader(), new LeitnerScheduler(), new ProgressState());

            Assert.Equal(Verdict.Empty, session.Submit("  ").Verdict);

            Assert.Equal(SessionPhase.Answering, session.Phase);
            Assert.Equal(0, session.MissCount);
            Assert.Empty(session.Attempts);
        }

        /// <summary>A plan shorter than the target repeats instead of stranding the player; an empty plan is finished at once.</summary>
        [Fact]
        public void Session_ShortOrEmptyPlan()
        {
            var plan = new List<Question> { new Question { Id = "q", Answer = "mot" } };
            var session = new PracticeSession(plan, 3, new LanguageGrader(), new LeitnerScheduler(), new ProgressState());
            for (int i = 0; i < 3; i++)
                session.Submit("mot");
            Assert.Equal(SessionPhase.Finished, session.Phase);

            var empty = new PracticeSession(new List<Question>(), 3, new LanguageGrader(), new LeitnerScheduler(), new ProgressState());
            Assert.Equal(SessionPhase.Finished, empty.Phase);
            Assert.False(empty.IsPerfect);
        }

        /// <summary>RealDay: required once per real date; stays open for the rest of that day.</summary>
        [Fact]
        public void Gate_RealDay()
        {
            var state = new ProgressState();
            var monday = new DateOnly(2026, 11, 23);

            Assert.True(DailyGate.IsRequired(GateMode.RealDay, monday, "save:1", state));
            DailyGate.MarkOpened(state, monday, "save:1", completed: true);
            Assert.False(DailyGate.IsRequired(GateMode.RealDay, monday, "save:2", state)); // later in-game days, same real day
            Assert.False(DailyGate.IsRequired(GateMode.RealDay, monday, "othersave:9", state)); // not per-save
            Assert.True(DailyGate.IsRequired(GateMode.RealDay, monday.AddDays(1), "save:2", state));
        }

        /// <summary>InGameDay gates each in-game day; Off never gates.</summary>
        [Fact]
        public void Gate_InGameDayAndOff()
        {
            var state = new ProgressState();
            var day = new DateOnly(2026, 11, 23);
            DailyGate.MarkOpened(state, day, "save:1", completed: true);

            Assert.False(DailyGate.IsRequired(GateMode.InGameDay, day, "save:1", state));
            Assert.True(DailyGate.IsRequired(GateMode.InGameDay, day, "save:2", state));
            Assert.False(DailyGate.IsRequired(GateMode.Off, day.AddDays(5), "save:9", new ProgressState()));
        }

        /// <summary>Streak: consecutive days extend it, a gap resets it, a bypass opens the gate without credit.</summary>
        [Fact]
        public void Gate_StreakAndBypass()
        {
            var state = new ProgressState();
            var day = new DateOnly(2026, 11, 23);

            DailyGate.MarkOpened(state, day, "k", completed: true);
            DailyGate.MarkOpened(state, day, "k", completed: true); // second session same day
            Assert.Equal(1, state.Streak);
            DailyGate.MarkOpened(state, day.AddDays(1), "k", completed: true);
            DailyGate.MarkOpened(state, day.AddDays(2), "k", completed: true);
            Assert.Equal(3, state.Streak);

            DailyGate.MarkOpened(state, day.AddDays(3), "k", completed: false); // parent bypass
            Assert.False(DailyGate.IsRequired(GateMode.RealDay, day.AddDays(3), "k", state));
            Assert.Equal(3, state.Streak);
            Assert.Equal("2026-11-25", state.LastCompletedDate);

            DailyGate.MarkOpened(state, day.AddDays(4), "k", completed: true); // the bypassed day broke the chain
            Assert.Equal(1, state.Streak);
            Assert.Equal(3, state.BestStreak);
            Assert.Equal(5, state.SessionsCompleted);
        }

        /// <summary>Missions: a fixed number per in-game day, counted per day and in total.</summary>
        [Fact]
        public void Missions_AreLimitedPerInGameDay()
        {
            var state = new ProgressState();
            Assert.Equal(2, MissionRules.Remaining(state, "save:1", 2));

            MissionRules.MarkCompleted(state, "save:1");
            Assert.Equal(1, MissionRules.Remaining(state, "save:1", 2));
            MissionRules.MarkCompleted(state, "save:1");
            Assert.Equal(0, MissionRules.Remaining(state, "save:1", 2));
            Assert.Equal(0, MissionRules.Remaining(state, "save:1", 0));

            Assert.Equal(2, MissionRules.Remaining(state, "save:2", 2)); // a new in-game day
            MissionRules.MarkCompleted(state, "save:2");
            Assert.Equal(1, state.MissionsDoneThatDay);
            Assert.Equal(3, state.MissionsCompleted);
        }

        /// <summary>The parent log writes both files, appends, and survives a corrupt progress.json.</summary>
        [Fact]
        public void ProgressLog_AppendsAndSurvivesCorruption()
        {
            using var dir = new TempDir();
            var logger = new ListLogger();
            var files = new ProgressLogFiles(dir.Path, logger);
            var record = new SessionRecord
            {
                Date = "2026-11-26", Outcome = "completed", Target = 10, CorrectCount = 10, MissCount = 1, Streak = 2, WeekFile = "2026-11-23.txt",
                Attempts =
                {
                    new AttemptRecord { QuestionId = "lcw:un détail", Prompt = "un détail", Expected = "un détail", Given = "un detail", Verdict = "AccentsOnly" },
                    new AttemptRecord { QuestionId = "lcw:un détail", Prompt = "un détail", Expected = "un détail", Given = "un détail", Verdict = "Correct", IsRetype = true }
                }
            };

            files.Append(record);
            files.Append(record);
            string json = File.ReadAllText(Path.Combine(dir.Path, "progress.json"));
            string log = File.ReadAllText(Path.Combine(dir.Path, "progress.log"));
            Assert.Equal(2, System.Text.Json.JsonSerializer.Deserialize<List<SessionRecord>>(json)!.Count);
            Assert.Contains("un détail", json); // accents written readably
            Assert.Contains("MISS  un détail  typed \"un detail\"  expected \"un détail\"  (AccentsOnly)", log);
            Assert.Equal(2, log.Split('\n').Count(l => l.StartsWith("2026-11-26  COMPLETED")));

            dir.Write("progress.json", "{ this is not json");
            files.Append(record);
            Assert.Single(System.Text.Json.JsonSerializer.Deserialize<List<SessionRecord>>(File.ReadAllText(Path.Combine(dir.Path, "progress.json")))!);
            Assert.Single(Directory.GetFiles(dir.Path, "progress.json.corrupt-*"));
            Assert.Equal(1, logger.Count("WARN"));
        }

        /// <summary>Tense names are matched whatever the spelling.</summary>
        [Theory]
        [InlineData("Imparfait", "imparfait")]
        [InlineData("à l'imparfait", "imparfait")]
        [InlineData("au PRÉSENT", "present")]
        [InlineData("futur", "futur simple")]
        [InlineData("Futur Simple", "futur simple")]
        [InlineData("", "")]
        public void Tenses_AreCanonicalised(string raw, string expected)
        {
            Assert.Equal(expected, Tenses.Canonical(raw));
        }
    }
}
