using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;

namespace DicteeTestHarness
{
    /// <summary>Dev-only console commands used by tools/ingame_check.py to drive the game without a human.</summary>
    public sealed class ModEntry : Mod
    {
        /// <summary>Ticks spent on the title screen.</summary>
        private int titleTicks;

        /// <summary>Whether the auto-load has been triggered.</summary>
        private bool loaded;

        /// <inheritdoc />
        public override void Entry(IModHelper helper)
        {
            helper.Events.GameLoop.UpdateTicked += this.OnTick;
            helper.ConsoleCommands.Add("th_type", "Type text into the focused text box.", (_, args) => this.Run(() =>
            {
                foreach (char c in string.Join(" ", args))
                    Game1.keyboardDispatcher.Subscriber?.RecieveTextInput(c);
                this.Say($"typed '{string.Join(" ", args)}' (subscriber={(Game1.keyboardDispatcher.Subscriber == null ? "none" : "textbox")})");
            }));
            helper.ConsoleCommands.Add("th_key", "Send a key press to the active menu, e.g. th_key Enter.", (_, args) => this.Run(() =>
            {
                Keys key = (Keys)Enum.Parse(typeof(Keys), args[0], ignoreCase: true);
                Game1.activeClickableMenu?.receiveKeyPress(key);
                this.Say($"key {key} sent");
            }));
            helper.ConsoleCommands.Add("th_click", "Left-click the active menu at ui coordinates x y.", (_, args) => this.Run(() =>
            {
                Game1.activeClickableMenu?.receiveLeftClick(int.Parse(args[0]), int.Parse(args[1]));
                this.Say($"click {args[0]},{args[1]} sent");
            }));
            helper.ConsoleCommands.Add("th_exitmenu", "Call Game1.exitActiveMenu() like another mod might.", (_, _) => this.Run(() =>
            {
                Game1.exitActiveMenu();
                this.Say("exitActiveMenu called");
            }));
            helper.ConsoleCommands.Add("th_state", "Print the game state.", (_, _) => this.Run(() =>
                this.Say($"state menu={Game1.activeClickableMenu?.GetType().Name ?? "null"} readyToClose={Game1.activeClickableMenu?.readyToClose()} worldReady={Context.IsWorldReady} playerFree={Context.IsPlayerFree} location={(Context.IsWorldReady ? Game1.currentLocation?.Name : "none")} fading={Game1.fadeToBlack || Game1.globalFade} active={Game1.game1.IsActive} timePasses={Game1.shouldTimePass()} interval={Game1.gameTimeInterval} time={Game1.timeOfDay} money={(Context.IsWorldReady ? Game1.player.Money : -1)} viewport={Game1.uiViewport.Width}x{Game1.uiViewport.Height}")));
            helper.ConsoleCommands.Add("th_shot", "Save a screenshot of the active menu: th_shot <file.png>.", (_, args) => this.Run(() => this.Shot(args[0])));
            helper.ConsoleCommands.Add("th_answer", "Answer the open question dialogue with a response key, e.g. th_answer oui.", (_, args) => this.Run(() =>
            {
                if (Game1.activeClickableMenu is DialogueBox box)
                {
                    Game1.currentLocation.answerDialogue(new Response(args[0], args[0]));
                    box.closeDialogue();
                    this.Say($"answered '{args[0]}'");
                }
                else
                {
                    this.Say("no dialogue box is open");
                }
            }));
            helper.ConsoleCommands.Add("th_quit", "Quit the game without saving.", (_, _) => this.Run(() => Game1.game1.Exit()));
        }

        /// <summary>Log a harness message at Info level with a recognisable prefix.</summary>
        private void Say(string message) => this.Monitor.Log("[TH] " + message, LogLevel.Info);

        /// <summary>Run a command body, logging any error.</summary>
        private void Run(Action action)
        {
            try { action(); }
            catch (Exception ex) { this.Say("ERROR " + ex); }
        }

        /// <summary>Auto-load the save named in the TH_SAVE environment variable once the title screen is up.</summary>
        private void OnTick(object? sender, UpdateTickedEventArgs e)
        {
            // Automated runs happen in an unfocused window; without this the game pauses itself mid-fade.
            // In memory only: the harness never saves the game or its options.
            if (Game1.options != null && Game1.options.pauseWhenOutOfFocus)
                Game1.options.pauseWhenOutOfFocus = false;

            string? save = Environment.GetEnvironmentVariable("TH_SAVE");
            if (this.loaded || string.IsNullOrEmpty(save) || Game1.activeClickableMenu is not TitleMenu)
                return;
            if (++this.titleTicks < 240)
                return;
            this.loaded = true;
            this.Say("auto-loading save " + save);
            this.Run(() =>
            {
                SaveGame.Load(save);
                Game1.exitActiveMenu();
            });
        }

        /// <summary>Draw the active menu into an off-screen target and save it as a PNG.</summary>
        private void Shot(string file)
        {
            if (Game1.activeClickableMenu == null)
            {
                this.Say("shot skipped: no active menu");
                return;
            }
            GraphicsDevice gd = Game1.graphics.GraphicsDevice;
            int w = Game1.uiViewport.Width, h = Game1.uiViewport.Height;
            using var target = new RenderTarget2D(gd, w, h);
            gd.SetRenderTarget(target);
            gd.Clear(new Color(90, 140, 90));
            SpriteBatch b = Game1.spriteBatch; // game helpers draw through the shared batch
            b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
            Game1.activeClickableMenu.draw(b);
            b.End();
            gd.SetRenderTarget(null);
            using FileStream stream = File.Create(file);
            target.SaveAsPng(stream, w, h);
            this.Say("shot saved " + file);
        }
    }
}
