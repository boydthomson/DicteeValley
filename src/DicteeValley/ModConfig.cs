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

        /// <summary>The tense for a "verbes:" section which does not name one.</summary>
        public string DefaultTense { get; set; } = "présent";

        /// <summary>When the practice is required: RealDay (once per real day), InGameDay (every in-game morning) or Off.</summary>
        public GateMode GateMode { get; set; } = GateMode.RealDay;

        /// <summary>How long a look-cover-write word stays visible, in seconds.</summary>
        public double ShowSeconds { get; set; } = 4;

        /// <summary>The share of each session taken from older weeks (0 to 1).</summary>
        public double ReviewShare { get; set; } = 0.2;

        /// <summary>Gold given for the first completed session of a real day.</summary>
        public int RewardGold { get; set; } = 250;

        /// <summary>Extra gold when that session had no mistakes.</summary>
        public int PerfectBonusGold { get; set; } = 250;

        /// <summary>The parent's escape hatch: closes the practice menu and logs that it was bypassed.</summary>
        public KeybindList ParentBypassKey { get; set; } = KeybindList.Parse("LeftControl + LeftShift + F9");

        /// <summary>The on-screen accent buttons, separated by spaces.</summary>
        public string AccentButtons { get; set; } = "é è ê ë à â ç î ï ô ù û œ '";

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
            this.DefaultTense ??= "présent";
            this.AccentButtons ??= "";
            return fixes;
        }
    }
}
