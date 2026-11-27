using System;
using System.Collections.Generic;
using System.Linq;
using DicteeValley.Core.Grading;
using DicteeValley.Core.Language;
using DicteeValley.Core.Questions;
using DicteeValley.Core.Scheduling;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace DicteeValley
{
    /// <summary>The practice screen: shows a question, takes a typed answer, gives feedback, and ends with a summary.</summary>
    /// <remarks>
    /// When <c>gated</c> is true the menu refuses to close until the session is finished and acknowledged. All
    /// quiz rules live in <see cref="PracticeSession"/>; this class only draws and forwards input.
    /// Step 0 spike results this relies on: the default fonts lack œ, so the French-locale font assets are used;
    /// letter keys still reach <see cref="receiveKeyPress"/> while a text box is selected, so the base
    /// implementation (which closes the menu on the menu key) is never called.
    /// </remarks>
    internal sealed class PracticeMenu : IClickableMenu
    {
        /// <summary>What the screen is currently showing.</summary>
        private enum View
        {
            /// <summary>A look-cover-write word is visible; typing is not allowed yet.</summary>
            Showing,

            /// <summary>Waiting for a typed answer.</summary>
            Typing,

            /// <summary>A short pause after a correct answer so the "Bravo" can be read.</summary>
            Pause,

            /// <summary>The end-of-session summary.</summary>
            Summary
        }

        /// <summary>The standard small button frame in the cursors sheet.</summary>
        private static readonly Rectangle ButtonFrame = new Rectangle(432, 439, 9, 9);

        /// <summary>Colour for "correct" feedback.</summary>
        private static readonly Color GoodColor = new Color(20, 110, 30);

        /// <summary>Colour for "almost" feedback (accents, article, elision).</summary>
        private static readonly Color AlmostColor = new Color(175, 90, 0);

        /// <summary>Colour for "wrong" feedback.</summary>
        private static readonly Color BadColor = new Color(170, 30, 30);

        /// <summary>How long the "Bravo" pause lasts, in milliseconds.</summary>
        private const double PauseMs = 700;

        /// <summary>The minimum time between two submissions, so one Enter press is never handled twice.</summary>
        private const double SubmitCooldownMs = 200;

        /// <summary>How many errors in draw/update/input are tolerated before the menu gives up and closes.</summary>
        private const int MaxFailures = 3;

        /// <summary>The session being played.</summary>
        private readonly PracticeSession session;

        /// <summary>Whether the menu blocks the game until the session is done.</summary>
        private readonly bool gated;

        /// <summary>How long a look-cover-write word is shown, in milliseconds.</summary>
        private readonly double showMs;

        /// <summary>The language being practised (on-screen text, fonts, accent buttons).</summary>
        private readonly LanguagePack language;

        /// <summary>The title shown in the header ("Dictée" or the mission name).</summary>
        private readonly string title;

        /// <summary>The streak to display in the header.</summary>
        private readonly int streak;

        /// <summary>The SMAPI monitor for logging.</summary>
        private readonly IMonitor monitor;

        /// <summary>Called once when the session finishes; returns the lines to show on the summary screen.</summary>
        private readonly Func<List<string>> onSessionFinished;

        /// <summary>Called if the menu keeps failing and must be abandoned (so the game is never soft-locked).</summary>
        private readonly Action<Exception> onFatalError;

        /// <summary>The small font, with full French glyph coverage when available.</summary>
        private readonly SpriteFont smallFont;

        /// <summary>The large font, with full French glyph coverage when available.</summary>
        private readonly SpriteFont bigFont;

        /// <summary>The answer box.</summary>
        private readonly TextBox box;

        /// <summary>The characters offered as accent buttons.</summary>
        private readonly List<string> accentChars;

        /// <summary>The accent buttons (name = the character).</summary>
        private readonly List<ClickableComponent> accentButtons = new List<ClickableComponent>();

        /// <summary>The "Valider" button.</summary>
        private ClickableComponent okButton = new ClickableComponent(Rectangle.Empty, "ok");

        /// <summary>The wide button at the bottom ("J'ai mémorisé" / "Continuer").</summary>
        private ClickableComponent wideButton = new ClickableComponent(Rectangle.Empty, "wide");

        /// <summary>What the screen is showing.</summary>
        private View view;

        /// <summary>Time left in the current timed view, in milliseconds.</summary>
        private double timerMs;

        /// <summary>Time since the current view started, in milliseconds.</summary>
        private double viewAgeMs;

        /// <summary>Time since the last submission, in milliseconds.</summary>
        private double sinceSubmitMs = SubmitCooldownMs;

        /// <summary>The feedback line.</summary>
        private string feedback = "";

        /// <summary>The colour of the feedback line.</summary>
        private Color feedbackColor = Game1.textColor;

        /// <summary>The lines of the summary screen.</summary>
        private List<string> summaryLines = new List<string>();

        /// <summary>The name of the button under the cursor, or null.</summary>
        private string? hovered;

        /// <summary>How many errors have been caught so far.</summary>
        private int failures;

        /// <summary>Set when the parent bypass (or a fatal error) must close the menu.</summary>
        public bool ForceClose { get; set; }

        /// <summary>Whether the child has seen the summary and pressed "Continuer".</summary>
        public bool Acknowledged { get; private set; }

        /// <summary>Whether the menu has nothing left to do and may stay closed.</summary>
        public bool IsDone => this.Acknowledged || this.ForceClose;

        /// <summary>Construct the menu.</summary>
        /// <param name="session">The session to play.</param>
        /// <param name="gated">Whether the menu blocks the game until the session is done.</param>
        /// <param name="showSeconds">How long a look-cover-write word is shown.</param>
        /// <param name="accentButtons">The accent characters to offer, separated by spaces.</param>
        /// <param name="streak">The current streak, for the header.</param>
        /// <param name="monitor">The SMAPI monitor.</param>
        /// <param name="onSessionFinished">Called once when the session finishes; returns the summary lines.</param>
        /// <param name="onFatalError">Called if the menu keeps failing and must be abandoned.</param>
        /// <param name="title">The title shown in the header; null for the language's default title.</param>
        /// <param name="language">The language being practised; null for French.</param>
        public PracticeMenu(PracticeSession session, bool gated, double showSeconds, string accentButtons, int streak, IMonitor monitor, Func<List<string>> onSessionFinished, Action<Exception> onFatalError, string? title = null, LanguagePack? language = null)
        {
            this.language = language ?? LanguagePack.Default;
            this.title = title ?? this.language.T("menu.title");
            this.session = session;
            this.gated = gated;
            this.showMs = showSeconds * 1000;
            this.streak = streak;
            this.monitor = monitor;
            this.onSessionFinished = onSessionFinished;
            this.onFatalError = onFatalError;

            this.smallFont = this.LoadFrenchFont(this.language.SmallFontAsset, Game1.smallFont);
            this.bigFont = this.LoadFrenchFont(this.language.BigFontAsset, Game1.dialogueFont);

            // Only offer accent buttons the font can actually draw.
            this.accentChars = (string.IsNullOrWhiteSpace(accentButtons) ? this.language.AccentButtons : accentButtons)
                .Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(text => text.All(c => this.smallFont.Characters.Contains(c)))
                .Distinct()
                .Take(16)
                .ToList();

            this.box = new TextBox(Game1.content.Load<Texture2D>("LooseSprites\\textBox"), null, this.smallFont, Game1.textColor) { textLimit = 60 };
            this.Layout();
            this.BeginQuestion();
            this.monitor.Log($"Practice menu opened (gated={gated}, target={session.Target}, accent buttons=[{string.Join(" ", this.accentChars)}]).", LogLevel.Trace);
        }

        /*********
        ** Public methods
        *********/
        /// <summary>Stop receiving keyboard text (call when the menu is removed from the screen).</summary>
        public void ReleaseKeyboard()
        {
            try
            {
                this.box.Selected = false;
            }
            catch (Exception ex)
            {
                this.monitor.Log($"Could not release the keyboard: {ex.Message}", LogLevel.Trace);
            }
        }

        /// <inheritdoc />
        public override bool readyToClose()
        {
            // The game asks this before closing a menu itself; a gated session says no until it is done.
            return !this.gated || this.IsDone;
        }

        /// <inheritdoc />
        public override void receiveKeyPress(Keys key)
        {
            // Deliberately does NOT call the base method: it would close the menu on Escape / the menu key,
            // and every letter typed in the answer box also arrives here.
            this.Guard("receiveKeyPress", () =>
            {
                if (key == Keys.Enter)
                    this.OnConfirm();
                else if (key == Keys.Escape && !this.gated)
                    this.Close(acknowledged: this.session.Phase == SessionPhase.Finished);
            });
        }

        /// <inheritdoc />
        public override void receiveGamePadButton(Buttons button)
        {
            // Typing needs a keyboard; controller buttons must not close a gated menu.
        }

        /// <inheritdoc />
        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            this.Guard("receiveLeftClick", () =>
            {
                if (this.view == View.Typing)
                {
                    foreach (ClickableComponent button in this.accentButtons)
                    {
                        if (button.containsPoint(x, y))
                        {
                            this.box.Selected = true;
                            this.box.RecieveTextInput(button.name);
                            this.monitor.Log($"Accent button '{button.name}' clicked.", LogLevel.Trace);
                            return;
                        }
                    }
                    if (this.okButton.containsPoint(x, y))
                        this.OnConfirm();
                }
                else if ((this.view == View.Showing || this.view == View.Summary) && this.wideButton.containsPoint(x, y))
                {
                    this.OnConfirm();
                }
            });
        }

        /// <inheritdoc />
        public override void receiveRightClick(int x, int y, bool playSound = true)
        {
        }

        /// <inheritdoc />
        public override void performHoverAction(int x, int y)
        {
            this.hovered = null;
            if (this.view == View.Typing)
            {
                if (this.okButton.containsPoint(x, y))
                    this.hovered = this.okButton.name;
                foreach (ClickableComponent button in this.accentButtons)
                {
                    if (button.containsPoint(x, y))
                        this.hovered = button.name;
                }
            }
            else if ((this.view == View.Showing || this.view == View.Summary) && this.wideButton.containsPoint(x, y))
            {
                this.hovered = this.wideButton.name;
            }
        }

        /// <inheritdoc />
        public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
        {
            this.Guard("gameWindowSizeChanged", this.Layout);
        }

        /// <inheritdoc />
        public override void emergencyShutDown()
        {
            this.ReleaseKeyboard();
            base.emergencyShutDown();
        }

        /// <inheritdoc />
        public override void update(GameTime time)
        {
            this.Guard("update", () =>
            {
                double elapsed = time.ElapsedGameTime.TotalMilliseconds;
                this.viewAgeMs += elapsed;
                this.sinceSubmitMs += elapsed;

                // Keep the answer box focused exactly when typing is allowed (TextBox.Update would unfocus it
                // whenever the mouse leaves the box, so it is not used).
                this.box.Selected = this.view == View.Typing;

                if (this.view == View.Showing || this.view == View.Pause)
                {
                    this.timerMs -= elapsed;
                    if (this.timerMs <= 0)
                    {
                        if (this.view == View.Showing)
                            this.HideWord();
                        else
                            this.BeginQuestion();
                    }
                }
            });
        }

        /// <inheritdoc />
        public override void draw(SpriteBatch b)
        {
            this.Guard("draw", () =>
            {
                // Dim the world, then draw the panel.
                b.Draw(Game1.fadeToBlackRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.6f);
                IClickableMenu.drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), this.xPositionOnScreen, this.yPositionOnScreen, this.width, this.height, Color.White);

                if (this.view == View.Summary)
                    this.DrawSummary(b);
                else
                    this.DrawQuestion(b);

                this.drawMouse(b);
            });
        }

        /*********
        ** Private methods: flow
        *********/
        /// <summary>Set up the screen for the session's current question (or the summary if it is finished).</summary>
        private void BeginQuestion()
        {
            this.box.Text = "";
            if (this.session.Phase == SessionPhase.Finished || this.session.Current == null)
            {
                this.EnterSummary();
                return;
            }

            Question question = this.session.Current;
            if (this.session.Phase == SessionPhase.Answering && question.HidePromptBeforeAnswer)
            {
                this.SetView(View.Showing, this.showMs);
                this.monitor.Log($"Showing \"{question.Prompt}\" for {this.showMs / 1000:0.#} s.", LogLevel.Trace);
            }
            else
            {
                this.SetView(View.Typing, 0);
            }
        }

        /// <summary>Hide a look-cover-write word and let the child type.</summary>
        private void HideWord()
        {
            this.feedback = "";
            this.SetView(View.Typing, 0);
            this.monitor.Log("Word hidden; waiting for the answer.", LogLevel.Trace);
        }

        /// <summary>Switch view and reset the view timers.</summary>
        /// <param name="newView">The view to show.</param>
        /// <param name="durationMs">How long a timed view lasts.</param>
        private void SetView(View newView, double durationMs)
        {
            this.view = newView;
            this.timerMs = durationMs;
            this.viewAgeMs = 0;
            this.hovered = null;
        }

        /// <summary>Handle Enter or a click on the main button, whatever the current view.</summary>
        private void OnConfirm()
        {
            switch (this.view)
            {
                case View.Showing:
                    if (this.viewAgeMs > 500) // ignore the Enter which answered the previous question
                        this.HideWord();
                    break;

                case View.Typing:
                    this.Submit();
                    break;

                case View.Summary:
                    if (this.viewAgeMs > 600) // same: the last answer's Enter must not dismiss the summary
                        this.Close(acknowledged: true);
                    break;
            }
        }

        /// <summary>Send the typed answer to the session and show the feedback.</summary>
        private void Submit()
        {
            if (this.sinceSubmitMs < SubmitCooldownMs)
                return; // the same key press arriving by a second route
            this.sinceSubmitMs = 0;

            bool wasRetyping = this.session.Phase == SessionPhase.Retyping;
            string typed = this.box.Text;
            GradeResult result = this.session.Submit(typed);

            if (result.Verdict == Verdict.Empty)
            {
                this.SetFeedback(result.Feedback, Game1.textColor);
                return;
            }

            this.box.Text = "";
            if (wasRetyping)
            {
                if (result.IsCorrect)
                {
                    this.PlaySound("smallSelect");
                    this.SetFeedback(this.language.T("menu.retypeOk"), GoodColor);
                    this.BeginQuestion();
                }
                else
                {
                    this.PlaySound("cancel");
                    this.SetFeedback(this.language.T("menu.retypeBad"), BadColor);
                }
                return;
            }

            if (result.IsCorrect)
            {
                this.PlaySound("coin");
                this.SetFeedback(result.Feedback, GoodColor);
                this.SetView(View.Pause, PauseMs);
            }
            else
            {
                // The session is now in its "retype the correction" phase; the draw code shows the answer.
                this.PlaySound("cancel");
                this.SetFeedback(result.Feedback, result.Verdict == Verdict.Wrong ? BadColor : AlmostColor);
            }
        }

        /// <summary>Switch to the summary screen and tell the controller the session is finished.</summary>
        private void EnterSummary()
        {
            this.SetView(View.Summary, 0);
            try
            {
                this.summaryLines = this.onSessionFinished() ?? new List<string>();
            }
            catch (Exception ex)
            {
                this.monitor.Log($"Finishing the session failed: {ex}", LogLevel.Error);
                this.summaryLines = new List<string> { this.language.T("menu.done") };
            }
            this.PlaySound("achievement");
        }

        /// <summary>Close the menu.</summary>
        /// <param name="acknowledged">Whether the session was finished and its summary seen.</param>
        private void Close(bool acknowledged)
        {
            this.Acknowledged = acknowledged;
            this.ForceClose = true;
            this.ReleaseKeyboard();
            this.exitThisMenu(playSound: false);
        }

        /// <summary>Set the feedback line.</summary>
        /// <param name="text">The text.</param>
        /// <param name="color">Its colour.</param>
        private void SetFeedback(string text, Color color)
        {
            this.feedback = text;
            this.feedbackColor = color;
        }

        /// <summary>Play a game sound, ignoring audio problems.</summary>
        /// <param name="cue">The cue name.</param>
        private void PlaySound(string cue)
        {
            try
            {
                Game1.playSound(cue);
            }
            catch (Exception ex)
            {
                this.monitor.Log($"Could not play sound '{cue}': {ex.Message}", LogLevel.Trace);
            }
        }

        /// <summary>Run menu code so that an exception is logged instead of crashing the game.</summary>
        /// <remarks>After <see cref="MaxFailures"/> errors the menu gives up and asks the controller to release the gate.</remarks>
        /// <param name="where">The name of the calling method, for the log.</param>
        /// <param name="action">The code to run.</param>
        private void Guard(string where, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                this.failures++;
                this.monitor.Log($"Practice menu error in {where} ({this.failures}/{MaxFailures}): {ex}", LogLevel.Error);
                if (this.failures == MaxFailures)
                {
                    this.ForceClose = true;
                    this.ReleaseKeyboard();
                    this.onFatalError(ex);
                }
            }
        }

        /// <summary>Load a French-locale font asset, falling back to the game's current font.</summary>
        /// <param name="assetName">The font asset name.</param>
        /// <param name="fallback">The font to use if the asset cannot be loaded.</param>
        /// <returns>The font to draw with.</returns>
        private SpriteFont LoadFrenchFont(string assetName, SpriteFont fallback)
        {
            try
            {
                return Game1.content.Load<SpriteFont>(assetName);
            }
            catch (Exception ex)
            {
                this.monitor.Log($"Could not load font {assetName} ({ex.Message}); using the default font, so œ may not display.", LogLevel.Warn);
                return fallback;
            }
        }

        /*********
        ** Private methods: layout and drawing
        *********/
        /// <summary>Position the panel and its controls for the current window size.</summary>
        private void Layout()
        {
            this.width = Math.Min(1000, Game1.uiViewport.Width - 32);
            this.height = Math.Min(600, Game1.uiViewport.Height - 32);
            this.xPositionOnScreen = (Game1.uiViewport.Width - this.width) / 2;
            this.yPositionOnScreen = (Game1.uiViewport.Height - this.height) / 2;

            // Answer box with the "Valider" button to its right, centred as a pair.
            const int okWidth = 150, gap = 16;
            int boxWidth = Math.Min(600, this.width - 96 - okWidth - gap);
            this.box.Width = boxWidth;
            this.box.X = this.xPositionOnScreen + (this.width - boxWidth - gap - okWidth) / 2;
            this.box.Y = this.yPositionOnScreen + 300;
            this.okButton = new ClickableComponent(new Rectangle(this.box.X + boxWidth + gap, this.box.Y - 6, okWidth, 60), "ok");

            // Accent buttons in one centred row.
            this.accentButtons.Clear();
            const int size = 52, spacing = 8;
            int rowWidth = this.accentChars.Count * size + Math.Max(0, this.accentChars.Count - 1) * spacing;
            int startX = this.xPositionOnScreen + (this.width - rowWidth) / 2;
            for (int i = 0; i < this.accentChars.Count; i++)
                this.accentButtons.Add(new ClickableComponent(new Rectangle(startX + i * (size + spacing), this.box.Y + 76, size, size), this.accentChars[i]));

            this.wideButton = new ClickableComponent(new Rectangle(this.xPositionOnScreen + (this.width - 360) / 2, this.yPositionOnScreen + this.height - 120, 360, 64), "wide");
        }

        /// <summary>Draw the question views (showing, typing, pause).</summary>
        /// <param name="b">The sprite batch.</param>
        private void DrawQuestion(SpriteBatch b)
        {
            Question? question = this.session.Current;
            int left = this.xPositionOnScreen + 48;
            int right = this.xPositionOnScreen + this.width - 48;
            int top = this.yPositionOnScreen + 40;

            // Header: progress on the left, streak on the right, progress bar underneath.
            b.DrawString(this.smallFont, this.OnlyDrawable(this.smallFont, $"{this.title} — {this.session.CorrectCount} / {this.session.Target}"), new Vector2(left, top), Game1.textColor);
            if (this.streak > 0)
            {
                string streakText = this.OnlyDrawable(this.smallFont, this.language.T("menu.streak", this.streak));
                b.DrawString(this.smallFont, streakText, new Vector2(right - this.smallFont.MeasureString(streakText).X, top), Game1.textColor);
            }
            var bar = new Rectangle(left, top + 44, right - left, 10);
            b.Draw(Game1.staminaRect, bar, Game1.textColor * 0.25f);
            b.Draw(Game1.staminaRect, new Rectangle(bar.X, bar.Y, (int)(bar.Width * Math.Min(1.0, this.session.CorrectCount / (double)this.session.Target)), bar.Height), GoodColor);

            if (question == null)
                return;

            bool retyping = this.session.Phase == SessionPhase.Retyping;
            int y = top + 76;

            if (retyping)
            {
                // After a miss: show the correct spelling to copy.
                this.DrawCentered(b, this.smallFont, this.language.T("menu.correctAnswer"), y, Game1.textColor);
                this.DrawCentered(b, this.bigFont, question.Answer, y + 44, GoodColor);
                this.DrawCentered(b, this.smallFont, this.language.T("menu.copyIt"), y + 116, Game1.textColor * 0.8f);
            }
            else if (this.view == View.Showing)
            {
                this.DrawCentered(b, this.smallFont, question.Instruction, y, Game1.textColor * 0.8f);
                this.DrawCentered(b, this.bigFont, question.Prompt, y + 60, Game1.textColor);

                // Countdown bar, then the "I've got it" button.
                int barWidth = (int)(400 * Math.Max(0, this.timerMs) / Math.Max(1, this.showMs));
                b.Draw(Game1.staminaRect, new Rectangle(this.xPositionOnScreen + (this.width - 400) / 2, y + 150, 400, 8), Game1.textColor * 0.25f);
                b.Draw(Game1.staminaRect, new Rectangle(this.xPositionOnScreen + (this.width - 400) / 2, y + 150, barWidth, 8), AlmostColor);
                this.DrawButton(b, this.wideButton, this.language.T("menu.memorized"));
                return; // no answer box while the word is visible
            }
            else if (question.HidePromptBeforeAnswer)
            {
                this.DrawCentered(b, this.smallFont, this.language.T("menu.hidden"), y, Game1.textColor * 0.8f);
                this.DrawCentered(b, this.bigFont, "? ? ?", y + 60, Game1.textColor * 0.5f);
                this.DrawCentered(b, this.smallFont, this.language.T("menu.fromMemory"), y + 130, Game1.textColor * 0.8f);
            }
            else
            {
                this.DrawCentered(b, this.smallFont, question.Instruction, y, Game1.textColor * 0.8f);
                this.DrawCentered(b, this.bigFont, question.Prompt, y + 60, Game1.textColor);
            }

            // Answer box, "Valider" and the accent buttons.
            this.box.Draw(b, drawShadow: false);
            this.DrawButton(b, this.okButton, this.language.T("menu.validate"));
            foreach (ClickableComponent button in this.accentButtons)
                this.DrawButton(b, button, button.name);

            if (this.feedback.Length > 0)
                this.DrawCentered(b, this.smallFont, this.feedback, this.box.Y + 150, this.feedbackColor);
            this.DrawCentered(b, this.smallFont, this.language.T("menu.enterHint"), this.yPositionOnScreen + this.height - 76, Game1.textColor * 0.5f);
        }

        /// <summary>Draw the end-of-session summary.</summary>
        /// <param name="b">The sprite batch.</param>
        private void DrawSummary(SpriteBatch b)
        {
            int y = this.yPositionOnScreen + 56;
            this.DrawCentered(b, this.bigFont, this.language.T(this.session.IsPerfect ? "menu.perfect" : "menu.bravo"), y, GoodColor);
            y += 84;
            var wrappedLines = new List<string>();
            foreach (string line in this.summaryLines)
                wrappedLines.AddRange(this.Wrap(line, this.width - 120));

            // Tighten the line spacing when there are many lines or the window is short, so nothing runs into the button.
            int available = this.wideButton.bounds.Y - 12 - y;
            int step = Math.Max(26, Math.Min(40, available / Math.Max(1, wrappedLines.Count)));
            foreach (string wrapped in wrappedLines)
            {
                if (y + 24 > this.wideButton.bounds.Y)
                    break;
                this.DrawCentered(b, this.smallFont, wrapped, y, Game1.textColor);
                y += step;
            }
            this.DrawButton(b, this.wideButton, this.language.T("menu.continue"));
        }

        /// <summary>Draw a framed button with centred text, highlighted when hovered.</summary>
        /// <param name="b">The sprite batch.</param>
        /// <param name="button">The button.</param>
        /// <param name="label">Its label.</param>
        private void DrawButton(SpriteBatch b, ClickableComponent button, string label)
        {
            Color tint = this.hovered == button.name ? Color.Wheat : Color.White;
            IClickableMenu.drawTextureBox(b, Game1.mouseCursors, ButtonFrame, button.bounds.X, button.bounds.Y, button.bounds.Width, button.bounds.Height, tint, 4f, false);
            label = this.OnlyDrawable(this.smallFont, label);
            Vector2 size = this.smallFont.MeasureString(label);
            b.DrawString(this.smallFont, label, new Vector2(button.bounds.Center.X - size.X / 2, button.bounds.Center.Y - size.Y / 2 + 2), Game1.textColor);
        }

        /// <summary>Draw text centred horizontally in the panel, switching to the small font if it would not fit.</summary>
        /// <param name="b">The sprite batch.</param>
        /// <param name="font">The preferred font.</param>
        /// <param name="text">The text.</param>
        /// <param name="y">The top of the text.</param>
        /// <param name="color">The colour.</param>
        private void DrawCentered(SpriteBatch b, SpriteFont font, string text, int y, Color color)
        {
            string drawable = this.OnlyDrawable(font, text);
            Vector2 size = font.MeasureString(drawable);
            if (size.X > this.width - 96 && font != this.smallFont)
            {
                font = this.smallFont;
                drawable = this.OnlyDrawable(font, text);
                size = font.MeasureString(drawable);
            }
            b.DrawString(font, drawable, new Vector2(this.xPositionOnScreen + (this.width - size.X) / 2, y), color);
        }

        /// <summary>Replace characters a font cannot draw, because SpriteFont throws on unknown characters.</summary>
        /// <param name="font">The font.</param>
        /// <param name="text">The text.</param>
        /// <returns>Text which is safe to measure and draw.</returns>
        private string OnlyDrawable(SpriteFont font, string text)
        {
            if (text.All(c => font.Characters.Contains(c)))
                return text;
            return new string(text.Select(c => font.Characters.Contains(c) ? c : (c == '…' ? '_' : (c == '→' ? '>' : (c == '—' ? '-' : '?')))).ToArray());
        }

        /// <summary>Wrap a line to a pixel width using the small font.</summary>
        /// <param name="text">The text.</param>
        /// <param name="maxWidth">The width available.</param>
        /// <returns>The wrapped lines.</returns>
        private IEnumerable<string> Wrap(string text, int maxWidth)
        {
            string safe = this.OnlyDrawable(this.smallFont, text);
            string current = "";
            foreach (string word in safe.Split(' '))
            {
                string candidate = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && this.smallFont.MeasureString(candidate).X > maxWidth)
                {
                    yield return current;
                    current = word;
                }
                else
                {
                    current = candidate;
                }
            }
            if (current.Length > 0)
                yield return current;
        }
    }
}
