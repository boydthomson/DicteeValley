using System;
using System.Collections.Generic;
using DicteeValley.Core.Progress;
using StardewModdingAPI.Utilities;

namespace DicteeValley
{
    /// <summary>The mod settings, stored in <c>config.json</c> in the mod folder.</summary>
    public sealed class ModConfig
    {
        /// <summary>Master switch. When false the mod does nothing except answer console commands.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Also run the daily practice and Pierre's missions in multiplayer (for each player whose computer has the mod).</summary>
        /// <remarks>The game cannot pause in multiplayer, so the in-game clock keeps running during the quiz.</remarks>
        public bool EnableInMultiplayer { get; set; } = true;

        /// <summary>The language being practised: "fr" (built in) or the name of a file in the <c>languages</c> folder, e.g. "es".</summary>
        /// <remarks>Word files for a language other than French go in <c>words/&lt;code&gt;/</c> (e.g. <c>words/es/</c>).</remarks>
        public string Language { get; set; } = "fr";

        /// <summary>The number of correct answers needed to finish a session.</summary>
        public int QuestionsPerSession { get; set; } = 10;

        /// <summary>The "paliers" to quiz: 2 = the words everyone learns, 3 = the extra palier 3 words.</summary>
        public List<int> Tiers { get; set; } = new List<int> { 2, 3 };

        /// <summary>Ask conjugation questions ("nous — faire — imparfait").</summary>
        public bool EnableConjugation { get; set; } = true;

        /// <summary>Ask plural questions ("un genou → des …").</summary>
        public bool EnablePlural { get; set; } = true;

        /// <summary>Ask look-cover-write questions (word shown, then hidden).</summary>
        public bool EnableLookCoverWrite { get; set; } = true;

        /// <summary>The tense for a verb section which does not name one. Empty = the language's first tense (the present).</summary>
        public string DefaultTense { get; set; } = "";

        /// <summary>When the practice is required: RealDay (once per real day), InGameDay (every in-game morning) or Off.</summary>
        public GateMode GateMode { get; set; } = GateMode.InGameDay;

        /// <summary>How long a look-cover-write word stays visible, in seconds.</summary>
        public double ShowSeconds { get; set; } = 4;

        /// <summary>The share of each session taken from older weeks (0 to 1).</summary>
        public double ReviewShare { get; set; } = 0.2;

        /// <summary>Offer dictée missions when the player walks into Pierre's shop.</summary>
        public bool EnableMissions { get; set; } = true;

        /// <summary>How many Pierre missions are available per in-game day.</summary>
        public int MissionsPerDay { get; set; } = 1;

        /// <summary>The number of correct answers needed to complete a mission.</summary>
        public int MissionQuestions { get; set; } = 5;

        /// <summary>Gold paid for a completed mission.</summary>
        public int MissionGold { get; set; } = 500;

        /// <summary>Friendship points gained with Pierre per mission (250 = one heart).</summary>
        public int MissionFriendship { get; set; } = 50;

        /// <summary>Items a mission can pay out, as "item id:count". One is picked at random.</summary>
        public List<string> MissionItems { get; set; } = new List<string> { "(O)369:5", "(O)465:5", "(O)621:1", "(O)347:1", "(O)253:2", "(O)226:2" };

        /// <summary>Bonus items for a mission with no mistakes, as "item id:count". One is picked at random.</summary>
        public List<string> MissionPerfectItems { get; set; } = new List<string> { "(O)72:1", "(O)446:1", "(O)337:1", "(O)499:1" };

        /// <summary>Gold given for the first completed session of each gate period (in-game day or real day).</summary>
        public int RewardGold { get; set; } = 250;

        /// <summary>Extra gold when that session had no mistakes.</summary>
        public int PerfectBonusGold { get; set; } = 250;

        /// <summary>The parent's escape hatch: closes the practice menu and logs that it was bypassed.</summary>
        public KeybindList ParentBypassKey { get; set; } = KeybindList.Parse("LeftControl + LeftShift + F9");

        /// <summary>The on-screen accent buttons, separated by spaces. Empty = the buttons defined by the language.</summary>
        public string AccentButtons { get; set; } = "";

        /// <summary>Clamp out-of-range values so a hand-edited config cannot break the mod.</summary>
        /// <returns>Descriptions of any values which had to be corrected.</returns>
        public List<string> Sanitize()
        {
            var fixes = new List<string>();

            if (this.QuestionsPerSession < 1 || this.QuestionsPerSession > 50)
            {
                fixes.Add($"QuestionsPerSession {this.QuestionsPerSession} is out of range (1–50); using 10.");
                this.QuestionsPerSession = 10;
            }
            if (double.IsNaN(this.ShowSeconds) || this.ShowSeconds < 1 || this.ShowSeconds > 30)
            {
                fixes.Add($"ShowSeconds {this.ShowSeconds} is out of range (1–30); using 4.");
                this.ShowSeconds = 4;
            }
            if (double.IsNaN(this.ReviewShare) || this.ReviewShare < 0 || this.ReviewShare > 1)
            {
                fixes.Add($"ReviewShare {this.ReviewShare} is out of range (0–1); using 0.2.");
                this.ReviewShare = 0.2;
            }
            if (this.RewardGold < 0 || this.PerfectBonusGold < 0)
            {
                fixes.Add("Reward amounts cannot be negative; using 0.");
                this.RewardGold = Math.Max(0, this.RewardGold);
                this.PerfectBonusGold = Math.Max(0, this.PerfectBonusGold);
            }
            if (this.Tiers == null || this.Tiers.Count == 0)
            {
                fixes.Add("Tiers is empty; using [2, 3].");
                this.Tiers = new List<int> { 2, 3 };
            }
            if (!this.EnableConjugation && !this.EnablePlural && !this.EnableLookCoverWrite)
            {
                fixes.Add("Every question type is switched off; turning look-cover-write back on.");
                this.EnableLookCoverWrite = true;
            }
            if (this.ParentBypassKey == null || !this.ParentBypassKey.IsBound)
            {
                fixes.Add("ParentBypassKey is not bound; using LeftControl + LeftShift + F9 so the menu can always be escaped.");
                this.ParentBypassKey = KeybindList.Parse("LeftControl + LeftShift + F9");
            }
            if (this.MissionQuestions < 1 || this.MissionQuestions > 30)
            {
                fixes.Add($"MissionQuestions {this.MissionQuestions} is out of range (1–30); using 5.");
                this.MissionQuestions = 5;
            }
            if (this.MissionsPerDay < 0 || this.MissionGold < 0 || this.MissionFriendship < 0)
            {
                fixes.Add("Mission amounts cannot be negative; using 0.");
                this.MissionsPerDay = Math.Max(0, this.MissionsPerDay);
                this.MissionGold = Math.Max(0, this.MissionGold);
                this.MissionFriendship = Math.Max(0, this.MissionFriendship);
            }
            this.MissionItems ??= new List<string>();
            this.MissionPerfectItems ??= new List<string>();
            this.DefaultTense ??= "";
            this.AccentButtons ??= "";
            if (string.IsNullOrWhiteSpace(this.Language))
                this.Language = "fr";
            // Settings written by versions before 0.3.0 held the French defaults; treat those as "use the language's own".
            if (this.AccentButtons == "é è ê ë à â ç î ï ô ù û œ '")
                this.AccentButtons = "";
            if (this.DefaultTense == "présent")
                this.DefaultTense = "";
            return fixes;
        }
    }
}
